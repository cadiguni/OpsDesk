using System.Globalization;
using System.Text;

namespace OpsDesk.Application.Categories;

/// <summary>Uma categoria como o classificador a enxerga.</summary>
public record ClassifiableCategory(Guid Id, string Name, IReadOnlyList<string> Keywords);

/// <summary>O que decidiu a categoria: uma palavra-chave ou os chamados parecidos.</summary>
public enum CategoryClassificationBasis
{
    Keyword,
    SimilarTickets
}

/// <summary>
/// A categoria escolhida e o porquê: a palavra-chave que pesou mais, ou o código do chamado
/// encerrado mais parecido. O código é de chamado de terceiro e nunca vai ao solicitante —
/// a sugestão do portal responde com <see cref="CategorySuggestion"/>, sem ele.
/// </summary>
public record CategoryClassification(
    Guid CategoryId,
    string CategoryName,
    string? Keyword,
    CategoryClassificationBasis Basis = CategoryClassificationBasis.Keyword,
    string? SimilarTicketCode = null);

/// <summary>A sugestão da abertura pelo portal, para qualquer perfil.</summary>
public record CategorySuggestion(Guid CategoryId, string CategoryName, string? Keyword, CategoryClassificationBasis Basis)
{
    public static CategorySuggestion From(CategoryClassification classification) => new(
        classification.CategoryId, classification.CategoryName, classification.Keyword, classification.Basis);
}

/// <summary>
/// Classificação do chamado pelas palavras-chave das categorias (especificação, seção 7.1).
///
/// Deliberadamente simples e previsível: cada palavra-chave encontrada soma pontos para a
/// sua categoria — três no título, um só na descrição —, e ganha a categoria com mais
/// pontos. Empate não decide nada, e a triagem escolhe. É a mesma ideia das regras de
/// SPAM: a equipe enxerga por que o chamado foi parar ali e corrige a regra, em vez de
/// adivinhar o que um modelo aprendeu.
///
/// Prioridade nunca passa por aqui. A triagem da prioridade é da equipe.
/// </summary>
public static class CategoryClassifier
{
    public const int TitleWeight = 3;
    public const int DescriptionWeight = 1;

    /// <summary>
    /// Só o começo da descrição. No e-mail, o fim costuma ser assinatura e mensagem citada,
    /// e uma palavra do rodapé da empresa decidiria a categoria de todo chamado.
    /// </summary>
    public const int DescriptionLimit = 2_000;

    public static CategoryClassification? Classify(
        string title, string? description, IEnumerable<ClassifiableCategory> categories)
    {
        var titleText = Pad(Normalize(title));
        var descriptionText = Pad(Normalize(Limit(description)));

        var scored = new List<(ClassifiableCategory Category, int Score, string Keyword, int KeywordScore)>();

        foreach (var category in categories)
        {
            var score = 0;
            string? best = null;
            var bestScore = 0;

            foreach (var keyword in category.Keywords.DistinctBy(KeyOf))
            {
                var points = (Matches(titleText, keyword) ? TitleWeight : 0)
                             + (Matches(descriptionText, keyword) ? DescriptionWeight : 0);

                score += points;

                if (points > bestScore)
                {
                    best = keyword;
                    bestScore = points;
                }
            }

            if (score > 0)
            {
                scored.Add((category, score, best!, bestScore));
            }
        }

        if (scored.Count == 0)
        {
            return null;
        }

        var ranked = scored.OrderByDescending(s => s.Score).ToList();

        if (ranked.Count > 1 && ranked[0].Score == ranked[1].Score)
        {
            return null;
        }

        var winner = ranked[0];

        return new CategoryClassification(winner.Category.Id, winner.Category.Name, winner.Keyword);
    }

    /// <summary>
    /// A palavra-chave aparece no texto como palavra inteira — ou, terminando em <c>*</c>,
    /// como começo de palavra: <c>impressora*</c> casa "impressoras". Expressões de mais de
    /// uma palavra valem: <c>sem internet</c>.
    /// </summary>
    public static bool Matches(string paddedText, string keyword)
    {
        var prefix = keyword.TrimEnd().EndsWith('*');
        var normalized = Normalize(keyword.Replace("*", " "));

        if (normalized.Length == 0)
        {
            return false;
        }

        return paddedText.Contains(prefix ? $" {normalized}" : $" {normalized} ", StringComparison.Ordinal);
    }

    /// <summary>
    /// Sem acento, minúsculo, e tudo que não é letra nem número vira espaço: "Wi-Fi" vira
    /// "wi fi", e "não conecta!" vira "nao conecta". Palavra-chave e texto passam pela mesma
    /// conta, então "e-mail" casa "E-mail" e "e mail", mas não "email".
    /// </summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        var builder = new StringBuilder(value.Length);
        var lastWasSpace = true;

        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                lastWasSpace = false;
            }
            else if (!lastWasSpace)
            {
                builder.Append(' ');
                lastWasSpace = true;
            }
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// A forma de comparar duas palavras-chave entre si: normalizada, mantendo o <c>*</c>
    /// do fim, que muda o significado.
    /// </summary>
    public static string KeyOf(string keyword)
    {
        var normalized = Normalize(keyword.Replace("*", " "));

        return keyword.TrimEnd().EndsWith('*') ? normalized + "*" : normalized;
    }

    private static string Pad(string normalized) => $" {normalized} ";

    private static string? Limit(string? text) =>
        text is { Length: > DescriptionLimit } ? text[..DescriptionLimit] : text;
}
