using FluentValidation;

namespace OpsDesk.Application.Categories;

public class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public const int MaxKeywords = 40;

    /// <summary>É também o tamanho da coluna <c>Ticket.AutoCategoryKeyword</c>.</summary>
    public const int MaxKeywordLength = 60;

    public SaveCategoryRequestValidator()
    {
        // Os limites são os da coluna (CategoryConfiguration). Estourar aqui dá mensagem;
        // estourar no banco daria 500.
        RuleFor(r => r.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Informe o nome da categoria.")
            .MaximumLength(100).WithMessage("O nome pode ter no máximo 100 caracteres.");

        RuleFor(r => r.Description)
            .MaximumLength(500).WithMessage("A descrição pode ter no máximo 500 caracteres.");

        RuleFor(r => r.Keywords)
            .Must(k => k is null || k.Count <= MaxKeywords)
            .WithMessage($"Use no máximo {MaxKeywords} palavras-chave.");

        RuleForEach(r => r.Keywords)
            .Must(k => k is not null && k.Trim().Length <= MaxKeywordLength)
            .WithMessage($"Cada palavra-chave pode ter no máximo {MaxKeywordLength} caracteres.");
    }
}
