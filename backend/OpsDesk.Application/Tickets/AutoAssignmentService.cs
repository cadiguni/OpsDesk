using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Application.Tickets;

/// <summary>
/// Atribuição automática do chamado novo (especificação, seção 10.1).
///
/// Primeiro os responsáveis da categoria; se nenhum está disponível, o rodízio entre os
/// técnicos. Em cada grupo vai para quem recebeu há mais tempo — quem nunca recebeu vem
/// antes de todos —, e isso é o rodízio. Disponível é estar ativo, na equipe e não
/// ausente.
///
/// O rodízio é aproximado sob concorrência: dois chamados abertos no mesmo instante podem
/// ir para a mesma pessoa. É uma troca consciente — travar a escolha custaria uma
/// serialização das aberturas para proteger uma justiça de fila que se acerta no chamado
/// seguinte.
/// </summary>
public class AutoAssignmentService(IOpsDeskDbContext db, IClock clock)
{
    /// <summary>
    /// Escolhe o responsável e o põe no chamado ainda não gravado, marcando o motivo para o
    /// histórico e a notificação. Não faz nada com a atribuição desligada, ou se não há
    /// ninguém disponível.
    /// </summary>
    public async Task AssignAsync(Ticket ticket, CancellationToken cancellationToken = default)
    {
        var enabled = await db.SystemSettings
            .AsNoTracking()
            .AnyAsync(s => s.AutoAssignmentEnabled, cancellationToken);

        if (!enabled || ticket.AssignedTechnicianId is not null)
        {
            return;
        }

        var now = clock.UtcNow;

        var categoryAssignees = await db.Categories
            .AsNoTracking()
            .Where(c => c.Id == ticket.CategoryId)
            .Select(c => c.AssigneeIds)
            .SingleOrDefaultAsync(cancellationToken) ?? [];

        var available = db.Users.Where(u =>
            u.IsActive
            && (u.Role == UserRole.Technician || u.Role == UserRole.Manager)
            && (u.AbsentUntil == null || u.AbsentUntil <= now));

        var (chosen, basis) = await NextAsync(available.Where(u => categoryAssignees.Contains(u.Id)), cancellationToken) is { } byCategory
            ? (byCategory, AutoAssignmentBasis.Category)
            // O rodízio de reserva é só entre técnicos: administrador entra na atribuição
            // automática quando é responsável de uma categoria, e não por padrão.
            : (await NextAsync(available.Where(u => u.Role == UserRole.Technician), cancellationToken),
                AutoAssignmentBasis.Rotation);

        if (chosen is null)
        {
            return;
        }

        chosen.LastAutoAssignedAt = now;
        ticket.AssignedTechnicianId = chosen.Id;
        ticket.AutoAssignment = basis;
    }

    private static Task<User?> NextAsync(IQueryable<User> candidates, CancellationToken cancellationToken) =>
        candidates
            .OrderBy(u => u.LastAutoAssignedAt != null)
            .ThenBy(u => u.LastAutoAssignedAt)
            .ThenBy(u => u.Name)
            .ThenBy(u => u.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
