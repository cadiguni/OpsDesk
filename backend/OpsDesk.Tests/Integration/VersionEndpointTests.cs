using System.Net;
using OpsDesk.Api.Endpoints;

namespace OpsDesk.Tests.Integration;

[Collection(PostgresCollection.Name)]
public class VersionEndpointTests(PostgresFixture fixture) : TicketTestBase(fixture)
{
    [Fact]
    public async Task Responde_sem_sessao_com_a_versao_em_execucao()
    {
        var response = await Fixture.Api.CreateBrowserClient().GetAsync("/api/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var body = await response.Content.ReadJsonAsync<VersionInfo>();
        Assert.Equal(VersionEndpoints.Current.Version, body!.Version);
    }
}
