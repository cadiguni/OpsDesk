using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Api.Endpoints;
using OpsDesk.Application.Auth;
using OpsDesk.Application.Categories;
using OpsDesk.Application.Settings;
using OpsDesk.Application.Staff;
using OpsDesk.Application.Tickets;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Tests.Integration;

/// <summary>
/// Atribuição automática e ausência da equipe (especificação, seção 10.1): os responsáveis da
/// categoria em rodízio, o rodízio entre técnicos como reserva, e quem está ausente fora
/// dos dois.
/// </summary>
[Collection(PostgresCollection.Name)]
public class AutoAssignmentTests(PostgresFixture fixture) : TicketTestBase(fixture)
{
    // ----- Atribuição -----

    [Fact]
    public async Task Desligada_por_padrao_o_chamado_nasce_sem_responsavel()
    {
        var world = await SetUpAsync();
        await SetAssigneesAsync(world, world.TechnicianId);

        var ticket = await GetAsync(world.Technician, await OpenTicketAsync(world));

        Assert.Null(ticket.AssignedTechnicianId);
    }

    [Fact]
    public async Task Responsaveis_da_categoria_recebem_em_rodizio()
    {
        var world = await SetUpAsync();
        await EnableAsync(world);
        await SetAssigneesAsync(world, world.TechnicianId, world.OtherTechnicianId);

        var first = await AssigneeOfAsync(world, await OpenTicketAsync(world, "Primeiro"));
        var second = await AssigneeOfAsync(world, await OpenTicketAsync(world, "Segundo"));
        var third = await AssigneeOfAsync(world, await OpenTicketAsync(world, "Terceiro"));

        Assert.Contains(first, new Guid?[] { world.TechnicianId, world.OtherTechnicianId });
        Assert.NotEqual(first, second);
        Assert.Contains(second, new Guid?[] { world.TechnicianId, world.OtherTechnicianId });
        Assert.Equal(first, third);
    }

    [Fact]
    public async Task Historico_registra_a_atribuicao_sem_autor_e_o_responsavel_e_avisado()
    {
        var world = await SetUpAsync();
        await EnableAsync(world);
        await SetAssigneesAsync(world, world.TechnicianId);

        var id = await OpenTicketAsync(world);

        var history = await HistoryAsync(world.Technician, id);
        Assert.Equal([TicketHistoryAction.Created, TicketHistoryAction.AutoAssignedByCategory],
            history.Select(h => h.Action));

        var assigned = history[1];
        Assert.Null(assigned.ChangedById);
        Assert.Equal(world.TechnicianId.ToString(), assigned.NewValue);

        await using var db = Fixture.CreateContext();
        var notice = await db.Notifications.SingleAsync(n => n.TicketId == id);
        Assert.Equal(world.TechnicianId, notice.UserId);
        Assert.Equal(NotificationKind.Assigned, notice.Kind);

        // Quem escolheu foi a regra: o aviso não diz que o solicitante passou o chamado.
        Assert.Null(notice.ActorId);

        // Abrir continua não sendo aviso para o solicitante, nem por e-mail.
        Assert.False(await db.OutboundEmails.AnyAsync());
    }

    [Fact]
    public async Task Quem_esta_ausente_sai_do_rodizio_da_categoria()
    {
        var world = await SetUpAsync();
        await EnableAsync(world);
        await SetAssigneesAsync(world, world.TechnicianId, world.OtherTechnicianId);
        await AbsentAsync(world.Technician, world.TechnicianId, days: 5);

        Assert.Equal(world.OtherTechnicianId, await AssigneeOfAsync(world, await OpenTicketAsync(world, "Um")));
        Assert.Equal(world.OtherTechnicianId, await AssigneeOfAsync(world, await OpenTicketAsync(world, "Dois")));
    }

    [Fact]
    public async Task Sem_responsavel_disponivel_na_categoria_vai_para_o_rodizio_dos_tecnicos()
    {
        var world = await SetUpAsync();
        await EnableAsync(world);
        await SetAssigneesAsync(world, world.ManagerId);
        await AbsentAsync(world.Manager, world.ManagerId, days: 3);

        var id = await OpenTicketAsync(world);

        Assert.Contains(await AssigneeOfAsync(world, id), new Guid?[] { world.TechnicianId, world.OtherTechnicianId });
        Assert.Contains(await HistoryAsync(world.Technician, id),
            h => h.Action == TicketHistoryAction.AutoAssignedByRotation);
    }

    [Fact]
    public async Task Administrador_nao_entra_no_rodizio_de_reserva()
    {
        var world = await SetUpAsync();
        await EnableAsync(world);
        await AbsentAsync(world.Technician, world.TechnicianId, days: 2);
        await AbsentAsync(world.OtherTechnician, world.OtherTechnicianId, days: 2);

        var id = await OpenTicketAsync(world);

        Assert.Null(await AssigneeOfAsync(world, id));
        Assert.DoesNotContain(await HistoryAsync(world.Technician, id),
            h => h.Action is TicketHistoryAction.AutoAssignedByCategory or TicketHistoryAction.AutoAssignedByRotation);
    }

    [Fact]
    public async Task Responsavel_da_categoria_precisa_ser_da_equipe()
    {
        var world = await SetUpAsync();

        var response = await world.Manager.PutAsJsonAsync($"/api/admin/categories/{world.CategoryId}",
            new SaveCategoryRequest("VPN", null, await KeywordsAsync(world.CategoryId), [world.RequesterId]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // ----- Ausência -----

    [Fact]
    public async Task Tecnico_marca_a_propria_ausencia_e_a_equipe_ve_na_lista_e_no_chamado()
    {
        var world = await SetUpAsync();
        var id = await OpenTicketAsync(world);
        (await world.Manager.PostAsJsonAsync($"/api/tickets/{id}/assignment",
            new { technicianId = world.TechnicianId })).EnsureSuccessStatusCode();

        // Com o deslocamento de São Paulo, como a interface manda: o serviço converte para UTC.
        var until = DateTimeOffset.UtcNow.AddDays(4).ToOffset(TimeSpan.FromHours(-3));
        var saved = await AbsentAsync(world.Technician, world.TechnicianId, until);
        Assert.Equal(until.ToUniversalTime(), saved.AbsentUntil!.Value.ToUniversalTime(), TimeSpan.FromMilliseconds(1));

        var staff = (await (await world.Technician.GetAsync("/api/staff")).Content.ReadJsonAsync<List<StaffOption>>())!;
        Assert.NotNull(staff.Single(s => s.Id == world.TechnicianId).AbsentUntil);
        Assert.Null(staff.Single(s => s.Id == world.OtherTechnicianId).AbsentUntil);

        Assert.NotNull((await GetAsync(world.Manager, id)).AssignedTechnicianAbsentUntil);

        var absentOnly = await ListAsync(world.Manager, "?absentAssignee=true");
        Assert.Equal(id, Assert.Single(absentOnly.Items).Id);
        Assert.NotNull(absentOnly.Items[0].AssignedTechnicianAbsentUntil);
    }

    [Fact]
    public async Task Solicitante_nao_ve_a_ausencia_do_responsavel_nem_filtra_por_ela()
    {
        var world = await SetUpAsync();
        var assigned = await OpenTicketAsync(world, "Com responsável");
        await OpenTicketAsync(world, "Sem responsável");
        (await world.Manager.PostAsJsonAsync($"/api/tickets/{assigned}/assignment",
            new { technicianId = world.TechnicianId })).EnsureSuccessStatusCode();
        await AbsentAsync(world.Technician, world.TechnicianId, days: 4);

        Assert.Null((await GetAsync(world.Requester, assigned)).AssignedTechnicianAbsentUntil);

        var list = await ListAsync(world.Requester, "?absentAssignee=true");
        Assert.Equal(2, list.TotalCount);
        Assert.All(list.Items, i => Assert.Null(i.AssignedTechnicianAbsentUntil));
    }

    [Fact]
    public async Task So_a_propria_pessoa_ou_o_administrador_marcam_a_ausencia()
    {
        var world = await SetUpAsync();
        var request = new SetAbsenceRequest(DateTimeOffset.UtcNow.AddDays(3));

        Assert.Equal(HttpStatusCode.Forbidden,
            (await world.Requester.PostAsJsonAsync($"/api/staff/{world.TechnicianId}/absence", request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await world.OtherTechnician.PostAsJsonAsync($"/api/staff/{world.TechnicianId}/absence", request)).StatusCode);

        Assert.Equal(HttpStatusCode.OK,
            (await world.Manager.PostAsJsonAsync($"/api/staff/{world.TechnicianId}/absence", request)).StatusCode);

        // Solicitante não tem ausência: não está em atribuição nenhuma.
        Assert.Equal(HttpStatusCode.NotFound,
            (await world.Manager.PostAsJsonAsync($"/api/staff/{world.RequesterId}/absence", request)).StatusCode);

        await using var db = Fixture.CreateContext();
        var audit = await db.UserAudit.SingleAsync(a => a.UserId == world.TechnicianId && a.Action == UserAuditAction.AbsenceChanged);
        Assert.Equal(world.ManagerId, audit.ChangedById);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(400)]
    public async Task Volta_no_passado_ou_longe_demais_e_recusada(int days)
    {
        var world = await SetUpAsync();

        var response = await world.Technician.PostAsJsonAsync($"/api/staff/{world.TechnicianId}/absence",
            new SetAbsenceRequest(DateTimeOffset.UtcNow.AddDays(days)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Tirar_a_ausencia_devolve_a_pessoa_ao_rodizio()
    {
        var world = await SetUpAsync();
        await EnableAsync(world);
        await SetAssigneesAsync(world, world.TechnicianId);
        await AbsentAsync(world.Technician, world.TechnicianId, days: 2);

        (await world.Technician.PostAsJsonAsync($"/api/staff/{world.TechnicianId}/absence", new SetAbsenceRequest(null)))
            .EnsureSuccessStatusCode();

        Assert.Equal(world.TechnicianId, await AssigneeOfAsync(world, await OpenTicketAsync(world)));
    }

    [Fact]
    public async Task Senha_provisoria_nao_marca_ausencia()
    {
        await SetUpAsync();
        var (client, userId) = await SignInTechnicianWithTemporaryPasswordAsync();

        var response = await client.PostAsJsonAsync($"/api/staff/{userId}/absence",
            new SetAbsenceRequest(DateTimeOffset.UtcNow.AddDays(2)));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        await using var db = Fixture.CreateContext();
        Assert.Null(await db.Users.Where(u => u.Id == userId).Select(u => u.AbsentUntil).SingleAsync());
    }

    // ----- Atalhos -----

    private static async Task EnableAsync(World world) =>
        (await world.Manager.PutAsJsonAsync("/api/admin/settings/general",
            new UpdateGeneralSettingsRequest(null, true, null, AutoAssignmentEnabled: true))).EnsureSuccessStatusCode();

    private async Task SetAssigneesAsync(World world, params Guid[] assignees) =>
        (await world.Manager.PutAsJsonAsync($"/api/admin/categories/{world.CategoryId}",
            new SaveCategoryRequest("VPN", null, await KeywordsAsync(world.CategoryId), assignees)))
        .EnsureSuccessStatusCode();

    private async Task<List<string>> KeywordsAsync(Guid categoryId)
    {
        await using var db = Fixture.CreateContext();

        return await db.Categories.Where(c => c.Id == categoryId).Select(c => c.Keywords).SingleAsync();
    }

    private static Task<StaffOption> AbsentAsync(HttpClient client, Guid userId, int days) =>
        AbsentAsync(client, userId, DateTimeOffset.UtcNow.AddDays(days));

    private static async Task<StaffOption> AbsentAsync(HttpClient client, Guid userId, DateTimeOffset until)
    {
        var response = await client.PostAsJsonAsync($"/api/staff/{userId}/absence", new SetAbsenceRequest(until));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<StaffOption>())!;
    }

    private async Task<Guid?> AssigneeOfAsync(World world, Guid ticketId) =>
        (await GetAsync(world.Manager, ticketId)).AssignedTechnicianId;

    private async Task<(HttpClient Client, Guid UserId)> SignInTechnicianWithTemporaryPasswordAsync()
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

        return (client, user.Id);
    }
}
