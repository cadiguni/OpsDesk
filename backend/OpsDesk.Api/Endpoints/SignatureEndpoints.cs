using OpsDesk.Api.Authorization;
using OpsDesk.Api.Validation;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Signatures;

namespace OpsDesk.Api.Endpoints;

/// <summary>
/// Gerador de assinatura de e-mail (README, seção 13.19). A assinatura é de quem está
/// autenticado e de mais ninguém: a rota não recebe identificador de pessoa, e não há como pedir
/// a de outra conta. O modelo é do administrador.
/// </summary>
public static class SignatureEndpoints
{
    public static IEndpointRouteBuilder MapSignatureEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/signature", GetMine)
            .RequireAuthorization()
            .WithTags("Assinatura")
            .WithSummary("A assinatura de e-mail do usuário autenticado. Com o gerador desligado, enabled vem falso.");

        var settings = routes
            .MapGroup("/api/admin/settings/signature")
            .RequireAuthorization(AuthorizationPolicies.Manager)
            .WithTags("Configurações");

        settings.MapGet("/", GetSettings)
            .WithSummary("Se o gerador está ligado e o modelo em uso.");

        settings.MapPut("/", UpdateSettings)
            .ValidatingBody<UpdateEmailSignatureSettingsRequest>()
            .WithSummary("Liga ou desliga o gerador e grava o modelo. Modelo vazio volta ao padrão.");

        settings.MapPost("/preview", Preview)
            .ValidatingBody<PreviewEmailSignatureRequest>()
            .WithSummary("Aplica um modelo, sem gravar, aos dados de quem está configurando.");

        return routes;
    }

    private static async Task<IResult> GetMine(
        EmailSignatureService signatures, ICurrentUser currentUser, CancellationToken cancellationToken) =>
        TypedResults.Ok(await signatures.GetMineAsync(currentUser.Viewer.UserId, cancellationToken));

    private static async Task<IResult> GetSettings(
        EmailSignatureService signatures, CancellationToken cancellationToken) =>
        TypedResults.Ok(await signatures.GetSettingsAsync(cancellationToken));

    private static async Task<IResult> UpdateSettings(
        UpdateEmailSignatureSettingsRequest request,
        EmailSignatureService signatures,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await signatures.UpdateSettingsAsync(request, currentUser.Viewer.UserId, cancellationToken));

    private static async Task<IResult> Preview(
        PreviewEmailSignatureRequest request,
        EmailSignatureService signatures,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var preview = await signatures.PreviewAsync(request, currentUser.Viewer.UserId, cancellationToken);

        return preview is null ? TypedResults.NotFound() : TypedResults.Ok(preview);
    }
}
