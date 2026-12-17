namespace OpsDesk.Application.Categories;

/// <summary>
/// Funções do pg_trgm para usar em LINQ. O mapeamento para SQL está no
/// <c>OpsDeskDbContext</c>; chamadas fora de uma consulta não têm como funcionar.
/// </summary>
public static class Trigram
{
    /// <summary><c>similarity(a, b)</c>: de 0 a 1, a fração de trigramas em comum.</summary>
    public static float Similarity(string a, string b) =>
        throw new InvalidOperationException("Trigram.Similarity só funciona dentro de uma consulta do EF Core.");
}

/// <summary>Um chamado encerrado parecido com o novo, e o quanto.</summary>
public record SimilarTicket(Guid CategoryId, string CategoryName, string Code, float Similarity);

/// <summary>
/// A categoria pelos chamados parecidos (especificação, seção 7.3), para quando nenhuma
/// palavra-chave decide.
///
/// O critério é rígido de propósito, porque no e-mail a categoria é aplicada sem ninguém
/// olhar: pelo menos <see cref="MinimumAgreeing"/> chamados bem parecidos na mesma
/// categoria, e eles precisam ser dois terços dos parecidos. Título genérico — "Problema",
/// "Ajuda" — parece com chamados de toda categoria, e não chega a dois terços em nenhuma.
/// </summary>
public static class SimilarTicketVote
{
    /// <summary>Semelhança de trigramas mínima entre os títulos, de 0 a 1.</summary>
    public const float MinimumSimilarity = 0.5f;

    /// <summary>Quantos dos mais parecidos entram na votação.</summary>
    public const int SampleSize = 10;

    public const int MinimumAgreeing = 3;

    /// <summary>
    /// Título curto demais parece com qualquer coisa: "VPN" contra "VPN caiu" já passa de
    /// metade dos trigramas.
    /// </summary>
    public const int MinimumTitleLength = 10;

    public static CategoryClassification? Decide(IReadOnlyCollection<SimilarTicket> similar)
    {
        var considered = similar
            .Where(s => s.Similarity >= MinimumSimilarity)
            .OrderByDescending(s => s.Similarity)
            .Take(SampleSize)
            .ToList();

        var winner = considered
            .GroupBy(s => s.CategoryId)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();

        if (winner is null || winner.Count() < MinimumAgreeing || winner.Count() * 3 < considered.Count * 2)
        {
            return null;
        }

        // Já em ordem de semelhança: o primeiro do grupo é o mais parecido.
        var closest = winner.First();

        return new CategoryClassification(
            closest.CategoryId, closest.CategoryName, Keyword: null,
            CategoryClassificationBasis.SimilarTickets, closest.Code);
    }
}
