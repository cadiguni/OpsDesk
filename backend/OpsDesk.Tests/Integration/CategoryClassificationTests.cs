using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpsDesk.Api.Endpoints;
using OpsDesk.Application.Auth;
using OpsDesk.Application.Categories;
using OpsDesk.Application.Common;
using OpsDesk.Application.Inbound;
using OpsDesk.Application.Notifications;
using OpsDesk.Application.Tickets;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Tests.Integration;

/// <summary>
/// Classificação automática da categoria (especificação, seção 7.1): aplicada ao chamado aberto por
/// e-mail, sugerida na abertura pelo portal, e medida pela reclassificação da equipe.
///
/// O seed traz palavras-chave de partida, e os testes usam as dele: "impressora*" em
/// Impressora, "outlook" em E-mail.
/// </summary>
[Collection(PostgresCollection.Name)]
public class CategoryClassificationTests(PostgresFixture fixture) : TicketTestBase(fixture)
{
    private const string Mailbox = "suporte@empresa.com";

    // ----- E-mail -----

    [Fact]
    public async Task Email_com_palavra_chave_cai_na_categoria_dela_e_o_historico_diz_por_que()
    {
        var world = await SetUpWithMailboxAsync();

        Fixture.Api.Mailbox.Deliver(Mailbox, await EmailOfAsync(world.RequesterId),
            "Impressoras do 2º andar paradas", "Ninguém consegue imprimir. É urgente!");
        await SyncAsync();

        await using var db = Fixture.CreateContext();
        var ticket = await db.Tickets.Include(t => t.Category).SingleAsync(t => t.Source == TicketSource.Email);

        Assert.Equal("Impressora", ticket.Category.Name);
        Assert.Equal(ticket.CategoryId, ticket.AutoCategoryId);
        Assert.Equal("impressora*", ticket.AutoCategoryKeyword);

        // Só a categoria: "urgente" no texto não mexe na prioridade, que é a padrão da caixa.
        Assert.Equal(TicketPriority.Medium, ticket.Priority);

        var history = await world.Technician.GetFromJsonAsync<List<TicketHistoryItem>>(
            $"/api/tickets/{ticket.Id}/history", TestJson.Options);

        Assert.Equal([TicketHistoryAction.Created, TicketHistoryAction.CategoryClassified], history!.Select(h => h.Action));

        var classified = history![1];
        Assert.Null(classified.ChangedById);
        Assert.Equal("impressora*", classified.NewValue);
    }

    [Fact]
    public async Task Email_sem_palavra_chave_fica_na_categoria_padrao_da_caixa()
    {
        var world = await SetUpWithMailboxAsync(defaultCategory: "VPN");

        Fixture.Api.Mailbox.Deliver(Mailbox, await EmailOfAsync(world.RequesterId),
            "Cadeira quebrada", "A rodinha soltou.");
        await SyncAsync();

        await using var db = Fixture.CreateContext();
        var ticket = await db.Tickets.SingleAsync(t => t.Source == TicketSource.Email);

        Assert.Equal(world.CategoryId, ticket.CategoryId);
        Assert.Null(ticket.AutoCategoryId);
        Assert.False(await db.TicketHistory.AnyAsync(h => h.Action == TicketHistoryAction.CategoryClassified));
    }

    [Fact]
    public async Task Palavra_chave_de_categoria_desativada_nao_classifica()
    {
        var world = await SetUpWithMailboxAsync(defaultCategory: "VPN");

        await using (var db = Fixture.CreateContext())
        {
            await db.Categories.Where(c => c.Name == "Impressora")
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.IsActive, false));
        }

        Fixture.Api.Mailbox.Deliver(Mailbox, await EmailOfAsync(world.RequesterId), "Impressora travada", "Não imprime.");
        await SyncAsync();

        await using var check = Fixture.CreateContext();
        var ticket = await check.Tickets.SingleAsync(t => t.Source == TicketSource.Email);

        Assert.Equal(world.CategoryId, ticket.CategoryId);
        Assert.Null(ticket.AutoCategoryId);
    }

    [Fact]
    public async Task Abertura_pelo_portal_nao_e_classificacao_automatica()
    {
        // No portal quem escolhe é quem abre, mesmo com palavra-chave de outra categoria no título.
        var world = await SetUpAsync();

        var ticketId = await OpenTicketAsync(world, "Impressora não imprime");

        await using var db = Fixture.CreateContext();
        var ticket = await db.Tickets.SingleAsync(t => t.Id == ticketId);

        Assert.Equal(world.CategoryId, ticket.CategoryId);
        Assert.Null(ticket.AutoCategoryId);
        Assert.False(await db.TicketHistory.AnyAsync(h => h.Action == TicketHistoryAction.CategoryClassified));
    }

    // ----- Indicador de acerto -----

    [Fact]
    public async Task Reclassificar_chamado_classificado_conta_no_indicador_da_categoria()
    {
        var world = await SetUpWithMailboxAsync();
        var from = await EmailOfAsync(world.RequesterId);

        Fixture.Api.Mailbox.Deliver(Mailbox, from, "Impressora travada", "Não imprime.");
        Fixture.Api.Mailbox.Deliver(Mailbox, from, "Toner acabou", "Preciso de toner novo.");
        await SyncAsync();

        Guid printer, reclassified;

        await using (var db = Fixture.CreateContext())
        {
            printer = await db.Categories.Where(c => c.Name == "Impressora").Select(c => c.Id).SingleAsync();
            reclassified = await db.Tickets.Where(t => t.Title == "Toner acabou").Select(t => t.Id).SingleAsync();
        }

        (await world.Technician.PostAsJsonAsync($"/api/tickets/{reclassified}/classification",
            new ChangeClassificationRequest(null, world.CategoryId))).EnsureSuccessStatusCode();

        var page = await world.Manager.GetFromJsonAsync<PagedResult<ManagedCategory>>(
            "/api/admin/categories?search=impressora", TestJson.Options);
        var stats = Assert.Single(page!.Items, c => c.Id == printer).Classification;

        Assert.Equal(2, stats.Classified);
        Assert.Equal(1, stats.Reclassified);
    }

    // ----- Sugestão na abertura -----

    [Fact]
    public async Task Solicitante_recebe_a_sugestao_e_nada_e_gravado()
    {
        var world = await SetUpAsync();

        var response = await SuggestAsync(world.Requester, "Outlook não sincroniza", "Desde ontem.");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var suggestion = (await response.Content.ReadJsonAsync<CategorySuggestion>())!;
        Assert.Equal("E-mail", suggestion.CategoryName);
        Assert.Equal("outlook", suggestion.Keyword);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.Tickets.AnyAsync(t => t.Title == "Outlook não sincroniza"));
    }

    [Fact]
    public async Task Sem_palavra_chave_a_sugestao_responde_204()
    {
        var world = await SetUpAsync();

        Assert.Equal(HttpStatusCode.NoContent,
            (await SuggestAsync(world.Requester, "Cadeira quebrada", "A rodinha soltou.")).StatusCode);
    }

    [Fact]
    public async Task Sugestao_exige_sessao_e_senha_definitiva()
    {
        await SetUpAsync();

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SuggestAsync(Fixture.Api.CreateBrowserClient(), "Outlook", null)).StatusCode);

        // Invariante 10: com senha provisória, nada fora de /api/auth responde.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SuggestAsync(await SignInWithTemporaryPasswordAsync(), "Outlook", null)).StatusCode);
    }

    // ----- Administração -----

    [Fact]
    public async Task Palavras_chave_sao_gravadas_limpas_e_sem_repeticao()
    {
        var world = await SetUpAsync();

        var response = await world.Manager.PostAsJsonAsync("/api/admin/categories",
            new SaveCategoryRequest("Telefonia", null, ["  ramal ", "Ramal", "", "celular*", "CELULAR*"]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(["ramal", "celular*"], (await response.Content.ReadJsonAsync<ManagedCategory>())!.Keywords);
    }

    [Theory]
    [InlineData("Outlook")]
    [InlineData("outlook")]
    public async Task Palavra_chave_de_outra_categoria_e_recusada(string keyword)
    {
        var world = await SetUpAsync();

        var response = await world.Manager.PostAsJsonAsync("/api/admin/categories",
            new SaveCategoryRequest("Telefonia", null, ["ramal", keyword]));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.Categories.AnyAsync(c => c.Name == "Telefonia"));
    }

    [Fact]
    public async Task A_propria_categoria_pode_manter_as_suas_palavras_ao_editar()
    {
        var world = await SetUpAsync();

        Guid email;
        List<string> keywords;

        await using (var db = Fixture.CreateContext())
        {
            var category = await db.Categories.SingleAsync(c => c.Name == "E-mail");
            email = category.Id;
            keywords = category.Keywords;
        }

        var response = await world.Manager.PutAsJsonAsync($"/api/admin/categories/{email}",
            new SaveCategoryRequest("Correio eletrônico", null, [.. keywords, "webmail"]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("webmail", (await response.Content.ReadJsonAsync<ManagedCategory>())!.Keywords);
    }

    // ----- Chamados parecidos (seção 7.3) -----

    private const string Internal = "Sistemas internos";

    [Fact]
    public async Task Email_sem_palavra_chave_cai_na_categoria_dos_parecidos_encerrados()
    {
        var world = await SetUpWithMailboxAsync(defaultCategory: "Outros");
        var codes = await PastTicketsAsync(world, Internal, TicketStatus.Closed,
            "Ponto eletrônico travando no fechamento", "Ponto eletronico travando no fechamento do mês",
            "Ponto eletrônico travando no fechamento mensal");

        Fixture.Api.Mailbox.Deliver(Mailbox, await EmailOfAsync(world.RequesterId),
            "Ponto eletrônico travando no fechamento de março", "Não consigo fechar a folha.");
        await SyncAsync();

        await using var db = Fixture.CreateContext();
        var ticket = await db.Tickets.Include(t => t.Category).SingleAsync(t => t.Source == TicketSource.Email);

        Assert.Equal(Internal, ticket.Category.Name);
        Assert.Equal(ticket.CategoryId, ticket.AutoCategoryId);
        Assert.Null(ticket.AutoCategoryKeyword);
        Assert.Contains(ticket.AutoCategorySimilarTicketCode, codes);

        var forStaff = await HistoryAsync(world.Technician, ticket.Id);
        var classified = Assert.Single(forStaff, h => h.Action == TicketHistoryAction.CategoryClassifiedBySimilarTickets);
        Assert.Null(classified.ChangedById);
        Assert.Equal(ticket.AutoCategorySimilarTicketCode, classified.NewValue);

        // O código é de chamado de outra pessoa: o solicitante não recebe o evento.
        var forRequester = await HistoryAsync(world.Requester, ticket.Id);
        Assert.Equal([TicketHistoryAction.Created], forRequester.Select(h => h.Action));
    }

    [Theory]
    [InlineData(TicketStatus.Open)]
    [InlineData(TicketStatus.InProgress)]
    [InlineData(TicketStatus.Cancelled)]
    public async Task So_chamado_resolvido_ou_fechado_vota(TicketStatus status)
    {
        var world = await SetUpWithMailboxAsync(defaultCategory: "Outros");
        await PastTicketsAsync(world, Internal, status,
            "Ponto eletrônico travando no fechamento", "Ponto eletronico travando no fechamento do mês",
            "Ponto eletrônico travando no fechamento mensal");

        Fixture.Api.Mailbox.Deliver(Mailbox, await EmailOfAsync(world.RequesterId),
            "Ponto eletrônico travando no fechamento de março", "Não consigo fechar a folha.");
        await SyncAsync();

        await using var db = Fixture.CreateContext();
        var ticket = await db.Tickets.Include(t => t.Category).SingleAsync(t => t.Source == TicketSource.Email);

        Assert.Equal("Outros", ticket.Category.Name);
        Assert.Null(ticket.AutoCategoryId);
    }

    [Fact]
    public async Task Dois_parecidos_nao_decidem()
    {
        var world = await SetUpAsync();
        await PastTicketsAsync(world, Internal, TicketStatus.Resolved,
            "Ponto eletrônico travando no fechamento", "Ponto eletrônico travando no fechamento mensal");

        Assert.Equal(HttpStatusCode.NoContent,
            (await SuggestAsync(world.Requester, "Ponto eletrônico travando no fechamento de março", null)).StatusCode);
    }

    [Fact]
    public async Task Sugestao_pelos_parecidos_nao_mostra_ao_solicitante_o_codigo_de_ninguem()
    {
        var world = await SetUpAsync();
        await PastTicketsAsync(world, Internal, TicketStatus.Resolved,
            "Ponto eletrônico travando no fechamento", "Ponto eletronico travando no fechamento do mês",
            "Ponto eletrônico travando no fechamento mensal");

        var response = await SuggestAsync(world.Requester, "Ponto eletrônico travando no fechamento de março", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("OPS-", body);

        var suggestion = (await response.Content.ReadJsonAsync<CategorySuggestion>())!;
        Assert.Equal(Internal, suggestion.CategoryName);
        Assert.Equal(CategoryClassificationBasis.SimilarTickets, suggestion.Basis);
        Assert.Null(suggestion.Keyword);
    }

    [Fact]
    public async Task Palavra_chave_decide_antes_dos_parecidos()
    {
        var world = await SetUpAsync();
        await PastTicketsAsync(world, Internal, TicketStatus.Closed,
            "Outlook do ponto eletrônico travando", "Outlook do ponto eletrônico travando de novo",
            "Outlook do ponto eletrônico travando hoje");

        var suggestion = (await (await SuggestAsync(world.Requester, "Outlook do ponto eletrônico travando", null))
            .Content.ReadJsonAsync<CategorySuggestion>())!;

        Assert.Equal("E-mail", suggestion.CategoryName);
        Assert.Equal(CategoryClassificationBasis.Keyword, suggestion.Basis);
    }

    // ----- Atalhos -----

    /// <summary>
    /// Chamados de outra pessoa, já no status pedido. O status vai direto no banco: o que
    /// interessa aqui é o estado, e não as transições até ele.
    /// </summary>
    private async Task<List<string>> PastTicketsAsync(World world, string category, TicketStatus status, params string[] titles)
    {
        await using var db = Fixture.CreateContext();
        var categoryId = await db.Categories.Where(c => c.Name == category).Select(c => c.Id).SingleAsync();

        var ids = new List<Guid>();

        foreach (var title in titles)
        {
            ids.Add(await OpenTicketAsync(world, title, client: world.OtherRequester));
        }

        await db.Tickets.Where(t => ids.Contains(t.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.CategoryId, categoryId).SetProperty(t => t.Status, status));

        return await db.Tickets.Where(t => ids.Contains(t.Id)).Select(t => t.Code).ToListAsync();
    }

    private static Task<HttpResponseMessage> SuggestAsync(HttpClient client, string title, string? description) =>
        client.PostAsJsonAsync("/api/categories/suggestion", new CategorySuggestionRequest(title, description));

    private async Task<World> SetUpWithMailboxAsync(string? defaultCategory = null)
    {
        Fixture.Api.Email.Reset();
        Fixture.Api.Mailbox.Reset();

        var world = await SetUpAsync();

        Guid? categoryId = null;

        if (defaultCategory is not null)
        {
            await using var db = Fixture.CreateContext();
            categoryId = await db.Categories.Where(c => c.Name == defaultCategory).Select(c => c.Id).SingleAsync();
        }

        (await world.Manager.PutAsJsonAsync("/api/admin/settings/email", new UpdateEmailSettingsRequest(
            true, Mailbox, "Suporte TI", "empresa.onmicrosoft.com",
            "11111111-2222-3333-4444-555555555555", "segredo", null, "https://opsdesk.empresa.com"))).EnsureSuccessStatusCode();

        (await world.Manager.PostAsJsonAsync("/api/admin/settings/email/accounts",
            new SaveEmailAccountRequest("Suporte TI", Mailbox, categoryId, TicketPriority.Medium, false, true), TestJson.Options))
            .EnsureSuccessStatusCode();

        return world;
    }

    private async Task SyncAsync()
    {
        using var scope = Fixture.Api.Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<MailboxSyncService>().SyncAsync();
    }

    private async Task<string> EmailOfAsync(Guid userId)
    {
        await using var db = Fixture.CreateContext();

        return await db.Users.Where(u => u.Id == userId).Select(u => u.Email).SingleAsync();
    }

    private async Task<HttpClient> SignInWithTemporaryPasswordAsync()
    {
        const string password = "Provisoria@123";
        var email = $"provisorio.{Guid.NewGuid():N}@empresa.com";

        await using var db = Fixture.CreateContext();

        var user = new User { Name = "Provisório", Email = email, Role = UserRole.Requester, MustChangePassword = true };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var client = Fixture.Api.CreateBrowserClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        login.EnsureSuccessStatusCode();

        var session = await login.Content.ReadJsonAsync<AuthEndpoints.AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", session!.AccessToken);

        return client;
    }
}
