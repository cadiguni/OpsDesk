using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Inbound;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Application.Categories;

/// <summary>O que a pessoa já escreveu na abertura pelo portal.</summary>
public record CategorySuggestionRequest(string Title, string? Description);

public class CategorySuggestionRequestValidator : AbstractValidator<CategorySuggestionRequest>
{
    public CategorySuggestionRequestValidator()
    {
        // Os limites da abertura (CreateTicketRequestValidator): a sugestão nunca recebe mais
        // do que o chamado aceitaria.
        RuleFor(r => r.Title).NotNull().MaximumLength(200);
        RuleFor(r => r.Description).MaximumLength(20_000);
    }
}

/// <summary>
/// A classificação da categoria contra o banco, em duas etapas: primeiro as palavras-chave
/// (<see cref="CategoryClassifier"/>, especificação, seção 7.1), e, quando nenhuma decide, os
/// chamados parecidos já encerrados (<see cref="SimilarTicketVote"/>, seção 7.3). Serve aos
/// dois usos — a categoria aplicada ao chamado aberto por e-mail e a sugestão na abertura
/// pelo portal.
/// </summary>
public class CategoryClassificationService(IOpsDeskDbContext db)
{
    /// <summary>
    /// Só chamado resolvido ou fechado vota: a equipe já teve a chance de corrigir a
    /// categoria dele. Contar os abertos faria a classificação errada de hoje confirmar a de
    /// amanhã. Cancelado fica de fora, como em todo indicador.
    /// </summary>
    private static readonly TicketStatus[] Voting = [TicketStatus.Resolved, TicketStatus.Closed];

    public async Task<CategoryClassification?> ClassifyAsync(
        string title, string? description, CancellationToken cancellationToken = default)
    {
        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive && c.Keywords.Count > 0)
            .Select(c => new ClassifiableCategory(c.Id, c.Name, c.Keywords))
            .ToListAsync(cancellationToken);

        return CategoryClassifier.Classify(title, description, categories)
               ?? await BySimilarTicketsAsync(title, cancellationToken);
    }

    /// <summary>
    /// Só o título: é o resumo que a pessoa escreveu, e a descrição de um e-mail traz
    /// assinatura e mensagem citada, que aproximariam chamados que não têm nada em comum.
    /// </summary>
    private async Task<CategoryClassification?> BySimilarTicketsAsync(string title, CancellationToken cancellationToken)
    {
        var text = title.Trim().ToLowerInvariant();

        if (text.Length < SimilarTicketVote.MinimumTitleLength
            || text == InboundEmailProcessor.UntitledSubject.ToLowerInvariant())
        {
            return null;
        }

        var similar = await db.Tickets
            .AsNoTracking()
            .Where(t => Voting.Contains(t.Status) && t.Category.IsActive)
            .Select(t => new
            {
                t.CategoryId,
                CategoryName = t.Category.Name,
                t.Code,
                Similarity = Trigram.Similarity(t.Title.ToLower(), text)
            })
            .Where(t => t.Similarity >= SimilarTicketVote.MinimumSimilarity)
            .OrderByDescending(t => t.Similarity)
            .Take(SimilarTicketVote.SampleSize)
            .ToListAsync(cancellationToken);

        return SimilarTicketVote.Decide(
            similar.Select(s => new SimilarTicket(s.CategoryId, s.CategoryName, s.Code, s.Similarity)).ToList());
    }
}
