using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Attachments;
using OpsDesk.Application.Authorization;
using OpsDesk.Application.Categories;
using OpsDesk.Application.Common;
using OpsDesk.Application.Sla;
using OpsDesk.Application.Tags;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;
using OpsDesk.Domain.Tickets;

namespace OpsDesk.Application.Tickets;

/// <summary>
/// Abertura, listagem e detalhe do chamado.
///
/// Toda leitura começa por <c>VisibleTo</c> (invariante 1 do CLAUDE.md): o filtro entra no
/// <see cref="IQueryable{T}"/> antes de qualquer outro <c>Where</c> e antes da projeção,
/// então não existe caminho em que um filtro esquecido exponha chamado de terceiro.
/// </summary>
public class TicketService(
    IOpsDeskDbContext db,
    SlaClock sla,
    IClock clock,
    AttachmentService attachments,
    ReopenPolicy reopening,
    TagService tagService,
    AutoAssignmentService autoAssignment)
{
    /// <summary>
    /// Chamado aberto por e-mail (docs/integracao-email.md, seção 4.7). Origem <c>Email</c>,
    /// com o Message-ID como identificador externo — é por ele que o reprocessamento de uma
    /// mensagem descobre que o chamado já existe, em vez de abrir outro.
    /// </summary>
    /// <param name="classification">
    /// A categoria que as palavras-chave escolheram, quando escolheram. Substitui
    /// <paramref name="categoryId"/>, que é a padrão da caixa, e fica registrada no chamado
    /// e no histórico (especificação, seção 7.1).
    /// </param>
    /// <returns>O chamado, ou nulo quando falta política de SLA para a prioridade.</returns>
    public async Task<Ticket?> CreateFromEmailAsync(
        Guid requesterId,
        string title,
        string description,
        Guid categoryId,
        TicketPriority priority,
        string? externalId,
        CategoryClassification? classification = null,
        CancellationToken cancellationToken = default)
    {
        var policy = await db.SlaPolicies
            .SingleOrDefaultAsync(p => p.Priority == priority && p.IsActive, cancellationToken);

        if (policy is null)
        {
            return null;
        }

        var now = clock.UtcNow;
        var deadlines = sla.Calculate(now, policy);

        var ticket = new Ticket
        {
            Title = title,
            Description = description,
            CategoryId = classification?.CategoryId ?? categoryId,
            AutoCategoryId = classification?.CategoryId,
            AutoCategoryKeyword = classification?.Keyword,
            AutoCategorySimilarTicketCode = classification?.SimilarTicketCode,
            Priority = priority,
            RequesterId = requesterId,
            Status = TicketStatus.Open,
            Source = TicketSource.Email,
            ExternalId = externalId,
            SlaResponseDueAt = deadlines.ResponseDueAt,
            SlaResolutionDueAt = deadlines.ResolutionDueAt,
            CreatedAt = now
        };

        // Depois da classificação, que já está na categoria do chamado: é dela que saem os
        // responsáveis (especificação, seção 10.1).
        await autoAssignment.AssignAsync(ticket, cancellationToken);

        db.Tickets.Add(ticket);
        await db.SaveChangesAsync(cancellationToken);

        return ticket;
    }

    /// <param name="author">Quem está autenticado — nem sempre é o solicitante do chamado.</param>
    public async Task<CreateTicketResult> CreateAsync(
        CreateTicketRequest request, TicketViewer author, CancellationToken cancellationToken = default)
    {
        var categoryExists = await db.Categories
            .AnyAsync(c => c.Id == request.CategoryId && c.IsActive, cancellationToken);

        if (!categoryExists)
        {
            return new CreateTicketResult.CategoryNotFound();
        }

        // Abertura em nome de terceiro: o técnico atende alguém por telefone ou presencial
        // e registra o chamado no nome de quem pediu, para que o chamado apareça na lista
        // dessa pessoa e as respostas cheguem a ela. Quem abriu de fato fica no histórico,
        // gravado pelo interceptor — o campo Requester diz de quem é o problema, não quem
        // digitou.
        var requesterId = request.RequesterId ?? author.UserId;

        if (requesterId != author.UserId)
        {
            if (!author.IsStaff)
            {
                return new CreateTicketResult.RequesterNotAllowed();
            }

            var requesterExists = await db.Users
                .AnyAsync(u => u.Id == requesterId && u.IsActive, cancellationToken);

            if (!requesterExists)
            {
                return new CreateTicketResult.RequesterNotFound();
            }
        }

        var policy = await db.SlaPolicies
            .SingleOrDefaultAsync(p => p.Priority == request.Priority && p.IsActive, cancellationToken);

        if (policy is null)
        {
            // Sem política ativa não há prazo, e chamado sem prazo não entra em indicador
            // nenhum. Falhar alto é melhor que gravar um chamado silenciosamente invisível
            // para o SLA.
            return new CreateTicketResult.SlaPolicyMissing(request.Priority);
        }

        var now = clock.UtcNow;
        var deadlines = sla.Calculate(now, policy);

        var ticket = new Ticket
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            CategoryId = request.CategoryId,
            Priority = request.Priority,
            RequesterId = requesterId,

            // Automáticos, especificação, seção 9. O status inicial é sempre Aberto, e a origem
            // é sempre Portal na versão 1.
            Status = TicketStatus.Open,
            Source = TicketSource.Portal,
            SlaResponseDueAt = deadlines.ResponseDueAt,
            SlaResolutionDueAt = deadlines.ResolutionDueAt,

            // Mesmo instante que originou os prazos.
            //
            // Deixar o interceptor estampar a data — ele só preenche o que está vazio —
            // usaria o relógio de novo, alguns microssegundos depois, e o chamado nasceria
            // com prazo de resposta anterior a "criado mais uma hora útil". A diferença é
            // irrelevante na tela e nada nela avisa que existe, mas é o tipo de
            // inconsistência que estraga conta de indicador.
            CreatedAt = now
        };

        await autoAssignment.AssignAsync(ticket, cancellationToken);

        db.Tickets.Add(ticket);

        // Anexos da abertura são sempre públicos: é o print que o solicitante mandou junto
        // com o problema. O identificador do chamado já existe antes do SaveChanges, então
        // o vínculo entra na mesma transação.
        if (!await attachments.TryBindAsync(
                request.AttachmentIds ?? [], ticket.Id, null, false, author, cancellationToken))
        {
            return new CreateTicketResult.AttachmentsInvalid();
        }

        // O código vem da sequence do banco e volta preenchido nesta mesma operação; o
        // histórico de criação é gravado pelo interceptor. Nada disso é feito aqui.
        await db.SaveChangesAsync(cancellationToken);

        var detail = await GetAsync(ticket.Id, author, cancellationToken);

        return new CreateTicketResult.Created(detail!);
    }

    public async Task<PagedResult<TicketListItem>> ListAsync(
        TicketFilter filter, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        var tickets = db.Tickets
            .AsNoTracking()
            .VisibleTo(viewer)
            .ApplyFilter(filter, clock.UtcNow);

        // Tag é da equipe (especificação, seção 7.2): para o solicitante o filtro não existe.
        if (viewer.IsStaff && TagName.Normalize(filter.Tag) is { Length: > 0 } tag)
        {
            tickets = tickets.Where(t => t.Tags.Any(tt => tt.Tag.NormalizedName == tag));
        }

        var now = clock.UtcNow;

        if (viewer.IsStaff && filter.AbsentAssignee == true)
        {
            tickets = tickets.Where(t => t.AssignedTechnician != null && t.AssignedTechnician.AbsentUntil > now);
        }

        // A ausência do responsável é assunto da equipe, como a tag.
        var staff = viewer.IsStaff;

        var query = tickets
            .ApplySort(filter.Sort)
            .Select(t => new TicketListItem(
                t.Id,
                t.Code,
                t.Title,
                t.Status,
                t.Priority,
                t.Category.Name,
                t.Requester.Name,
                t.AssignedTechnicianId,
                t.AssignedTechnician == null ? null : t.AssignedTechnician.Name,
                t.CreatedAt,
                t.SlaResponseDueAt,
                t.SlaResolutionDueAt,
                t.FirstRespondedAt,
                t.ResolvedAt,
                t.UpdatedAt,
                t.Source)
            {
                AssignedTechnicianAbsentUntil = staff && t.AssignedTechnician != null && t.AssignedTechnician.AbsentUntil > now
                    ? t.AssignedTechnician.AbsentUntil
                    : null
            });

        var page = await query.ToPagedResultAsync(filter.Page, cancellationToken);

        if (!viewer.IsStaff || page.Items.Count == 0)
        {
            return page;
        }

        // As tags da página numa consulta só, depois da paginação: juntá-las na projeção
        // multiplicaria as linhas antes do LIMIT.
        var tags = await tagService.OfTicketsAsync([.. page.Items.Select(i => i.Id)], cancellationToken);

        return page with
        {
            Items = [.. page.Items.Select(i => tags.TryGetValue(i.Id, out var own) ? i with { Tags = own } : i)]
        };
    }

    /// <summary>
    /// Detalhe do chamado, ou <c>null</c> quando o usuário não pode vê-lo.
    ///
    /// Chamado de terceiro e chamado inexistente devolvem a mesma coisa de propósito:
    /// distinguir "não existe" de "existe mas não é seu" confirmaria a existência do
    /// chamado para quem estivesse testando identificadores.
    /// </summary>
    public async Task<TicketDetail?> GetAsync(
        Guid id, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;

        var row = await db.Tickets
            .AsNoTracking()
            .VisibleTo(viewer)
            .Where(t => t.Id == id)
            .Select(t => new TicketDetailRow(
                t.Id,
                t.Code,
                t.Title,
                t.Description,
                t.Status,
                t.Priority,
                t.Source,
                t.CategoryId,
                t.Category.Name,
                t.RequesterId,
                t.Requester.Name,
                t.AssignedTechnicianId,
                t.AssignedTechnician == null ? null : t.AssignedTechnician.Name,
                t.CreatedAt,
                t.UpdatedAt,
                t.SlaResponseDueAt,
                t.SlaResolutionDueAt,
                t.FirstRespondedAt,
                t.ResolvedAt,
                t.ClosedAt,
                t.SlaPausedAt != null,
                t.SlaPausedBusinessMinutes,
                t.AssignedTechnician != null && t.AssignedTechnician.AbsentUntil > now
                    ? t.AssignedTechnician.AbsentUntil
                    : null))
            .SingleOrDefaultAsync(cancellationToken);

        return row is null ? null : ToDetail(row, viewer);
    }

    /// <summary>
    /// Histórico do chamado, do mais antigo para o mais recente.
    ///
    /// Segue a visibilidade do chamado: lista vazia quando o chamado não é visível, o que é
    /// indistinguível de um chamado sem histórico.
    /// </summary>
    public async Task<List<TicketHistoryItem>> ListHistoryAsync(
        Guid ticketId, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        var items = await QueryHistory(ticketId, viewer).ToListAsync(cancellationToken);

        // O evento de responsável guarda o identificador (o nome da pessoa pode mudar). O nome
        // é resolvido aqui, numa consulta só para o histórico inteiro, e não por linha.
        var assigneeIds = items
            .Where(h => AssignmentActions.Contains(h.Action))
            .SelectMany(h => new[] { h.PreviousValue, h.NewValue })
            .Select(value => Guid.TryParse(value, out var id) ? id : (Guid?)null)
            .OfType<Guid>()
            .Distinct()
            .ToList();

        if (assigneeIds.Count == 0)
        {
            return items;
        }

        var names = await db.Users
            .AsNoTracking()
            .Where(u => assigneeIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id.ToString(), u => u.Name, cancellationToken);

        return items
            .Select(h => AssignmentActions.Contains(h.Action)
                ? h with
                {
                    PreviousValueName = h.PreviousValue is { } previous ? names.GetValueOrDefault(previous) : null,
                    NewValueName = h.NewValue is { } next ? names.GetValueOrDefault(next) : null,
                }
                : h)
            .ToList();
    }

    private static readonly HashSet<TicketHistoryAction> AssignmentActions =
    [
        TicketHistoryAction.TechnicianAssigned,
        TicketHistoryAction.TechnicianUnassigned,
        TicketHistoryAction.AutoAssignedByCategory,
        TicketHistoryAction.AutoAssignedByRotation,
    ];

    private IQueryable<TicketHistoryItem> QueryHistory(Guid ticketId, TicketViewer viewer) =>
        db.TicketHistory
            .AsNoTracking()
            .Where(h => h.TicketId == ticketId)
            .VisibleTo(viewer)
            .OrderBy(h => h.CreatedAt)

            // Só para a ordem ser estável entre duas leituras quando dois eventos têm o mesmo
            // instante. Não é a ordem de gravação: dentro do mesmo milissegundo, o UUID v7 é
            // aleatório. Evento que precisa vir depois de outro grava o instante depois dele.
            .ThenBy(h => h.Id)
            .Select(h => new TicketHistoryItem(
                h.Id,
                h.Action,
                h.PreviousValue,
                h.NewValue,
                h.ChangedById,
                h.ChangedBy == null ? null : h.ChangedBy.Name,
                h.CreatedAt));

    /// <summary>
    /// Categorias para os seletores. <paramref name="includeInactive"/> serve ao filtro da
    /// lista de chamados, e só vale para a equipe: chamado de categoria desativada continua
    /// existindo e precisa ser encontrável, mas abrir ou reclassificar nela não.
    /// </summary>
    public Task<List<CategoryOption>> ListCategoriesAsync(
        bool includeInactive = false, CancellationToken cancellationToken = default) =>
        db.Categories
            .AsNoTracking()
            .Where(c => includeInactive || c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new CategoryOption(c.Id, c.Name, c.Description, c.IsActive))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// O chamado como sai do banco.
    ///
    /// Existe porque as transições permitidas não podem ser calculadas em SQL: a máquina de
    /// estados é código, e tentar projetá-la dentro do <c>Select</c> faria o EF Core recusar
    /// a query. Materializamos as colunas e o grafo é consultado aqui.
    /// </summary>
    private record TicketDetailRow(
        Guid Id,
        string Code,
        string Title,
        string Description,
        TicketStatus Status,
        TicketPriority Priority,
        TicketSource Source,
        Guid CategoryId,
        string CategoryName,
        Guid RequesterId,
        string RequesterName,
        Guid? AssignedTechnicianId,
        string? AssignedTechnicianName,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        DateTimeOffset SlaResponseDueAt,
        DateTimeOffset SlaResolutionDueAt,
        DateTimeOffset? FirstRespondedAt,
        DateTimeOffset? ResolvedAt,
        DateTimeOffset? ClosedAt,
        bool SlaPaused,
        int SlaPausedBusinessMinutes,
        DateTimeOffset? AssignedTechnicianAbsentUntil);

    private TicketDetail ToDetail(TicketDetailRow row, TicketViewer viewer) => new(
        row.Id,
        row.Code,
        row.Title,
        row.Description,
        row.Status,
        row.Priority,
        row.Source,
        row.CategoryId,
        row.CategoryName,
        row.RequesterId,
        row.RequesterName,
        row.AssignedTechnicianId,
        row.AssignedTechnicianName,
        row.CreatedAt,
        row.UpdatedAt,
        row.SlaResponseDueAt,
        row.SlaResolutionDueAt,
        row.FirstRespondedAt,
        row.ResolvedAt,
        row.ClosedAt,
        row.SlaPaused,
        row.SlaPausedBusinessMinutes,

        // Os destinos que este perfil pode escolher. A interface usa isto para montar o
        // seletor de status; a verificação de verdade acontece na mudança de status,
        // contra a mesma máquina de estados.
        //
        // A reabertura depende também da janela de dias, que o grafo não conhece.
        [.. TicketStatusMachine
            .AllowedFrom(row.Status)
            .Where(next => TicketStatusMachine.IsAllowedForRole(row.Status, next, viewer.Role))
            .Where(next => !TicketStatusMachine.IsReopening(row.Status, next)
                           || reopening.CanReopen(row.Status, row.ClosedAt, clock.UtcNow))],
        reopening.ReopenableUntil(row.Status, row.ClosedAt))
    {
        AssignedTechnicianAbsentUntil = viewer.IsStaff ? row.AssignedTechnicianAbsentUntil : null
    };
}

public abstract record CreateTicketResult
{
    public sealed record Created(TicketDetail Ticket) : CreateTicketResult;

    public sealed record CategoryNotFound : CreateTicketResult
    {
        public string Message => "Categoria inválida ou inativa.";
    }

    public sealed record SlaPolicyMissing(TicketPriority Priority) : CreateTicketResult
    {
        public string Message => $"Não há política de SLA ativa para a prioridade {Priority}.";
    }

    public sealed record RequesterNotFound : CreateTicketResult
    {
        public string Message => "Solicitante inválido ou inativo.";
    }

    public sealed record RequesterNotAllowed : CreateTicketResult
    {
        public string Message =>
            "Apenas técnicos e administradores abrem chamado em nome de outra pessoa.";
    }

    public sealed record AttachmentsInvalid : CreateTicketResult
    {
        public string Message =>
            "Algum anexo não foi encontrado ou já pertence a outro chamado. O chamado não foi aberto.";
    }
}
