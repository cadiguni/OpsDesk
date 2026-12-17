using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Authorization;
using OpsDesk.Domain.Entities;

namespace OpsDesk.Application.Tags;

/// <summary>
/// Tags no dia a dia da equipe (especificação, seção 7.2): pôr, tirar e o autocompletar.
///
/// Só a equipe chega aqui — as rotas exigem a política de equipe —, e mesmo assim o chamado
/// passa por <c>VisibleTo</c>, como toda leitura de chamado (invariante 1). O histórico de
/// pôr e tirar é do interceptor, não deste serviço.
/// </summary>
public class TagService(IOpsDeskDbContext db, IClock clock)
{
    public const int SuggestionLimit = 20;

    /// <summary>
    /// Para o autocompletar: as que contêm o termo, as mais usadas primeiro. Sem termo, as
    /// mais usadas de todas.
    /// </summary>
    public Task<List<TagOption>> SearchAsync(string? search, CancellationToken cancellationToken = default)
    {
        var query = db.Tags.AsNoTracking();
        var term = TagName.Normalize(search);

        if (term.Length > 0)
        {
            query = query.Where(t => t.NormalizedName.Contains(term));
        }

        // Ordena antes de projetar: depois do construtor do record o EF não traduz mais o
        // OrderBy para SQL, e a rota respondia 500.
        return query
            .OrderByDescending(t => t.Tickets.Count)
            .ThenBy(t => t.Name)
            .Take(SuggestionLimit)
            .Select(t => new TagOption(t.Id, t.Name, t.Tickets.Count))
            .ToListAsync(cancellationToken);
    }

    /// <returns>Nulo quando o chamado não existe para quem pergunta.</returns>
    public async Task<List<TagItem>?> ListAsync(
        Guid ticketId, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        if (!viewer.IsStaff || !await db.Tickets.VisibleTo(viewer).AnyAsync(t => t.Id == ticketId, cancellationToken))
        {
            return null;
        }

        return await TagsOfAsync(ticketId, cancellationToken);
    }

    /// <summary>
    /// Põe a tag no chamado, criando-a se ainda não existe. Pela forma normalizada: digitar
    /// "VPN" num chamado e "vpn" em outro dá a mesma tag. Pôr de novo a que já está não muda
    /// nada, nem o histórico.
    /// </summary>
    public async Task<ChangeTicketTagsResult> AddAsync(
        Guid ticketId, AddTagRequest request, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        if (!viewer.IsStaff || !await db.Tickets.VisibleTo(viewer).AnyAsync(t => t.Id == ticketId, cancellationToken))
        {
            return new ChangeTicketTagsResult.TicketNotFound();
        }

        var tag = await FindOrCreateAsync(request.Name, cancellationToken);

        if (await db.TicketTags.AnyAsync(tt => tt.TicketId == ticketId && tt.TagId == tag.Id, cancellationToken))
        {
            return new ChangeTicketTagsResult.Changed(await TagsOfAsync(ticketId, cancellationToken));
        }

        if (await db.TicketTags.CountAsync(tt => tt.TicketId == ticketId, cancellationToken) >= TagName.MaxPerTicket)
        {
            return new ChangeTicketTagsResult.TooMany();
        }

        db.TicketTags.Add(new TicketTag
        {
            TicketId = ticketId,
            Tag = tag,
            TagId = tag.Id,
            AddedById = viewer.UserId,
            AddedAt = clock.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Duas pessoas pondo a mesma tag ao mesmo tempo: a outra gravou primeiro, e o
            // resultado é o mesmo. Qualquer outra falha segue adiante.
            if (!await db.TicketTags.AsNoTracking()
                    .AnyAsync(tt => tt.TicketId == ticketId && tt.TagId == tag.Id, cancellationToken))
            {
                throw;
            }
        }

        return new ChangeTicketTagsResult.Changed(await TagsOfAsync(ticketId, cancellationToken));
    }

    public async Task<ChangeTicketTagsResult> RemoveAsync(
        Guid ticketId, Guid tagId, TicketViewer viewer, CancellationToken cancellationToken = default)
    {
        if (!viewer.IsStaff || !await db.Tickets.VisibleTo(viewer).AnyAsync(t => t.Id == ticketId, cancellationToken))
        {
            return new ChangeTicketTagsResult.TicketNotFound();
        }

        // Com a tag carregada: o interceptor grava o nome dela no histórico.
        var link = await db.TicketTags
            .Include(tt => tt.Tag)
            .SingleOrDefaultAsync(tt => tt.TicketId == ticketId && tt.TagId == tagId, cancellationToken);

        if (link is null)
        {
            return new ChangeTicketTagsResult.TagNotOnTicket();
        }

        db.TicketTags.Remove(link);
        await db.SaveChangesAsync(cancellationToken);

        return new ChangeTicketTagsResult.Changed(await TagsOfAsync(ticketId, cancellationToken));
    }

    /// <summary>
    /// As tags de vários chamados de uma vez, para a página da lista: uma consulta, e não
    /// uma por cartão.
    /// </summary>
    public async Task<Dictionary<Guid, List<TagItem>>> OfTicketsAsync(
        IReadOnlyCollection<Guid> ticketIds, CancellationToken cancellationToken = default)
    {
        if (ticketIds.Count == 0)
        {
            return [];
        }

        var rows = await db.TicketTags
            .AsNoTracking()
            .Where(tt => ticketIds.Contains(tt.TicketId))
            .OrderBy(tt => tt.Tag.Name)
            .Select(tt => new { tt.TicketId, tt.TagId, tt.Tag.Name })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(r => r.TicketId)
            .ToDictionary(g => g.Key, g => g.Select(r => new TagItem(r.TagId, r.Name)).ToList());
    }

    private Task<List<TagItem>> TagsOfAsync(Guid ticketId, CancellationToken cancellationToken) =>
        db.TicketTags
            .AsNoTracking()
            .Where(tt => tt.TicketId == ticketId)
            .OrderBy(tt => tt.Tag.Name)
            .Select(tt => new TagItem(tt.TagId, tt.Tag.Name))
            .ToListAsync(cancellationToken);

    private async Task<Tag> FindOrCreateAsync(string name, CancellationToken cancellationToken)
    {
        var normalized = TagName.Normalize(name);

        if (await db.Tags.SingleOrDefaultAsync(t => t.NormalizedName == normalized, cancellationToken) is { } existing)
        {
            return existing;
        }

        var tag = new Tag { Name = TagName.Clean(name), NormalizedName = normalized };
        db.Tags.Add(tag);

        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return tag;
        }
        catch (DbUpdateException)
        {
            // Outra pessoa criou a mesma tag no mesmo instante; o índice único barrou a
            // segunda, e vale a dela.
            db.Tags.Entry(tag).State = EntityState.Detached;

            return await db.Tags.SingleAsync(t => t.NormalizedName == normalized, cancellationToken);
        }
    }
}
