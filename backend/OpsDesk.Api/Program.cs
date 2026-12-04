using System.Text;
using System.Text.Json.Serialization;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OpsDesk.Api.Authentication;
using OpsDesk.Api.Authorization;
using OpsDesk.Api.Endpoints;
using OpsDesk.Api.Maintenance;
using OpsDesk.Api.Networking;
using OpsDesk.Api.RateLimiting;
using OpsDesk.Api.Validation;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Auth;
using OpsDesk.Infrastructure;
using OpsDesk.Infrastructure.Authentication;
using OpsDesk.Infrastructure.Persistence;
using OpsDesk.Infrastructure.Persistence.Seed;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Logger mínimo antes do host subir, para que falha de configuração apareça em algum lugar
// em vez de matar o processo em silêncio.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddOpsDeskInfrastructure(builder.Configuration);

    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<HttpContextCurrentUser>();
    builder.Services.AddScoped<ICurrentUser>(provider => provider.GetRequiredService<HttpContextCurrentUser>());
    builder.Services.AddScoped<IActorScope>(provider => provider.GetRequiredService<HttpContextCurrentUser>());

    // Os validators vivem na Application; o registro varre aquele assembly.
    builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

    // O JwtOptions vem por DI, e não de uma leitura direta do IConfiguration aqui.
    // Ler configuração durante a montagem do pipeline captura o valor daquele instante e
    // ignora fontes registradas depois — é o que faz a configuração de um teste de
    // integração não surtir efeito, sem nenhum erro para indicar o problema.
    builder.Services
        .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
        {
            var jwt = jwtOptions.Value;

            // Sem remapeamento de nomes de claim. Com ele ligado, "sub" viraria a URI
            // longa do ClaimTypes na entrada e a leitura por nome curto falharia em
            // silêncio — é a causa clássica de "a claim está no token mas não chega".
            bearer.MapInboundClaims = false;

            bearer.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = jwt.Issuer,
                ValidAudience = jwt.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),

                // Os nomes que o RequireRole e o User.Identity.Name vão procurar.
                NameClaimType = OpsDeskClaims.Name,
                RoleClaimType = OpsDeskClaims.Role,

                // Token de acesso é curto; tolerar cinco minutos de desvio anularia isso.
                ClockSkew = TimeSpan.FromSeconds(30)
            };
        });

    builder.Services.AddAuthorizationBuilder().AddOpsDeskPolicies();

    builder.Services
        .AddOptions<RateLimitOptions>()
        .Bind(builder.Configuration.GetSection(RateLimitOptions.SectionName));

    builder.Services.AddRateLimiter(options => options.AddOpsDeskPolicies());

    // Pelas options, e não lido aqui: a lista de proxies confiáveis vem de configuração, e
    // ler configuração durante a montagem congela o valor (ver CLAUDE.md).
    builder.Services
        .AddOptions<ForwardedHeadersOptions>()
        .Configure<IConfiguration>(ProxyTrust.Configure);

    builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
        .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
        .AllowAnyHeader()
        .AllowAnyMethod()
        // O refresh token viaja em cookie httpOnly, e cookie entre origens exige isto.
        .AllowCredentials()));

    // Enum como texto no JSON, e não como inteiro.
    //
    // Mesma razão de persistir enum como string no banco: "Technician" se lê, 1 não. E
    // tem consequência prática — os tipos do frontend são gerados do schema OpenAPI, e com
    // inteiro o TypeScript receberia `role: number`, perdendo a união fechada de valores
    // que hoje garante em tempo de compilação que todo perfil tem rótulo na interface.
    builder.Services.ConfigureHttpJsonOptions(options =>
        options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    // Teto do multipart acima do limite por arquivo do AttachmentService, de propósito:
    // arquivo entre um e outro é recusado pelo serviço, com 413 e mensagem dizendo qual
    // é o limite. Fosse o teto igual, o framework cortaria antes e a pessoa receberia um
    // erro genérico de pedido malformado.
    builder.Services.Configure<FormOptions>(options =>
        options.MultipartBodyLengthLimit = 32 * 1024 * 1024);

    builder.Services.AddHostedService<PendingAttachmentCleanup>();
    builder.Services.AddHostedService<OutboundEmailDispatcher>();
    builder.Services.AddHostedService<SlaAlertScheduler>();
    builder.Services.AddHostedService<HolidayRenewal>();
    builder.Services.AddHostedService<MailboxPoller>();

    builder.Services.AddOpenApi();

    builder.Services
        .AddHealthChecks()
        .AddDbContextCheck<OpsDeskDbContext>("postgres")
        .AddOpsDeskReadiness();

    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<MalformedRequestHandler>();

    var app = builder.Build();

    // Instalação do banco pela linha de comando, antes de qualquer coisa: o processo faz a
    // tarefa e termina, sem abrir porta nenhuma. É como o schema e os dados de referência
    // sobem fora de Development.
    if (DatabaseCommands.Requested(args))
    {
        return await DatabaseCommands.RunAsync(app, args);
    }

    // Configuração que passaria pela subida e quebraria no uso. Vem antes das tarefas de
    // banco para que o erro seja o da configuração, e não o que ela causa depois.
    app.ValidateConfiguration();

    await app.ApplyDatabaseStartupTasksAsync();

    // Primeiro de tudo: o IP de origem corrigido precisa valer para o log da requisição e
    // para o rate limiting, que vêm depois.
    app.UseForwardedHeaders();

    app.UseSerilogRequestLogging();
    app.UseExceptionHandler();
    app.UseStatusCodePages();

    // TLS termina na borda (Container Apps / Front Door), por isso não há
    // UseHttpsRedirection: dentro do container a API fala HTTP, e redirecionar aqui
    // quebraria o health check do orquestrador.

    app.UseCors();

    // Autenticação vem antes do rate limiter de propósito.
    //
    // A cota de envio de anexo é por usuário, e a partição só consegue ler a claim do
    // token depois que a autenticação preencheu o `context.User`. Com o limitador antes,
    // toda requisição autenticada caía na partição de fallback por IP — o que num
    // escritório atrás de NAT significa uma cota única para a empresa inteira, e nos
    // testes significou uma cota única para a suíte toda.
    //
    // As cotas anônimas não perdem nada com isso: login e renovação continuam
    // particionados por IP, e a autenticação num pedido sem token é só não preencher
    // usuário nenhum.
    app.UseAuthentication();
    app.UseRateLimiter();
    app.UseAuthorization();

    // Depois da autorização: assim quem chega sem sessão recebe o 401 de sempre, e o 403
    // de senha provisória fica reservado a quem de fato está autenticado.
    app.UsePasswordChangeRequired();

    // Liveness: o processo responde e o banco está alcançável. É o que decide reiniciar
    // o contêiner, então os testes de readiness ficam de fora — reiniciar não aplica
    // migration nem roda seed, e incluí-los daria um laço de reinício sem diagnóstico.
    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        Predicate = check => !check.Tags.Contains(ReadinessChecks.Tag)
    }).AllowAnonymous();

    // Readiness: além do acima, o schema está na versão da aplicação e os dados de
    // referência existem. É o que decide mandar tráfego.
    app.MapHealthChecks("/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains(ReadinessChecks.Tag),
        ResponseWriter = ReadinessResponse.WriteAsync
    }).AllowAnonymous();
    app.MapAuthEndpoints();
    app.MapMicrosoftSignInEndpoints();
    app.MapTicketEndpoints();
    app.MapAttachmentEndpoints();
    app.MapDashboardEndpoints();
    app.MapUserAdministrationEndpoints();
    app.MapCategoryAdministrationEndpoints();
    app.MapTagEndpoints();
    app.MapJobTitleAdministrationEndpoints();
    app.MapNotificationEndpoints();
    app.MapSignatureEndpoints();
    app.MapHolidayEndpoints();
    app.MapInboundEmailEndpoints();
    app.MapImportEndpoints();
    app.MapFunEndpoints();
    app.MapVersionEndpoints();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "OpsDesk API"));
    }

    Log.Information("OpsDesk API iniciada no ambiente {Environment}.", app.Environment.EnvironmentName);

    await app.RunAsync();
    return 0;
}
catch (Exception ex)
{
    Log.Fatal(ex, "A API encerrou durante a inicialização.");
    return 1;
}
finally
{
    await Log.CloseAndFlushAsync();
}

internal static class StartupTasks
{
    /// <summary>
    /// Aplica migrations e o seed de dados de referência.
    ///
    /// Migration automática só em desenvolvimento: em produção o schema sobe como etapa
    /// explícita do deploy, para que ninguém descubra uma alteração de banco pelo log de
    /// inicialização. Invariante 7 do CLAUDE.md — nunca EnsureCreated, sempre migration.
    /// </summary>
    public static async Task ApplyDatabaseStartupTasksAsync(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();

        var db = scope.ServiceProvider.GetRequiredService<OpsDeskDbContext>();
        await db.Database.MigrateAsync();

        var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
        await seeder.SeedAsync(includeDevelopmentUsers: true);
    }
}
