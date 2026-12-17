using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Authorization;
using OpsDesk.Application.Tickets;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Application.Staff;

/// <summary>
/// Até quando a pessoa está fora. O instante é exclusivo: a interface manda o início do dia
/// seguinte ao último dia de ausência, já calculado no fuso do expediente. Nulo tira a
/// ausência.
/// </summary>
public record SetAbsenceRequest(DateTimeOffset? AbsentUntil);

public abstract record SetAbsenceResult
{
    public sealed record Saved(StaffOption Person) : SetAbsenceResult;

    public sealed record NotFound : SetAbsenceResult;

    public sealed record Forbidden : SetAbsenceResult;

    public sealed record Invalid(string Message) : SetAbsenceResult;
}

/// <summary>
/// Ausência da equipe (especificação, seção 10.1): férias, folga. Quem está ausente sai da
/// atribuição automática, e a equipe vê o aviso nos chamados da pessoa para passá-los a
/// quem está trabalhando. A ausência não mexe sozinha em chamado nenhum.
///
/// A própria pessoa marca a sua; o administrador marca a de qualquer um da equipe.
/// </summary>
public class StaffAbsenceService(IOpsDeskDbContext db, IClock clock)
{
    /// <summary>Ausência mais longa que isso é afastamento, e a conta deve ser desativada.</summary>
    public static readonly TimeSpan MaximumLength = TimeSpan.FromDays(366);

    public async Task<SetAbsenceResult> SetAsync(
        Guid userId, SetAbsenceRequest request, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        if (userId != viewer.UserId && viewer.Role != UserRole.Manager)
        {
            return new SetAbsenceResult.Forbidden();
        }

        var user = await db.Users.SingleOrDefaultAsync(
            u => u.Id == userId && u.IsActive && (u.Role == UserRole.Technician || u.Role == UserRole.Manager),
            cancellationToken);

        if (user is null)
        {
            return new SetAbsenceResult.NotFound();
        }

        var now = clock.UtcNow;

        // UTC antes de gravar: a interface manda o instante com o deslocamento de São Paulo,
        // e o Npgsql recusa timestamptz com deslocamento diferente de zero.
        var until = request.AbsentUntil?.ToUniversalTime();

        if (until <= now)
        {
            return new SetAbsenceResult.Invalid("A volta precisa ser depois de hoje.");
        }

        if (until > now + MaximumLength)
        {
            return new SetAbsenceResult.Invalid(
                "A ausência pode ter no máximo um ano. Para um afastamento mais longo, desative a conta.");
        }

        if (user.AbsentUntil != until)
        {
            user.AbsentUntil = until;
            await db.SaveChangesAsync(cancellationToken);
        }

        return new SetAbsenceResult.Saved(new StaffOption(user.Id, user.Name, user.Role, user.AbsentUntil));
    }
}
