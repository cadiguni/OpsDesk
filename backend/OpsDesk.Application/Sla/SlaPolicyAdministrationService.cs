using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Application.Sla;

/// <summary>Prazo de uma prioridade, em horas úteis, como a tela de configuração o mostra.</summary>
public record SlaPolicyView(TicketPriority Priority, int ResponseHours, int ResolutionHours);

public record SlaPolicyInput(TicketPriority Priority, int ResponseHours, int ResolutionHours);

public record UpdateSlaPoliciesRequest(IReadOnlyList<SlaPolicyInput>? Policies);

public class UpdateSlaPoliciesRequestValidator : AbstractValidator<UpdateSlaPoliciesRequest>
{
    /// <summary>Um ano de expediente: acima disso é erro de digitação, não prazo.</summary>
    public const int MaxHours = 2500;

    public UpdateSlaPoliciesRequestValidator()
    {
        RuleFor(r => r.Policies)
            .NotNull().WithMessage("Informe os prazos.")
            .Must(p => p is not null && p.Select(x => x.Priority).Distinct().Count() == p.Count)
            .WithMessage("Cada prioridade aparece uma vez só.");

        RuleForEach(r => r.Policies).ChildRules(policy =>
        {
            policy.RuleFor(p => p.Priority).IsInEnum().WithMessage("Prioridade desconhecida.");

            policy.RuleFor(p => p.ResponseHours)
                .InclusiveBetween(1, MaxHours)
                .WithMessage($"O prazo de resposta vai de 1 a {MaxHours} horas úteis.");

            policy.RuleFor(p => p.ResolutionHours)
                .InclusiveBetween(1, MaxHours)
                .WithMessage($"O prazo de resolução vai de 1 a {MaxHours} horas úteis.");

            // Resolver é também responder: prazo de resolução menor que o de resposta
            // venceria a resolução antes de a resposta poder atrasar.
            policy.RuleFor(p => p.ResolutionHours)
                .GreaterThanOrEqualTo(p => p.ResponseHours)
                .WithMessage("O prazo de resolução não pode ser menor que o de resposta.");
        });
    }
}

/// <summary>
/// Tabela de SLA editável pelo administrador (especificação, seção 8).
///
/// O prazo novo vale para o que for calculado dali em diante — chamado aberto depois, e a
/// reclassificação de prioridade, que recalcula pela tabela vigente. Chamado em andamento
/// mantém o prazo com que nasceu: mudar a regra do jogo no meio dele faria vencer, de uma
/// vez, chamados que estavam no prazo quando a equipe os priorizou.
/// </summary>
public class SlaPolicyAdministrationService(IOpsDeskDbContext db)
{
    public const string AuditArea = "Sla";

    public async Task<IReadOnlyList<SlaPolicyView>> GetAsync(CancellationToken cancellationToken = default) =>
        (await db.SlaPolicies.AsNoTracking()
            .Where(p => p.IsActive)
            .ToListAsync(cancellationToken))
        .OrderBy(p => p.Priority)
        .Select(p => new SlaPolicyView(p.Priority, p.ResponseHours, p.ResolutionHours))
        .ToList();

    public async Task<IReadOnlyList<SlaPolicyView>> UpdateAsync(
        UpdateSlaPoliciesRequest request, Guid actorId, CancellationToken cancellationToken = default)
    {
        var policies = await db.SlaPolicies
            .Where(p => p.IsActive)
            .ToDictionaryAsync(p => p.Priority, cancellationToken);

        var changed = new List<string>();

        foreach (var input in request.Policies ?? [])
        {
            if (!policies.TryGetValue(input.Priority, out var policy))
            {
                policy = new SlaPolicy { Priority = input.Priority };
                db.SlaPolicies.Add(policy);
            }

            if (policy.ResponseHours != input.ResponseHours)
            {
                policy.ResponseHours = input.ResponseHours;
                changed.Add($"{input.Priority}.ResponseHours");
            }

            if (policy.ResolutionHours != input.ResolutionHours)
            {
                policy.ResolutionHours = input.ResolutionHours;
                changed.Add($"{input.Priority}.ResolutionHours");
            }
        }

        if (changed.Count > 0)
        {
            db.SettingsAudit.Add(new SettingsAuditEntry
            {
                Area = AuditArea,
                ChangedFields = string.Join(",", changed),
                ChangedById = actorId
            });

            await db.SaveChangesAsync(cancellationToken);
        }

        return await GetAsync(cancellationToken);
    }
}
