using FluentValidation;
using OpsDesk.Application.Categories;
using OpsDesk.Application.Common;

namespace OpsDesk.Application.Tags;

/// <summary>Tag como a equipe a vê no chamado e no autocompletar.</summary>
public record TagItem(Guid Id, string Name);

/// <summary>Sugestão do autocompletar: as mais usadas primeiro.</summary>
public record TagOption(Guid Id, string Name, int TicketCount);

public record AddTagRequest(string Name);

public class AddTagRequestValidator : AbstractValidator<AddTagRequest>
{
    public AddTagRequestValidator()
    {
        RuleFor(r => r.Name)
            .Must(name => TagName.Normalize(name).Length > 0)
            .WithMessage("Informe o nome da tag, com ao menos uma letra ou número.")
            .Must(name => TagName.Clean(name).Length <= TagName.MaxLength)
            .WithMessage($"A tag pode ter no máximo {TagName.MaxLength} caracteres.");
    }
}

public abstract record ChangeTicketTagsResult
{
    public sealed record Changed(IReadOnlyList<TagItem> Tags) : ChangeTicketTagsResult;

    public sealed record TicketNotFound : ChangeTicketTagsResult;

    public sealed record TagNotOnTicket : ChangeTicketTagsResult;

    public sealed record TooMany : ChangeTicketTagsResult
    {
        public string Message => $"Um chamado pode ter no máximo {TagName.MaxPerTicket} tags.";
    }
}

// ----- Administração -----

public record ManagedTagFilter(string? Search)
{
    public PageRequest Page { get; init; } = new();
}

public record ManagedTag(Guid Id, string Name, DateTimeOffset CreatedAt, int OpenTickets, int TotalTickets);

public record RenameTagRequest(string Name);

public class RenameTagRequestValidator : AbstractValidator<RenameTagRequest>
{
    public RenameTagRequestValidator()
    {
        RuleFor(r => r.Name)
            .Must(name => TagName.Normalize(name).Length > 0)
            .WithMessage("Informe o nome da tag, com ao menos uma letra ou número.")
            .Must(name => TagName.Clean(name).Length <= TagName.MaxLength)
            .WithMessage($"A tag pode ter no máximo {TagName.MaxLength} caracteres.");
    }
}

/// <summary>Junta a tag da rota nesta, que fica; a da rota deixa de existir.</summary>
public record MergeTagRequest(Guid TargetId);

public abstract record ManageTagResult
{
    public sealed record Saved(ManagedTag Tag) : ManageTagResult;

    public sealed record Deleted : ManageTagResult;

    public sealed record TagNotFound : ManageTagResult;

    /// <summary>
    /// O nome novo é, sem acento nem maiúscula, o de outra tag. Renomear daria duas iguais;
    /// o caminho é mesclar.
    /// </summary>
    public sealed record NameTaken(string ExistingName) : ManageTagResult
    {
        public string Message => $"Já existe a tag \"{ExistingName}\". Para juntar as duas, use mesclar.";
    }

    public sealed record SameTag : ManageTagResult
    {
        public string Message => "Escolha outra tag para mesclar.";
    }
}

/// <summary>
/// As regras do nome de tag num lugar só. A comparação é a mesma das palavras-chave de
/// categoria: sem acento, minúscula, pontuação como espaço.
/// </summary>
public static class TagName
{
    public const int MaxLength = 40;

    public const int MaxPerTicket = 20;

    /// <summary>Sem espaço sobrando nem espaço repetido no meio.</summary>
    public static string Clean(string? name) =>
        string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string Normalize(string? name) => CategoryClassifier.Normalize(name);
}
