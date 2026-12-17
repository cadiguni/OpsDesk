using OpsDesk.Domain.Common;

namespace OpsDesk.Domain.Entities;

/// <summary>Categoria do chamado. Escolhida pelo solicitante na abertura.</summary>
public class Category : IHasUpdatedAt
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    /// <summary>
    /// Termos que classificam o chamado aberto por e-mail nesta categoria e geram a sugestão
    /// na abertura pelo portal (especificação, seção 7.1). Como o administrador digitou; a
    /// comparação ignora acento e maiúscula, e um <c>*</c> no fim casa o começo da palavra.
    /// </summary>
    public List<string> Keywords { get; set; } = [];

    /// <summary>
    /// Quem recebe, em rodízio, os chamados novos desta categoria quando a atribuição
    /// automática está ligada (especificação, seção 10.1). Identificadores, como as palavras-chave
    /// são texto: quem saiu da equipe ou foi desativado é ignorado na hora de escolher.
    /// </summary>
    public List<Guid> AssigneeIds { get; set; } = [];

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<Ticket> Tickets { get; set; } = [];
}
