using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Sla;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Tests.Integration;

/// <summary>
/// Tabela de SLA editável pelo administrador (<c>/api/admin/settings/sla</c>): o prazo novo
/// vale para o chamado aberto dali em diante, e o que já estava aberto fica com o seu.
/// </summary>
[Collection(PostgresCollection.Name)]
public class SlaPolicyAdministrationTests(PostgresFixture fixture) : TicketTestBase(fixture)
{
    [Fact]
    public async Task Mostra_os_quatro_prazos_do_seed()
    {
        var world = await SetUpAsync();

        var policies = await GetAsync(world.Manager);

        Assert.Equal(
            [TicketPriority.Low, TicketPriority.Medium, TicketPriority.High, TicketPriority.Critical],
            policies.Select(p => p.Priority));
        Assert.Equal(new SlaPolicyView(TicketPriority.Medium, 8, 30), policies.Single(p => p.Priority == TicketPriority.Medium));
    }

    [Fact]
    public async Task Prazo_novo_vale_para_o_chamado_aberto_depois_e_nao_mexe_no_que_ja_estava_aberto()
    {
        var world = await SetUpAsync();
        var before = await GetAsync(world.Technician, await OpenTicketAsync(world, priority: TicketPriority.Medium));

        var saved = await UpdateAsync(world.Manager, new SlaPolicyInput(TicketPriority.Medium, 2, 80));
        Assert.Equal(new SlaPolicyView(TicketPriority.Medium, 2, 80), saved.Single(p => p.Priority == TicketPriority.Medium));

        var after = await GetAsync(world.Technician, await OpenTicketAsync(world, priority: TicketPriority.Medium));
        var unchanged = await GetAsync(world.Technician, before.Id);

        // Resolução de 80 horas úteis passa de uma semana de expediente; a de 30, não.
        Assert.True(after.SlaResolutionDueAt > before.SlaResolutionDueAt.AddDays(4));
        Assert.True(after.SlaResponseDueAt < before.SlaResponseDueAt);
        Assert.Equal(before.SlaResolutionDueAt, unchanged.SlaResolutionDueAt);
        Assert.Equal(before.SlaResponseDueAt, unchanged.SlaResponseDueAt);

        await using var db = Fixture.CreateContext();
        var audit = await db.SettingsAudit.SingleAsync(a => a.Area == SlaPolicyAdministrationService.AuditArea);
        Assert.Equal(world.ManagerId, audit.ChangedById);
        Assert.Equal("Medium.ResponseHours,Medium.ResolutionHours", audit.ChangedFields);
    }

    [Fact]
    public async Task Gravar_sem_mudanca_nao_audita()
    {
        var world = await SetUpAsync();

        await UpdateAsync(world.Manager, new SlaPolicyInput(TicketPriority.Medium, 8, 30));

        await using var db = Fixture.CreateContext();
        Assert.False(await db.SettingsAudit.AnyAsync(a => a.Area == SlaPolicyAdministrationService.AuditArea));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 4)]
    [InlineData(1, 99999)]
    public async Task Prazo_invalido_e_recusado(int response, int resolution)
    {
        var world = await SetUpAsync();

        var result = await world.Manager.PutAsJsonAsync("/api/admin/settings/sla",
            new UpdateSlaPoliciesRequest([new SlaPolicyInput(TicketPriority.High, response, resolution)]));

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(new SlaPolicyView(TicketPriority.High, 4, 10), (await GetAsync(world.Manager)).Single(p => p.Priority == TicketPriority.High));
    }

    [Fact]
    public async Task So_administrador_ve_e_altera()
    {
        var world = await SetUpAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await world.Technician.GetAsync("/api/admin/settings/sla")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.PutAsJsonAsync("/api/admin/settings/sla",
            new UpdateSlaPoliciesRequest([new SlaPolicyInput(TicketPriority.Low, 1, 1)]))).StatusCode);
    }

    private static async Task<IReadOnlyList<SlaPolicyView>> GetAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/admin/settings/sla");
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<List<SlaPolicyView>>())!;
    }

    private static async Task<IReadOnlyList<SlaPolicyView>> UpdateAsync(HttpClient client, params SlaPolicyInput[] policies)
    {
        var response = await client.PutAsJsonAsync("/api/admin/settings/sla", new UpdateSlaPoliciesRequest(policies));
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<List<SlaPolicyView>>())!;
    }
}
