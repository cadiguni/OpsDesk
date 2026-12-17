using OpsDesk.Application.Common;

namespace OpsDesk.Application.Categories;

/// <summary>Filtro da listagem de administração. Nulo quer dizer "qualquer".</summary>
public record ManagedCategoryFilter(string? Search, bool? IsActive)
{
    public PageRequest Page { get; init; } = new();
}

/// <summary>
/// Categoria vista pelo gestor. As contagens estão aqui para a tela mostrar o peso de
/// desativar ou renomear antes do clique.
/// </summary>
public record ManagedCategory(
    Guid Id,
    string Name,
    string? Description,
    IReadOnlyList<string> Keywords,
    bool IsActive,
    DateTimeOffset CreatedAt,
    int OpenTickets,
    int TotalTickets,
    CategoryClassificationStats Classification,
    IReadOnlyList<CategoryAssignee> Assignees);

/// <summary>Responsável da categoria na atribuição automática (especificação, seção 10.1).</summary>
public record CategoryAssignee(Guid Id, string Name);

/// <summary>
/// O acerto das palavras-chave da categoria: quantos chamados a classificação automática pôs
/// nela, e quantos desses a equipe tirou de lá depois. Muitos reclassificados pedem
/// palavra-chave melhor.
/// </summary>
public record CategoryClassificationStats(int Classified, int Reclassified);

/// <summary>
/// Criação e edição usam o mesmo corpo, inteiro de uma vez. Palavras-chave ausentes valem
/// como lista vazia: a categoria deixa de classificar.
/// </summary>
/// <param name="AssigneeIds">
/// Quem recebe os chamados novos da categoria, em rodízio. Nulo na edição mantém os atuais,
/// para quem não manda o campo não apagar a escolha de ninguém.
/// </param>
public record SaveCategoryRequest(
    string Name, string? Description, IReadOnlyList<string>? Keywords = null, IReadOnlyList<Guid>? AssigneeIds = null);

public record ChangeCategoryActivationRequest(bool IsActive);

public abstract record SaveCategoryResult
{
    public sealed record Saved(ManagedCategory Category) : SaveCategoryResult;

    public sealed record CategoryNotFound : SaveCategoryResult;

    /// <summary>
    /// Já existe categoria com esse nome, ativa ou não, sem diferenciar maiúsculas.
    ///
    /// Desativada conta de propósito: "VPN" e "vpn" no mesmo catálogo confundem o
    /// dashboard, que agrupa por nome, e reativar uma delas depois daria duas iguais.
    /// </summary>
    public sealed record NameTaken : SaveCategoryResult
    {
        public string Message => "Já existe uma categoria com esse nome. Reative-a ou escolha outro nome.";
    }

    /// <summary>
    /// A palavra-chave já é de outra categoria, ativa ou não. Duas categorias com a mesma
    /// palavra empatam sempre que ela aparece, e o empate não classifica nada: aceitar
    /// seria configurar uma regra que nunca age.
    /// </summary>
    public sealed record KeywordTaken(string Keyword, string CategoryName) : SaveCategoryResult
    {
        public string Message => $"A palavra-chave \"{Keyword}\" já está na categoria {CategoryName}.";
    }

    /// <summary>
    /// Desativar a última categoria ativa. Sem nenhuma, ninguém consegue abrir chamado e o
    /// <c>/ready</c> reprova a instalação — o que tira a API do balanceador.
    /// </summary>
    public sealed record AssigneeInvalid : SaveCategoryResult
    {
        public string Message => "Responsável precisa ser técnico ou administrador ativo.";
    }

    public sealed record LastActiveCategory : SaveCategoryResult
    {
        public string Message => "Esta é a única categoria ativa. Crie ou reative outra antes de desativá-la.";
    }
}
