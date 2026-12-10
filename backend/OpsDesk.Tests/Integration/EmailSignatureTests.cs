using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Api.Endpoints;
using OpsDesk.Application.Auth;
using OpsDesk.Application.Signatures;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Tests.Integration;

/// <summary>
/// Gerador de assinatura de e-mail (<c>/api/signature</c> e
/// <c>/api/admin/settings/signature</c>): cada um vê a própria, o modelo é do administrador, e
/// nada sai do ar enquanto ele não ligar.
/// </summary>
[Collection(PostgresCollection.Name)]
public class EmailSignatureTests(PostgresFixture fixture) : TicketTestBase(fixture)
{
    [Fact]
    public async Task Nasce_desligado_com_o_modelo_padrao()
    {
        var world = await SetUpAsync();

        var settings = await GetSettingsAsync(world.Manager);

        Assert.False(settings.Enabled);
        Assert.True(settings.IsDefaultTemplate);
        Assert.Equal(EmailSignatureService.DefaultTemplate, settings.Template);

        var mine = await GetMineAsync(world.Requester);
        Assert.False(mine.Enabled);
        Assert.Null(mine.Html);
    }

    [Fact]
    public async Task Cada_um_recebe_a_propria_assinatura_com_nome_cargo_e_organizacao()
    {
        var world = await SetUpAsync();
        await GiveJobTitleAsync(world.RequesterId, "Analista Financeiro");
        await SetOrganizationAsync("Empresa Exemplo");

        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "{nome}|{cargo}|{organizacao}|{email}"));

        var mine = await GetMineAsync(world.Requester);
        var requester = await UserAsync(world.RequesterId);

        Assert.True(mine.Enabled);
        Assert.False(mine.MissingJobTitle);
        Assert.Equal($"{requester.Name}|Analista Financeiro|Empresa Exemplo|{requester.Email}", mine.Html);

        // O técnico, sem cargo, recebe a dele, e não a do solicitante.
        var technician = await GetMineAsync(world.Technician);
        var technicianUser = await UserAsync(world.TechnicianId);

        Assert.True(technician.MissingJobTitle);
        Assert.Equal($"{technicianUser.Name}||Empresa Exemplo|{technicianUser.Email}", technician.Html);
    }

    [Fact]
    public async Task Desligar_tira_a_assinatura_de_todos_e_guarda_o_modelo()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "<p>{nome}</p>"));

        var saved = await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(false, "<p>{nome}</p>"));

        Assert.False(saved.Enabled);
        Assert.Equal("<p>{nome}</p>", saved.Template);
        Assert.False((await GetMineAsync(world.Requester)).Enabled);
    }

    [Fact]
    public async Task Modelo_vazio_ou_igual_ao_padrao_volta_ao_padrao()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "<p>{nome}</p>"));

        var blank = await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "   "));
        Assert.True(blank.IsDefaultTemplate);

        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "<p>{nome}</p>"));
        var same = await UpdateAsync(world.Manager,
            new UpdateEmailSignatureSettingsRequest(true, $"\n{EmailSignatureService.DefaultTemplate}\n"));
        Assert.True(same.IsDefaultTemplate);

        await using var db = Fixture.CreateContext();
        Assert.Null(await db.SystemSettings.Select(s => s.EmailSignatureTemplate).SingleAsync());
    }

    [Fact]
    public async Task Gravar_audita_o_que_mudou_e_gravar_igual_nao_audita()
    {
        var world = await SetUpAsync();

        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "<p>{nome}</p>"));
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "<p>{nome}</p>"));

        await using var db = Fixture.CreateContext();
        var audit = await db.SettingsAudit.SingleAsync(a => a.Area == EmailSignatureService.AuditArea);

        Assert.Equal(world.ManagerId, audit.ChangedById);
        Assert.Equal("EmailSignatureEnabled,EmailSignatureTemplate", audit.ChangedFields);
    }

    [Theory]
    [InlineData("{nome} {FUNCAO}", "{FUNCAO}")]
    [InlineData("<p>{nome}</p><script>alert(1)</script>", "<script>")]
    public async Task Modelo_invalido_e_recusado_e_nao_grava(string template, string inMessage)
    {
        var world = await SetUpAsync();

        var result = await world.Manager.PutAsJsonAsync("/api/admin/settings/signature",
            new UpdateEmailSignatureSettingsRequest(true, template));

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains(inMessage, await result.Content.ReadAsStringAsync());
        Assert.False((await GetSettingsAsync(world.Manager)).Enabled);
    }

    [Fact]
    public async Task Endereco_da_foto_gravado_monta_a_foto_de_cada_um_e_vazio_tira()
    {
        var world = await SetUpAsync();
        var requester = await UserAsync(world.RequesterId);
        var login = requester.Email.Split('@')[0];

        var saved = await UpdateAsync(world.Manager,
            new UpdateEmailSignatureSettingsRequest(true, "{endereco_foto}", "  https://empresa.com/fotos/{usuario}.gif  "));

        Assert.Equal("https://empresa.com/fotos/{usuario}.gif", saved.PhotoUrl);
        Assert.Equal($"https://empresa.com/fotos/{login}.gif", (await GetMineAsync(world.Requester)).Html);

        var cleared = await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "{endereco_foto}", " "));

        Assert.Null(cleared.PhotoUrl);
        Assert.Equal(string.Empty, (await GetMineAsync(world.Requester)).Html);

        await using var db = Fixture.CreateContext();
        Assert.Contains("EmailSignaturePhotoUrl",
            (await db.SettingsAudit.Where(a => a.Area == EmailSignatureService.AuditArea).Select(a => a.ChangedFields).ToListAsync())
                .Last());
    }

    [Theory]
    [InlineData("http://empresa.com/fotos/{usuario}.gif", "https://")]
    [InlineData("https://empresa.com/fotos/{nome}.gif", "{usuario}")]
    [InlineData("fotos/{usuario}.gif", "https://")]
    public async Task Endereco_da_foto_invalido_e_recusado(string photoUrl, string inMessage)
    {
        var world = await SetUpAsync();

        var result = await world.Manager.PutAsJsonAsync("/api/admin/settings/signature",
            new UpdateEmailSignatureSettingsRequest(true, null, photoUrl));

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains(inMessage, await result.Content.ReadAsStringAsync());
        Assert.Null((await GetSettingsAsync(world.Manager)).PhotoUrl);
    }

    [Fact]
    public async Task Previa_usa_o_endereco_da_foto_da_tela_e_nao_o_gravado()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(false, null, "https://antigo.com/{usuario}.gif"));
        var login = (await UserAsync(world.ManagerId)).Email.Split('@')[0];

        var response = await world.Manager.PostAsJsonAsync("/api/admin/settings/signature/preview",
            new PreviewEmailSignatureRequest("{endereco_foto}", "https://novo.com/{usuario}.png"));
        response.EnsureSuccessStatusCode();

        Assert.Equal($"https://novo.com/{login}.png", (await response.Content.ReadJsonAsync<EmailSignaturePreview>())!.Html);
        Assert.Equal("https://antigo.com/{usuario}.gif", (await GetSettingsAsync(world.Manager)).PhotoUrl);
    }

    [Fact]
    public async Task Modelo_acima_do_limite_e_recusado()
    {
        var world = await SetUpAsync();
        var huge = new string('a', SystemSettings.EmailSignatureTemplateMaxLength + 1);

        var result = await world.Manager.PutAsJsonAsync("/api/admin/settings/signature",
            new UpdateEmailSignatureSettingsRequest(true, huge));

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task Previa_usa_os_dados_do_administrador_sem_gravar_e_com_o_gerador_desligado()
    {
        var world = await SetUpAsync();
        var manager = await UserAsync(world.ManagerId);

        var response = await world.Manager.PostAsJsonAsync("/api/admin/settings/signature/preview",
            new PreviewEmailSignatureRequest("<b>{nome}</b>"));
        response.EnsureSuccessStatusCode();

        var preview = await response.Content.ReadJsonAsync<EmailSignaturePreview>();
        Assert.Equal($"<b>{manager.Name}</b>", preview!.Html);

        var settings = await GetSettingsAsync(world.Manager);
        Assert.False(settings.Enabled);
        Assert.True(settings.IsDefaultTemplate);
    }

    [Fact]
    public async Task So_administrador_ve_e_altera_a_configuracao()
    {
        var world = await SetUpAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await world.Technician.GetAsync("/api/admin/settings/signature")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.PutAsJsonAsync("/api/admin/settings/signature",
            new UpdateEmailSignatureSettingsRequest(true, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await world.Technician.PostAsJsonAsync("/api/admin/settings/signature/preview",
            new PreviewEmailSignatureRequest("{nome}"))).StatusCode);
    }

    [Fact]
    public async Task Sem_sessao_nao_ha_assinatura()
    {
        await SetUpAsync();

        var anonymous = Fixture.Api.CreateBrowserClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/signature")).StatusCode);
    }

    [Fact]
    public async Task Senha_provisoria_nao_gera_assinatura()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, null));

        var client = await SignInWithTemporaryPasswordAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/signature")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/settings/signature")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/signatures/{world.RequesterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/signatures/{world.RequesterId}/adjustment",
            new EmailSignatureAdjustmentRequest(JobTitle: "DevOps"))).StatusCode);
    }

    [Fact]
    public async Task Equipe_corrige_a_assinatura_de_outra_pessoa_e_a_correcao_vale_em_minha_assinatura()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(
            true, "{nome}|{cargo}|{endereco_foto}|{ajuste_vertical}", "https://empresa.com/fotos/{usuario}.gif", 50));
        var requester = await UserAsync(world.RequesterId);
        var login = requester.Email.Split('@')[0];

        var before = await GetForAsync(world.Technician, world.RequesterId);

        Assert.Equal($"{requester.Name}||https://empresa.com/fotos/{login}.gif|50", before.Html);
        Assert.True(before.MissingJobTitle);
        Assert.True(before.TemplateUsesVerticalOffset);
        Assert.Equal($"https://empresa.com/fotos/{login}.gif", before.DefaultPhotoUrl);

        var adjusted = await AdjustAsync(world.Technician, world.RequesterId, new EmailSignatureAdjustmentRequest(
            " Nome Corrigido ", "DevOps", "https://empresa.com/fotos/outro-nome.gif", 56));

        Assert.Equal("Nome Corrigido|DevOps|https://empresa.com/fotos/outro-nome.gif|56", adjusted.Html);
        Assert.False(adjusted.MissingJobTitle);
        Assert.Equal("Nome Corrigido", adjusted.Adjustment.Name);
        Assert.Equal(requester.Name, adjusted.AccountName);

        // A própria pessoa recebe a assinatura corrigida, e a conta não muda.
        var mine = await GetMineAsync(world.Requester);
        Assert.Equal(adjusted.Html, mine.Html);
        Assert.False(mine.MissingJobTitle);
        Assert.Equal(requester.Name, (await UserAsync(world.RequesterId)).Name);

        await using var db = Fixture.CreateContext();
        var saved = await db.EmailSignatureAdjustments.SingleAsync(a => a.UserId == world.RequesterId);
        Assert.Equal(world.TechnicianId, saved.UpdatedById);
    }

    [Fact]
    public async Task Correcao_em_branco_apaga_e_a_assinatura_volta_ao_cadastro()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "{nome}|{cargo}"));
        var requester = await UserAsync(world.RequesterId);

        await AdjustAsync(world.Manager, world.RequesterId, new EmailSignatureAdjustmentRequest(JobTitle: "DevOps"));
        var cleared = await AdjustAsync(world.Manager, world.RequesterId, new EmailSignatureAdjustmentRequest(" ", "  ", ""));

        Assert.Equal($"{requester.Name}|", cleared.Html);
        Assert.Null(cleared.Adjustment.JobTitle);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.EmailSignatureAdjustments.AnyAsync(a => a.UserId == world.RequesterId));
    }

    [Fact]
    public async Task Previa_da_correcao_nao_grava()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "{cargo}"));

        var response = await world.Technician.PostAsJsonAsync($"/api/signatures/{world.RequesterId}/preview",
            new EmailSignatureAdjustmentRequest(JobTitle: "Cargo de teste"));
        response.EnsureSuccessStatusCode();

        Assert.Equal("Cargo de teste", (await response.Content.ReadJsonAsync<PersonEmailSignature>())!.Html);
        Assert.Equal(string.Empty, (await GetForAsync(world.Technician, world.RequesterId)).Html);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.EmailSignatureAdjustments.AnyAsync());
    }

    [Fact]
    public async Task Correcao_entra_com_escape_de_html()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, "{cargo}"));

        var adjusted = await AdjustAsync(world.Technician, world.RequesterId,
            new EmailSignatureAdjustmentRequest(JobTitle: "<img src=x onerror=alert(1)>"));

        Assert.Equal("&lt;img src=x onerror=alert(1)&gt;", adjusted.Html);
    }

    [Theory]
    [InlineData(null, null, "http://empresa.com/foto.gif", null, "https://")]
    [InlineData(null, null, null, 301, "ajuste vertical")]
    [InlineData(null, null, null, -101, "ajuste vertical")]
    public async Task Correcao_invalida_e_recusada(string? name, string? jobTitle, string? photoUrl, int? offset, string inMessage)
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, null));

        var result = await world.Technician.PutAsJsonAsync($"/api/signatures/{world.RequesterId}/adjustment",
            new EmailSignatureAdjustmentRequest(name, jobTitle, photoUrl, offset));

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Contains(inMessage, await result.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ajuste_vertical_padrao_fora_da_faixa_e_recusado()
    {
        var world = await SetUpAsync();

        var result = await world.Manager.PutAsJsonAsync("/api/admin/settings/signature",
            new UpdateEmailSignatureSettingsRequest(true, null, null, 1000));

        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task Solicitante_nao_ve_nem_corrige_assinatura_pelo_gerador_da_equipe()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, null));

        foreach (var target in new[] { world.TechnicianId, world.RequesterId })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.GetAsync($"/api/signatures/{target}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.PutAsJsonAsync($"/api/signatures/{target}/adjustment",
                new EmailSignatureAdjustmentRequest(JobTitle: "Diretor"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await world.Requester.PostAsJsonAsync($"/api/signatures/{target}/preview",
                new EmailSignatureAdjustmentRequest())).StatusCode);
        }

        await using var db = Fixture.CreateContext();
        Assert.False(await db.EmailSignatureAdjustments.AnyAsync());
    }

    [Fact]
    public async Task Gerador_desligado_responde_409_e_nao_grava_correcao()
    {
        var world = await SetUpAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await world.Technician.GetAsync($"/api/signatures/{world.RequesterId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await world.Technician.PutAsJsonAsync($"/api/signatures/{world.RequesterId}/adjustment",
            new EmailSignatureAdjustmentRequest(JobTitle: "DevOps"))).StatusCode);

        await using var db = Fixture.CreateContext();
        Assert.False(await db.EmailSignatureAdjustments.AnyAsync());
    }

    [Fact]
    public async Task Pessoa_inexistente_responde_404()
    {
        var world = await SetUpAsync();
        await UpdateAsync(world.Manager, new UpdateEmailSignatureSettingsRequest(true, null));

        Assert.Equal(HttpStatusCode.NotFound, (await world.Technician.GetAsync($"/api/signatures/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await world.Technician.PutAsJsonAsync($"/api/signatures/{Guid.NewGuid()}/adjustment",
            new EmailSignatureAdjustmentRequest(JobTitle: "DevOps"))).StatusCode);
    }

    private static async Task<PersonEmailSignature> GetForAsync(HttpClient client, Guid userId)
    {
        var response = await client.GetAsync($"/api/signatures/{userId}");
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<PersonEmailSignature>())!;
    }

    private static async Task<PersonEmailSignature> AdjustAsync(
        HttpClient client, Guid userId, EmailSignatureAdjustmentRequest request)
    {
        var response = await client.PutAsJsonAsync($"/api/signatures/{userId}/adjustment", request);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<PersonEmailSignature>())!;
    }

    private static async Task<EmailSignatureSettings> GetSettingsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/admin/settings/signature");
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<EmailSignatureSettings>())!;
    }

    private static async Task<EmailSignatureSettings> UpdateAsync(HttpClient client, UpdateEmailSignatureSettingsRequest request)
    {
        var response = await client.PutAsJsonAsync("/api/admin/settings/signature", request);
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<EmailSignatureSettings>())!;
    }

    private static async Task<MyEmailSignature> GetMineAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/signature");
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadJsonAsync<MyEmailSignature>())!;
    }

    private async Task<User> UserAsync(Guid id)
    {
        await using var db = Fixture.CreateContext();

        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
    }

    private async Task GiveJobTitleAsync(Guid userId, string name)
    {
        await using var db = Fixture.CreateContext();

        var jobTitle = new JobTitle { Name = name };
        db.JobTitles.Add(jobTitle);

        var user = await db.Users.SingleAsync(u => u.Id == userId);
        user.JobTitleId = jobTitle.Id;

        await db.SaveChangesAsync();
    }

    private async Task SetOrganizationAsync(string name)
    {
        await using var db = Fixture.CreateContext();

        var settings = await db.SystemSettings.SingleOrDefaultAsync();

        if (settings is null)
        {
            settings = new SystemSettings();
            db.SystemSettings.Add(settings);
        }

        settings.OrganizationName = name;
        await db.SaveChangesAsync();
    }

    private async Task<HttpClient> SignInWithTemporaryPasswordAsync()
    {
        var email = $"provisorio.{Guid.NewGuid():N}@empresa.com";

        await using var db = Fixture.CreateContext();

        var user = new User { Name = "Conta provisória", Email = email, Role = UserRole.Manager, MustChangePassword = true };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var client = Fixture.Api.CreateBrowserClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Password));
        login.EnsureSuccessStatusCode();

        var session = await login.Content.ReadJsonAsync<AuthEndpoints.AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", session!.AccessToken);

        return client;
    }
}
