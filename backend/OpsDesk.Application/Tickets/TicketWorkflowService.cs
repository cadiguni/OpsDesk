using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Authorization;
using OpsDesk.Application.Sla;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;
using OpsDesk.Domain.Tickets;

namespace OpsDesk.Application.Tickets;

/// <summary>
/// Mudança de status e atribuição de responsável.
///
/// A validade da transição é decidida pelo <see cref="TicketStatusMachine"/>, não aqui:
/// este serviço aplica os efeitos colaterais da mudança — pausa e retomada do SLA, e as
/// datas de resolução e fechamento.
/// </summary>
public class TicketWorkflowService(
    IOpsDeskDbContext db, SlaClock sla, TicketService tickets, IClock clock, ReopenPolicy reopening)
{
    public async Task<ChangeStatusResult> ChangeStatusAsync(
        Guid ticketId,
        ChangeStatusRequest request,
        TicketViewer viewer,
        CancellationToken cancellationToken = default)
    {
        var ticket = await db.Tickets
            .VisibleTo(viewer)
            .SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
        {
            return new ChangeStatusResult.TicketNotFound();
        }

        var from = ticket.Status;
        var to = request.Status;

        // Uma verificação só, cobrindo grafo e perfil. Duplicar a regra aqui seria criar
        // uma segunda fonte de verdade que envelheceria em silêncio.
        if (!TicketStatusMachine.IsAllowedForRole(from, to, viewer.Role))
        {
            return new ChangeStatusResult.TransitionRejected(from, to);
        }

        // O solicitante só mexe no próprio chamado. O filtro de visibilidade já garante
        // isso para ele, mas a verificação fica explícita: se algum dia o filtro do
        // solicitante mudar, é aqui que a intenção está escrita.
        if (viewer.Role == UserRole.Requester && ticket.RequesterId != viewer.UserId)
        {
            return new ChangeStatusResult.TicketNotFound();
        }

        var now = clock.UtcNow;

        if (TicketStatusMachine.IsReopening(from, to) && !reopening.CanReopen(from, ticket.ClosedAt, now))
        {
            return new ChangeStatusResult.ReopenWindowExpired(reopening.WindowDays);
        }

        ApplySlaEffects(ticket, from, to, now);

        ticket.Status = to;

        // O histórico da mudança é gravado pelo interceptor, comparando o valor anterior
        // com o novo. Nada é adicionado à mão.
        await db.SaveChangesAsync(cancellationToken);

        var detail = await tickets.GetAsync(ticket.Id, viewer, cancellationToken);

        return new ChangeStatusResult.Changed(detail!);
    }

    /// <summary>
    /// A mesma mudança em vários chamados, um por um, pelo mesmo caminho da mudança
    /// individual: máquina de estados, perfil, janela de reabertura, SLA, histórico e aviso
    /// ao solicitante valem para cada chamado como valeriam no clique na tela dele.
    ///
    /// Não é tudo ou nada. Fechar quarenta chamados e ver a operação inteira recusada porque
    /// um deles já estava cancelado obrigaria a caçar o culpado; cada chamado tem o seu
    /// resultado, e a tela mostra os que não mudaram e por quê.
    /// </summary>
    public async Task<IReadOnlyList<BulkStatusItem>> BulkChangeStatusAsync(
        BulkChangeStatusRequest request, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        var ids = request.TicketIds.Distinct().ToList();

        // Pelo filtro de visibilidade: o código do chamado alheio não vaza na resposta.
        var known = await db.Tickets.AsNoTracking()
            .VisibleTo(viewer)
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Code, t.Status })
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        var results = new List<BulkStatusItem>(ids.Count);

        foreach (var id in ids)
        {
            if (!known.TryGetValue(id, out var ticket))
            {
                results.Add(new BulkStatusItem(id, null, BulkStatusOutcome.NotFound, null));
                continue;
            }

            var result = await ChangeStatusAsync(id, new ChangeStatusRequest(request.Status), viewer, cancellationToken);

            results.Add(result switch
            {
                ChangeStatusResult.Changed changed => new BulkStatusItem(id, ticket.Code, BulkStatusOutcome.Changed, changed.Ticket.Status),
                ChangeStatusResult.TransitionRejected rejected => new BulkStatusItem(id, ticket.Code, BulkStatusOutcome.TransitionRejected, rejected.From),
                ChangeStatusResult.ReopenWindowExpired => new BulkStatusItem(id, ticket.Code, BulkStatusOutcome.ReopenWindowExpired, ticket.Status),
                _ => new BulkStatusItem(id, null, BulkStatusOutcome.NotFound, null)
            });
        }

        return results;
    }

    /// <summary>
    /// Efeitos da transição sobre o relógio de SLA e sobre as datas do chamado.
    /// Regras da seção 8.2 e 8.3 da especificação.
    /// </summary>
    internal void ApplySlaEffects(Ticket ticket, TicketStatus from, TicketStatus to, DateTimeOffset now)
    {
        // Sair de "Aguardando usuário" empurra o prazo de resolução pelo tempo útil que o
        // chamado passou esperando. Vem primeiro: resolver um chamado pausado precisa
        // encerrar a pausa antes de datar a resolução.
        if (TicketStatusMachine.PausesResolutionSla(from))
        {
            sla.Resume(ticket, now);
        }

        if (TicketStatusMachine.PausesResolutionSla(to))
        {
            sla.Pause(ticket, now);
        }

        switch (to)
        {
            case TicketStatus.Resolved:
                ticket.ResolvedAt = now;
                break;

            case TicketStatus.Closed:
                ticket.ResolvedAt ??= now;
                ticket.ClosedAt = now;
                break;

            case TicketStatus.InProgress when TicketStatusMachine.IsReopening(from, to):
                // Reabertura: a solução não resolveu. O prazo retoma de onde parou, e só
                // então as datas são limpas — a retomada precisa da data de resolução
                // para saber quanto tempo o chamado ficou parado.
                //
                // Limpar é necessário: com a data preenchida o chamado nunca mais
                // apareceria como vencido, por mais que se arrastasse. Não se perde nada:
                // resolução e fechamento estão no TicketHistory, com data e autor.
                sla.ResumeAfterReopening(ticket, now);
                ticket.ResolvedAt = null;
                ticket.ClosedAt = null;
                break;
        }

        // Cancelar encerra a contagem e não faz sentido manter pausa pendente.
        if (to == TicketStatus.Cancelled)
        {
            ticket.SlaPausedAt = null;
        }
    }

    /// <summary>
    /// Troca prioridade e categoria — a reclassificação da triagem.
    ///
    /// Prioridade não é só rótulo: ela define o prazo, então trocá-la recalcula o SLA pelo
    /// <see cref="SlaClock.Recalculate"/>. Categoria não mexe em prazo nenhum, só em
    /// roteamento e relatório.
    ///
    /// O histórico das duas mudanças é gravado pelo interceptor, que compara valor
    /// anterior com novo. Nada é adicionado à mão aqui.
    /// </summary>
    public async Task<ChangeClassificationResult> ChangeClassificationAsync(
        Guid ticketId,
        ChangeClassificationRequest request,
        TicketViewer viewer,
        CancellationToken cancellationToken = default)
    {
        if (!viewer.IsStaff)
        {
            // Prioridade definida pelo solicitante depois da abertura faria da fila uma
            // negociação com quem abre o chamado. A triagem é da equipe (especificação, 4.1).
            return new ChangeClassificationResult.NotAllowed();
        }

        var ticket = await db.Tickets
            .VisibleTo(viewer)
            .SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
        {
            return new ChangeClassificationResult.TicketNotFound();
        }

        if (ticket.Status is TicketStatus.Closed or TicketStatus.Cancelled)
        {
            return new ChangeClassificationResult.TicketClosed();
        }

        if (request.CategoryId is { } categoryId && categoryId != ticket.CategoryId)
        {
            var categoryExists = await db.Categories
                .AnyAsync(c => c.Id == categoryId && c.IsActive, cancellationToken);

            if (!categoryExists)
            {
                return new ChangeClassificationResult.CategoryNotFound();
            }

            ticket.CategoryId = categoryId;
        }

        if (request.Priority is { } priority && priority != ticket.Priority)
        {
            var policy = await db.SlaPolicies
                .SingleOrDefaultAsync(p => p.Priority == priority && p.IsActive, cancellationToken);

            if (policy is null)
            {
                // Mesmo tratamento da abertura: sem política ativa não há prazo, e é erro
                // de configuração do sistema, não do pedido.
                return new ChangeClassificationResult.SlaPolicyMissing(priority);
            }

            ticket.Priority = priority;
            sla.Recalculate(ticket, policy);
        }

        await db.SaveChangesAsync(cancellationToken);

        var detail = await tickets.GetAsync(ticket.Id, viewer, cancellationToken);

        return new ChangeClassificationResult.Changed(detail!);
    }

    public async Task<AssignResult> AssignAsync(
        Guid ticketId,
        AssignRequest request,
        TicketViewer viewer,
        CancellationToken cancellationToken = default)
    {
        if (!viewer.IsStaff)
        {
            return new AssignResult.NotAllowed("Apenas técnicos e administradores atribuem responsável.");
        }

        var ticket = await db.Tickets
            .VisibleTo(viewer)
            .SingleOrDefaultAsync(t => t.Id == ticketId, cancellationToken);

        if (ticket is null)
        {
            return new AssignResult.TicketNotFound();
        }

        // Técnico e gestor repassam chamado dentro da equipe. O filtro de visibilidade já
        // limita *quais* chamados um técnico alcança — os sem responsável e os seus —, e
        // dentro desse conjunto encaminhar para o colega certo é trabalho normal de
        // atendimento, não privilégio de gestão. Quem não é da equipe não chega aqui.

        if (request.TechnicianId is { } technicianId)
        {
            var isStaff = await db.Users.AnyAsync(
                u => u.Id == technicianId
                     && u.IsActive
                     && (u.Role == UserRole.Technician || u.Role == UserRole.Manager),
                cancellationToken);

            if (!isStaff)
            {
                return new AssignResult.TechnicianInvalid();
            }
        }

        // Atribuição mexe só no responsável, nunca no status.
        //
        // A seção 10 da especificação diz que o status "poderá" mudar para "Em atendimento" ao
        // assumir. Optamos por não fazer isso implicitamente: a máquina de estados é a
        // única coisa que muda status no sistema, e uma ação que muda dois campos por
        // conta própria torna o histórico mais difícil de ler e a operação mais difícil de
        // prever. Assumir e iniciar atendimento são dois cliques, e cada um aparece
        // separado na trilha de auditoria.
        ticket.AssignedTechnicianId = request.TechnicianId;

        await db.SaveChangesAsync(cancellationToken);

        var detail = await tickets.GetAsync(ticket.Id, viewer, cancellationToken);

        // Encaminhar não tira o chamado da vista de quem encaminhou: a equipe enxerga a
        // fila inteira. Enquanto técnico via só os chamados sem responsável e os seus,
        // este ponto precisava de um resultado próprio para "gravei, mas você não vê
        // mais" — e a interface tirava a pessoa da tela.
        return new AssignResult.Assigned(detail!);
    }

    /// <summary>
    /// Técnicos e gestores ativos, para o seletor de responsável. Quem está ausente continua
    /// na lista, com a data de volta: o seletor avisa, mas não impede.
    /// </summary>
    public Task<List<StaffOption>> ListStaffAsync(CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;

        return db.Users
            .AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.Technician || u.Role == UserRole.Manager))
            .OrderBy(u => u.Name)
            .Select(u => new StaffOption(u.Id, u.Name, u.Role, u.AbsentUntil > now ? u.AbsentUntil : null))
            .ToListAsync(cancellationToken);
    }
}
