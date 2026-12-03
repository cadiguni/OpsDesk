using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;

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
/// O <see cref="CategoryClassifier"/> contra o catálogo do banco: só categorias ativas, e só
/// as que têm palavra-chave. Serve aos dois usos da seção 7.1 do README — a categoria
/// aplicada ao chamado aberto por e-mail e a sugestão na abertura pelo portal.
/// </summary>
public class CategoryClassificationService(IOpsDeskDbContext db)
{
    public async Task<CategoryClassification?> ClassifyAsync(
        string title, string? description, CancellationToken cancellationToken = default)
    {
        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive && c.Keywords.Count > 0)
            .Select(c => new ClassifiableCategory(c.Id, c.Name, c.Keywords))
            .ToListAsync(cancellationToken);

        return CategoryClassifier.Classify(title, description, categories);
    }
}
