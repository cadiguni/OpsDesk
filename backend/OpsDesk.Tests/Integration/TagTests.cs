using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Api.Endpoints;
using OpsDesk.Application.Auth;
using OpsDesk.Application.Tags;
using OpsDesk.Application.Tickets;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Tests.Integration;

/// <summary>
/// Tags livres (especificação, seções 7.2 e 13.17).
///
/// O que mais importa é o caso negativo: tag é da equipe, e nada dela — nem o nome, nem o
/// evento no histórico, nem o filtro — chega ao solicitante.
/// </summary>
[Collection(PostgresCollection.Name)]
public class TagTests(PostgresFixture fixture) : TicketTestBase(fixture)
{
    // ----- Pôr e tirar -----

    [Fact]
    public async Task Tecnico_poe_tag_nova_e_a_mesma_tag_em_outra_grafia_e_reaproveitada()
    {
        var world = await SetUpAsync();
        var first = await OpenTicketAsync(world);
        var second = await OpenTicketAsync(world, "Outro chamado");

        Assert.Equal(["Usuário recorrente"], (await AddAsync(world.Technician, first, "  Usuário   recorrente ")).Select(t => t.Name));
        var tags = await AddAsync(world.Technician, second, "usuario RECORRENTE");

        Assert.Equal("Usuário recorrente", Assert.Single(tags).Name);

        await using var db = Fixture.CreateContext();
        Assert.Equal(1, await db.Tags.CountAsync());
    }

    [Fact]
    public async Task Por_de_novo_a_mesma_tag_nao_duplica_nem_gera_historico()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);

        await AddAsync(world.Technician, ticket, "vpn");
        await AddAsync(world.Technician, ticket, "VPN");

        await using var db = Fixture.CreateContext();
        Assert.Equal(1, await db.TicketTags.CountAsync());
        Assert.Equal(1, await db.TicketHistory.CountAsync(h => h.Action == TicketHistoryAction.TagAdded));
    }

    [Fact]
    public async Task Por_e_tirar_ficam_no_historico_com_autor_e_nome()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);

        var tag = Assert.Single(await AddAsync(world.Technician, ticket, "Impressora 3º andar"));

        var removed = await world.Technician.DeleteAsync($"/api/tickets/{ticket}/tags/{tag.Id}");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);

        var history = await HistoryAsync(world.Technician, ticket);

        var added = Assert.Single(history, h => h.Action == TicketHistoryAction.TagAdded);
        Assert.Equal(world.TechnicianId, added.ChangedById);
        Assert.Equal("Impressora 3º andar", added.NewValue);

        var taken = Assert.Single(history, h => h.Action == TicketHistoryAction.TagRemoved);
        Assert.Equal("Impressora 3º andar", taken.PreviousValue);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("---")]
    public async Task Nome_sem_letra_nem_numero_e_recusado(string name)
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);

        var response = await world.Technician.PostAsJsonAsync($"/api/tickets/{ticket}/tags", new AddTagRequest(name));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Tag_em_chamado_inexistente_responde_404()
    {
        var world = await SetUpAsync();

        var response = await world.Technician.PostAsJsonAsync($"/api/tickets/{Guid.NewGuid()}/tags", new AddTagRequest("vpn"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.Tags.AnyAsync());
    }

    // ----- O solicitante não vê nada -----

    [Fact]
    public async Task Solicitante_nao_le_nem_poe_tag_nem_no_proprio_chamado()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);
        await AddAsync(world.Technician, ticket, "usuário difícil");

        Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.GetAsync($"/api/tickets/{ticket}/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.GetAsync("/api/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await world.Requester.PostAsJsonAsync($"/api/tickets/{ticket}/tags", new AddTagRequest("vip"))).StatusCode);
    }

    [Fact]
    public async Task Nome_da_tag_nao_chega_ao_solicitante_pela_lista_nem_pelo_historico()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);
        await AddAsync(world.Technician, ticket, "usuário difícil");

        var list = await world.Requester.GetStringAsync("/api/tickets");
        Assert.DoesNotContain("difícil", list);
        Assert.DoesNotContain("dif\\u00EDcil", list, StringComparison.OrdinalIgnoreCase);

        var history = await HistoryAsync(world.Requester, ticket);
        Assert.DoesNotContain(history, h => h.Action is TicketHistoryAction.TagAdded or TicketHistoryAction.TagRemoved);
        Assert.Contains(history, h => h.Action == TicketHistoryAction.Created);
    }

    [Fact]
    public async Task Filtro_por_tag_e_da_equipe_e_o_solicitante_e_ignorado()
    {
        var world = await SetUpAsync();
        var tagged = await OpenTicketAsync(world, "Com tag");
        await OpenTicketAsync(world, "Sem tag");
        await AddAsync(world.Technician, tagged, "Usuário difícil");

        var forStaff = await ListAsync(world.Technician, "?tag=usuario%20dificil");
        var item = Assert.Single(forStaff.Items);
        Assert.Equal(tagged, item.Id);
        Assert.Equal("Usuário difícil", Assert.Single(item.Tags).Name);

        // Se o filtro valesse para o solicitante, a lista dele diria quais chamados têm a tag.
        var forRequester = await ListAsync(world.Requester, "?tag=usuario%20dificil");
        Assert.Equal(2, forRequester.TotalCount);
        Assert.All(forRequester.Items, i => Assert.Empty(i.Tags));
    }

    [Fact]
    public async Task Tecnico_com_senha_provisoria_nao_poe_tag()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);
        var client = await SignInTechnicianWithTemporaryPasswordAsync();

        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/tickets/{ticket}/tags", new AddTagRequest("vpn"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/tags")).StatusCode);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.Tags.AnyAsync());
    }

    // ----- Autocompletar -----

    [Fact]
    public async Task Autocompletar_traz_as_mais_usadas_primeiro()
    {
        var world = await SetUpAsync();
        var a = await OpenTicketAsync(world, "A");
        var b = await OpenTicketAsync(world, "B");

        await AddAsync(world.Technician, a, "impressora térmica");
        await AddAsync(world.Technician, a, "impressora laser");
        await AddAsync(world.Technician, b, "impressora laser");
        await AddAsync(world.Technician, b, "vpn");

        var options = await (await world.Technician.GetAsync("/api/tags?search=IMPRESSORA")).Content.ReadJsonAsync<List<TagOption>>();

        Assert.Equal(["impressora laser", "impressora térmica"], options!.Select(o => o.Name));
        Assert.Equal(2, options![0].TicketCount);
    }

    // ----- Administração -----

    [Fact]
    public async Task So_administrador_administra_tags()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);
        var tag = Assert.Single(await AddAsync(world.Technician, ticket, "vpn"));

        Assert.Equal(HttpStatusCode.Forbidden, (await world.Technician.GetAsync("/api/admin/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await world.Technician.DeleteAsync($"/api/admin/tags/{tag.Id}")).StatusCode);
    }

    [Fact]
    public async Task Mesclar_junta_os_chamados_sem_repetir_e_apaga_a_de_origem()
    {
        var world = await SetUpAsync();
        var both = await OpenTicketAsync(world, "Com as duas");
        var onlySource = await OpenTicketAsync(world, "Só com a de origem");

        await AddAsync(world.Technician, both, "impressora");
        var target = (await AddAsync(world.Technician, both, "impressoras")).Single(t => t.Name == "impressoras");
        var source = Assert.Single(await AddAsync(world.Technician, onlySource, "impressora"));

        var historyBefore = await CountHistoryAsync();

        var response = await world.Manager.PostAsJsonAsync($"/api/admin/tags/{source.Id}/merge", new MergeTagRequest(target.Id));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var merged = (await response.Content.ReadJsonAsync<ManagedTag>())!;
        Assert.Equal(2, merged.TotalTickets);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.Tags.AnyAsync(t => t.Id == source.Id));
        Assert.Equal(2, await db.TicketTags.CountAsync(tt => tt.TagId == target.Id));
        Assert.Equal(2, await db.TicketTags.CountAsync());

        // Operação de catálogo: nenhum evento novo nos chamados.
        Assert.Equal(historyBefore, await CountHistoryAsync());
    }

    [Fact]
    public async Task Renomear_para_o_nome_de_outra_tag_e_recusado()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);

        await AddAsync(world.Technician, ticket, "VPN");
        var other = (await AddAsync(world.Technician, ticket, "acesso remoto")).Single(t => t.Name == "acesso remoto");

        var response = await world.Manager.PutAsJsonAsync($"/api/admin/tags/{other.Id}", new RenameTagRequest("vpn"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        // Mudar só a grafia da própria tag é permitido.
        var respelled = await world.Manager.PutAsJsonAsync($"/api/admin/tags/{other.Id}", new RenameTagRequest("Acesso Remoto"));
        Assert.Equal("Acesso Remoto", (await respelled.Content.ReadJsonAsync<ManagedTag>())!.Name);
    }

    [Fact]
    public async Task Excluir_tira_a_tag_dos_chamados_e_o_historico_continua()
    {
        var world = await SetUpAsync();
        var ticket = await OpenTicketAsync(world);
        var tag = Assert.Single(await AddAsync(world.Technician, ticket, "temporária"));

        Assert.Equal(HttpStatusCode.NoContent, (await world.Manager.DeleteAsync($"/api/admin/tags/{tag.Id}")).StatusCode);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.TicketTags.AnyAsync());
        Assert.True(await db.TicketHistory.AnyAsync(h => h.Action == TicketHistoryAction.TagAdded && h.NewValue == "temporária"));
    }

    // ----- Atalhos -----

    private static async Task<List<TagItem>> AddAsync(HttpClient client, Guid ticketId, string name)
    {
        var response = await client.PostAsJsonAsync($"/api/tickets/{ticketId}/tags", new AddTagRequest(name));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<List<TagItem>>())!;
    }

    private async Task<HttpClient> SignInTechnicianWithTemporaryPasswordAsync()
    {
        const string password = "Provisoria@123";
        var email = $"provisorio.{Guid.NewGuid():N}@empresa.com";

        await using var db = Fixture.CreateContext();

        var user = new User { Name = "Provisório", Email = email, Role = UserRole.Technician, MustChangePassword = true };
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

    private async Task<int> CountHistoryAsync()
    {
        await using var db = Fixture.CreateContext();

        return await db.TicketHistory.CountAsync();
    }
}
