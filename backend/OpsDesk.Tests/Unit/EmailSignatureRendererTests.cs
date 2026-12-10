using OpsDesk.Application.Signatures;

namespace OpsDesk.Tests.Unit;

public class EmailSignatureRendererTests
{
    private static readonly EmailSignatureData Ana =
        new("Ana Souza", "ana.souza@empresa.com", "Analista de Suporte", "Empresa Exemplo");

    [Fact]
    public void Troca_cada_campo_pelo_dado_da_pessoa()
    {
        var html = EmailSignatureRenderer.Render(
            "<b>{nome}</b> {cargo} {email} <img src=\"https://empresa.com/fotos/{usuario}.png\"> {organizacao}", Ana);

        Assert.Equal(
            "<b>Ana Souza</b> Analista de Suporte ana.souza@empresa.com <img src=\"https://empresa.com/fotos/ana.souza.png\"> Empresa Exemplo",
            html);
    }

    [Fact]
    public void Ajuste_vertical_entra_como_numero_no_estilo()
    {
        var html = EmailSignatureRenderer.Render(
            "<td style=\"padding: {ajuste_vertical}px 0 0 0;\">{nome}</td>", Ana with { VerticalOffset = -6 });

        Assert.Equal("<td style=\"padding: -6px 0 0 0;\">Ana Souza</td>", html);
        Assert.True(EmailSignatureRenderer.UsesVerticalOffset("padding: {AJUSTE_VERTICAL}px"));
        Assert.False(EmailSignatureRenderer.UsesVerticalOffset("padding: 50px"));
    }

    [Fact]
    public void Campo_vale_em_maiusculas_tambem()
    {
        Assert.Equal("Ana Souza", EmailSignatureRenderer.Render("{NOME}", Ana));
    }

    [Fact]
    public void Dado_da_pessoa_nao_vira_html()
    {
        var html = EmailSignatureRenderer.Render(
            "<span title=\"{nome}\">{nome}</span>", Ana with { Name = "<img src=x onerror=alert(1)> \"Ana\" & 'Cia'" });

        Assert.Equal(
            "<span title=\"&lt;img src=x onerror=alert(1)&gt; &quot;Ana&quot; &amp; &#39;Cia&#39;\">" +
            "&lt;img src=x onerror=alert(1)&gt; &quot;Ana&quot; &amp; &#39;Cia&#39;</span>",
            html);
    }

    [Fact]
    public void Acento_sai_como_acento_e_nao_como_entidade()
    {
        Assert.Equal("João Gonçalves", EmailSignatureRenderer.Render("{nome}", Ana with { Name = "João Gonçalves" }));
    }

    [Fact]
    public void Sem_cargo_o_campo_fica_vazio()
    {
        Assert.Equal("Ana Souza · ", EmailSignatureRenderer.Render("{nome} · {cargo}", Ana with { JobTitle = null }));
    }

    [Fact]
    public void Regra_de_css_entre_chaves_nao_e_campo()
    {
        const string template = "<style>td {color: red} .a{x:y}</style>{nome}";

        Assert.Empty(EmailSignatureRenderer.UnknownFields(template));
        Assert.Equal("<style>td {color: red} .a{x:y}</style>Ana Souza", EmailSignatureRenderer.Render(template, Ana));
    }

    [Fact]
    public void Aponta_campo_desconhecido_uma_vez_so()
    {
        Assert.Equal(["{FUNCAO}"], EmailSignatureRenderer.UnknownFields("{nome} {FUNCAO} {funcao}"));
    }

    [Fact]
    public void O_modelo_padrao_so_usa_campos_conhecidos()
    {
        Assert.Empty(EmailSignatureRenderer.UnknownFields(EmailSignatureService.DefaultTemplate));
    }

    [Fact]
    public void Foto_vira_imagem_com_o_login_da_pessoa_no_endereco()
    {
        var html = EmailSignatureRenderer.Render(
            "{foto}", Ana with { PhotoUrl = "https://empresa.com/fotos/{usuario}.gif" });

        Assert.Equal(
            "<img src=\"https://empresa.com/fotos/ana.souza.gif\" width=\"100\" alt=\"Ana Souza\" " +
            "style=\"display: block; width: 100px; height: auto; border: 0;\">",
            html);
    }

    [Fact]
    public void Endereco_da_foto_sai_sozinho_para_quem_monta_a_propria_imagem()
    {
        var html = EmailSignatureRenderer.Render(
            "<img src=\"{endereco_foto}\" width=\"125\">", Ana with { PhotoUrl = "https://empresa.com/{USUARIO}.png?v=1&t=2" });

        Assert.Equal("<img src=\"https://empresa.com/ana.souza.png?v=1&amp;t=2\" width=\"125\">", html);
    }

    [Fact]
    public void Login_entra_no_endereco_da_foto_com_escape_de_url()
    {
        var html = EmailSignatureRenderer.Render(
            "{endereco_foto}", Ana with { Email = "ana+suporte@empresa.com", PhotoUrl = "https://empresa.com/{usuario}.png" });

        Assert.Equal("https://empresa.com/ana%2Bsuporte.png", html);
    }

    [Fact]
    public void Sem_endereco_configurado_nao_ha_foto()
    {
        Assert.Equal("[][]", EmailSignatureRenderer.Render("[{foto}][{endereco_foto}]", Ana));
        Assert.DoesNotContain("<img", EmailSignatureRenderer.Render(EmailSignatureService.DefaultTemplate, Ana));
    }

    [Fact]
    public void O_modelo_padrao_mostra_a_foto_quando_ha_endereco()
    {
        var html = EmailSignatureRenderer.Render(
            EmailSignatureService.DefaultTemplate, Ana with { PhotoUrl = "https://empresa.com/{usuario}.png" });

        Assert.Contains("<img src=\"https://empresa.com/ana.souza.png\"", html);
    }

    [Theory]
    [InlineData("https://empresa.com/fotos/{usuario}.gif", true)]
    [InlineData("https://cdn.empresa.com/{usuario}", true)]
    [InlineData("http://empresa.com/{usuario}.gif", false)]
    [InlineData("/fotos/{usuario}.gif", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("empresa.com/{usuario}.gif", false)]
    public void Endereco_da_foto_precisa_ser_https_completo(string url, bool valid)
    {
        Assert.Equal(valid, EmailSignatureRenderer.IsPhotoUrl(url));
    }
}
