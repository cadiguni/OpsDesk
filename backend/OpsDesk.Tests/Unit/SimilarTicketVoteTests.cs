using OpsDesk.Application.Categories;

namespace OpsDesk.Tests.Unit;

/// <summary>O critério rígido da categoria pelos chamados parecidos (especificação, seção 7.3).</summary>
public class SimilarTicketVoteTests
{
    private static readonly Guid Network = Guid.NewGuid();
    private static readonly Guid Printer = Guid.NewGuid();

    private static SimilarTicket Like(Guid category, float similarity, string code = "OPS-000001") =>
        new(category, category == Network ? "Rede" : "Impressora", code, similarity);

    [Fact]
    public void Tres_parecidos_na_mesma_categoria_decidem_e_o_codigo_e_o_do_mais_parecido()
    {
        var result = SimilarTicketVote.Decide(
        [
            Like(Network, 0.6f, "OPS-000010"),
            Like(Network, 0.9f, "OPS-000020"),
            Like(Network, 0.7f, "OPS-000030")
        ]);

        Assert.Equal(Network, result!.CategoryId);
        Assert.Equal(CategoryClassificationBasis.SimilarTickets, result.Basis);
        Assert.Equal("OPS-000020", result.SimilarTicketCode);
        Assert.Null(result.Keyword);
    }

    [Fact]
    public void Dois_parecidos_nao_bastam()
    {
        Assert.Null(SimilarTicketVote.Decide([Like(Network, 0.9f), Like(Network, 0.9f)]));
    }

    [Fact]
    public void Abaixo_da_semelhanca_minima_nao_conta()
    {
        Assert.Null(SimilarTicketVote.Decide([Like(Network, 0.9f), Like(Network, 0.9f), Like(Network, 0.49f)]));
    }

    [Fact]
    public void Precisa_de_dois_tercos_dos_parecidos()
    {
        // 3 de 5 é menos de dois terços: o título parece com chamados de categorias diferentes.
        Assert.Null(SimilarTicketVote.Decide(
        [
            Like(Network, 0.8f), Like(Network, 0.8f), Like(Network, 0.8f),
            Like(Printer, 0.8f), Like(Printer, 0.8f)
        ]));

        // 4 de 6 é exatamente dois terços, e decide.
        Assert.Equal(Network, SimilarTicketVote.Decide(
        [
            Like(Network, 0.8f), Like(Network, 0.8f), Like(Network, 0.8f), Like(Network, 0.8f),
            Like(Printer, 0.8f), Like(Printer, 0.8f)
        ])!.CategoryId);
    }

    [Fact]
    public void So_os_mais_parecidos_votam()
    {
        // Sete de Impressora bem parecidos e seis de Rede menos parecidos. Com os treze, 7/13
        // não chegaria a dois terços; com os dez mais parecidos, é 7/10 e decide.
        var similar = Enumerable.Range(0, 6).Select(_ => Like(Network, 0.55f))
            .Concat(Enumerable.Range(0, 7).Select(_ => Like(Printer, 0.9f)))
            .ToList();

        Assert.Equal(Printer, SimilarTicketVote.Decide(similar)!.CategoryId);
    }

    [Fact]
    public void Nenhum_parecido_nao_decide()
    {
        Assert.Null(SimilarTicketVote.Decide([]));
    }
}
