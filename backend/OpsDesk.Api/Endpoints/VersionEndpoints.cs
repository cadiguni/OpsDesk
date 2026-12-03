using System.Reflection;

namespace OpsDesk.Api.Endpoints;

/// <summary>Versão e commit da API em execução.</summary>
/// <param name="Version">Versão do produto, a mesma da tag vX.Y.Z (docs/versionamento.md).</param>
/// <param name="Commit">Commit do código, quando o build o conhecia; nulo caso contrário.</param>
public record VersionInfo(string Version, string? Commit);

/// <summary>
/// <c>GET /api/version</c>: qual versão está no ar.
///
/// Anônimo, como o <c>/health</c>, para responder durante um deploy sem credencial à mão.
/// Debaixo de <c>/api</c>, e não na raiz, porque é o único prefixo que o nginx do SPA
/// repassa à API — fora dele, a pergunta feita pelo endereço público cairia no SPA.
/// </summary>
public static class VersionEndpoints
{
    /// <summary>
    /// Lida uma vez: a InformationalVersion vem como "2.1.0+abc123…" quando o SDK conhece o
    /// commit (Directory.Build.props), e só "2.1.0" quando não conhece.
    /// </summary>
    public static readonly VersionInfo Current = Read(typeof(VersionEndpoints).Assembly);

    public static IEndpointRouteBuilder MapVersionEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/version", () => TypedResults.Ok(Current))
            .AllowAnonymous()
            .WithTags("Versão");

        return routes;
    }

    private static VersionInfo Read(Assembly assembly) => Parse(
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        assembly.GetName().Version?.ToString(3) ?? "0.0.0");

    /// <summary>Separa "2.1.0+abc123" em versão e commit. Sufixo vazio conta como ausente.</summary>
    public static VersionInfo Parse(string? informational, string fallback)
    {
        if (string.IsNullOrWhiteSpace(informational))
        {
            return new VersionInfo(fallback, null);
        }

        var plus = informational.IndexOf('+');

        if (plus < 0)
        {
            return new VersionInfo(informational, null);
        }

        var commit = informational[(plus + 1)..];

        return new VersionInfo(informational[..plus], commit.Length == 0 ? null : commit);
    }
}
