using OpsDesk.Application.Categories;
using OpsDesk.Infrastructure.Persistence.Seed;

namespace OpsDesk.Tests.Unit;

public class CategoryClassifierTests
{
    private static readonly ClassifiableCategory Network = new(Guid.NewGuid(), "Rede", ["internet", "wi-fi", "sem conexao"]);
    private static readonly ClassifiableCategory Printer = new(Guid.NewGuid(), "Impressora", ["impressora*", "toner"]);
    private static readonly ClassifiableCategory Email = new(Guid.NewGuid(), "E-mail", ["outlook", "e-mail"]);

    private static readonly ClassifiableCategory[] Catalog = [Network, Printer, Email];

    [Fact]
    public void Palavra_no_titulo_escolhe_a_categoria_e_diz_qual_palavra_decidiu()
    {
        var result = CategoryClassifier.Classify("Internet caiu no 2º andar", null, Catalog);

        Assert.Equal(Network.Id, result!.CategoryId);
        Assert.Equal("internet", result.Keyword);
    }

    [Theory]
    [InlineData("Estou SEM CONEXÃO desde cedo")]
    [InlineData("Wi-Fi não funciona")]
    [InlineData("wi fi não funciona")]
    public void Acento_maiuscula_e_pontuacao_nao_importam(string title)
    {
        Assert.Equal(Network.Id, CategoryClassifier.Classify(title, null, Catalog)?.CategoryId);
    }

    [Fact]
    public void Asterisco_no_fim_casa_o_comeco_da_palavra()
    {
        Assert.Equal(Printer.Id, CategoryClassifier.Classify("As impressoras do financeiro travaram", null, Catalog)?.CategoryId);
    }

    [Fact]
    public void Sem_asterisco_a_palavra_precisa_estar_inteira()
    {
        // "internet" não está dentro de "intranet", e "toner" não casa "toneres" sem o asterisco.
        Assert.Null(CategoryClassifier.Classify("Intranet fora", "Pedido de toneres novos", Catalog));
    }

    [Fact]
    public void Titulo_pesa_mais_que_a_descricao()
    {
        var result = CategoryClassifier.Classify(
            "Outlook não abre",
            "Desde que a internet voltou o programa trava na abertura.",
            Catalog);

        Assert.Equal(Email.Id, result!.CategoryId);
    }

    [Fact]
    public void Empate_nao_decide_nada()
    {
        Assert.Null(CategoryClassifier.Classify("Outlook e internet fora", null, Catalog));
    }

    [Fact]
    public void Nada_encontrado_nao_decide_nada()
    {
        Assert.Null(CategoryClassifier.Classify("Cadeira quebrada", "A rodinha soltou.", Catalog));
    }

    [Fact]
    public void So_o_comeco_da_descricao_conta()
    {
        // O fim de um e-mail costuma ser assinatura e mensagem citada.
        var description = new string('x', CategoryClassifier.DescriptionLimit) + " toner";

        Assert.Null(CategoryClassifier.Classify("Pedido", description, Catalog));
    }

    [Fact]
    public void Palavra_repetida_na_mesma_categoria_conta_uma_vez()
    {
        var repeated = new ClassifiableCategory(Guid.NewGuid(), "Repetida", ["outlook", "Outlook", "OUTLOOK"]);
        var other = new ClassifiableCategory(Guid.NewGuid(), "Outra", ["caixa", "cheia"]);

        // Contada três vezes, "outlook" valeria 9 contra 6 e ganharia; contada uma vez, vale 3.
        var result = CategoryClassifier.Classify("Outlook com caixa cheia", null, [repeated, other]);

        Assert.Equal(other.Id, result?.CategoryId);
    }

    [Fact]
    public void Palavra_chave_so_de_simbolos_nao_casa_com_tudo()
    {
        var broken = new ClassifiableCategory(Guid.NewGuid(), "Quebrada", ["*", "--"]);

        Assert.Null(CategoryClassifier.Classify("Qualquer coisa", "Qualquer texto", [broken]));
    }

    [Fact]
    public void O_catalogo_inicial_nao_repete_palavra_chave_entre_categorias()
    {
        // Palavra repetida em duas categorias empata sempre, e a administração a recusa;
        // o seed precisa obedecer à mesma regra.
        var owners = DatabaseSeeder.Categories
            .SelectMany(c => c.Keywords.Select(k => (Key: CategoryClassifier.KeyOf(k), c.Name)))
            .GroupBy(x => x.Key)
            .Where(g => g.Select(x => x.Name).Distinct().Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.Empty(owners);
    }

    [Theory]
    [InlineData("Acesso remoto não conecta", "VPN")]
    [InlineData("Esqueci minha senha", "Acesso")]
    [InlineData("Impressora do 3º andar não imprime", "Impressora")]
    [InlineData("Outlook não sincroniza", "E-mail")]
    [InlineData("Notebook não liga", "Hardware")]
    [InlineData("Sem conexão com a internet", "Rede")]
    public void O_catalogo_inicial_classifica_os_casos_comuns(string title, string expected)
    {
        var catalog = DatabaseSeeder.Categories
            .Select(c => new ClassifiableCategory(Guid.NewGuid(), c.Name, c.Keywords))
            .ToList();

        Assert.Equal(expected, CategoryClassifier.Classify(title, null, catalog)?.CategoryName);
    }
}
