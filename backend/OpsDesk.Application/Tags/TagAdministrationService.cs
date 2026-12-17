using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Common;
using OpsDesk.Domain.Tickets;

namespace OpsDesk.Application.Tags;

/// <summary>
/// Catálogo de tags pelo administrador (especificação, seção 13.17): renomear, mesclar e excluir.
/// Criar não está aqui — tag nasce quando alguém da equipe a põe num chamado.
///
/// As três são operações de catálogo, e não eventos de chamado: não geram histórico em cada
/// chamado tocado. O histórico guarda o nome da tag no momento em que ela foi posta, e
/// continua dizendo a verdade sobre aquele momento.
/// </summary>
public class TagAdministrationService(IOpsDeskDbContext db, ILogger<TagAdministrationService> logger)
{
    public Task<PagedResult<ManagedTag>> ListAsync(ManagedTagFilter filter, CancellationToken cancellationToken = default)
    {
        var query = db.Tags.AsNoTracking();
        var term = TagName.Normalize(filter.Search);

        if (term.Length > 0)
        {
            query = query.Where(t => t.NormalizedName.Contains(term));
        }

        return Project(query.OrderBy(t => t.NormalizedName)).ToPagedResultAsync(filter.Page, cancellationToken);
    }

    /// <summary>
    /// Renomeia. Pode mudar só a grafia ("vpn" para "VPN"); virar o nome de outra tag não —
    /// para juntar as duas existe mesclar.
    /// </summary>
    public async Task<ManageTagResult> RenameAsync(
        Guid tagId, RenameTagRequest request, CancellationToken cancellationToken = default)
    {
        var tag = await db.Tags.SingleOrDefaultAsync(t => t.Id == tagId, cancellationToken);

        if (tag is null)
        {
            return new ManageTagResult.TagNotFound();
        }

        var normalized = TagName.Normalize(request.Name);

        if (await db.Tags.AsNoTracking()
                .Where(t => t.NormalizedName == normalized && t.Id != tagId)
                .Select(t => t.Name)
                .FirstOrDefaultAsync(cancellationToken) is { } existing)
        {
            return new ManageTagResult.NameTaken(existing);
        }

        var previous = tag.Name;
        tag.Name = TagName.Clean(request.Name);
        tag.NormalizedName = normalized;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return new ManageTagResult.NameTaken(tag.Name);
        }

        logger.LogInformation("Tag {TagId} renomeada de {Previous} para {Name}.", tag.Id, previous, tag.Name);

        return await SavedAsync(tag.Id, cancellationToken);
    }

    /// <summary>
    /// Junta a tag <paramref name="sourceId"/> em <paramref name="request"/>.TargetId: os
    /// chamados da primeira passam a ter a segunda, e a primeira deixa de existir. Chamado que
    /// já tinha as duas fica com uma.
    ///
    /// Uma instrução para copiar os vínculos, que o <c>ON CONFLICT</c> torna segura de
    /// repetir, e a exclusão da tag de origem depois — que leva os vínculos dela junto, pela
    /// chave estrangeira. Se a segunda falhar, repetir a mescla termina o trabalho.
    /// </summary>
    public async Task<ManageTagResult> MergeAsync(
        Guid sourceId, MergeTagRequest request, CancellationToken cancellationToken = default)
    {
        if (sourceId == request.TargetId)
        {
            return new ManageTagResult.SameTag();
        }

        var names = await db.Tags.AsNoTracking()
            .Where(t => t.Id == sourceId || t.Id == request.TargetId)
            .ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);

        if (names.Count != 2)
        {
            return new ManageTagResult.TagNotFound();
        }

        var targetId = request.TargetId;

        var moved = await db.ExecuteSqlAsync(
            $"""
             INSERT INTO ticket_tags (ticket_id, tag_id, added_by_id, added_at)
             SELECT ticket_id, {targetId}, added_by_id, added_at
             FROM ticket_tags
             WHERE tag_id = {sourceId}
             ON CONFLICT (ticket_id, tag_id) DO NOTHING
             """,
            cancellationToken);

        await db.Tags.Where(t => t.Id == sourceId).ExecuteDeleteAsync(cancellationToken);

        logger.LogInformation(
            "Tag {Source} ({SourceId}) mesclada em {Target} ({TargetId}); {Count} chamado(s) passaram para ela.",
            names[sourceId], sourceId, names[targetId], targetId, moved);

        return await SavedAsync(targetId, cancellationToken);
    }

    /// <summary>Exclui a tag e a tira de todos os chamados.</summary>
    public async Task<ManageTagResult> DeleteAsync(Guid tagId, CancellationToken cancellationToken = default)
    {
        var deleted = await db.Tags.Where(t => t.Id == tagId).ExecuteDeleteAsync(cancellationToken);

        if (deleted == 0)
        {
            return new ManageTagResult.TagNotFound();
        }

        logger.LogInformation("Tag {TagId} excluída.", tagId);

        return new ManageTagResult.Deleted();
    }

    private async Task<ManageTagResult> SavedAsync(Guid tagId, CancellationToken cancellationToken) =>
        new ManageTagResult.Saved(
            await Project(db.Tags.AsNoTracking().Where(t => t.Id == tagId)).SingleAsync(cancellationToken));

    private static IQueryable<ManagedTag> Project(IQueryable<Domain.Entities.Tag> tags) =>
        tags.Select(t => new ManagedTag(
            t.Id,
            t.Name,
            t.CreatedAt,
            t.Tickets.Count(tt => !TicketStatusMachine.Finished.Contains(tt.Ticket.Status)),
            t.Tickets.Count));
}
