using OpsDesk.Api.Authorization;
using OpsDesk.Api.Validation;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Signatures;

namespace OpsDesk.Api.Endpoints;

/// <summary>
/// Gerador de assinatura de e-mail (especificação, seções 13.19 e 13.20). Em <c>/api/signature</c>, a
/// assinatura é de quem está autenticado e de mais ninguém: a rota não recebe identificador de
/// pessoa. A de outra pessoa, e a correção dela, ficam em <c>/api/signatures/{id}</c>, só para a
/// equipe, que é quem gera e corrige assinaturas. O modelo é do administrador.
/// </summary>
public static class SignatureEndpoints
{
    public static IEndpointRouteBuilder MapSignatureEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/signature", GetMine)
            .RequireAuthorization()
            .WithTags("Assinatura")
            .WithSummary("A assinatura de e-mail do usuário autenticado. Com o gerador desligado, enabled vem falso.");

        var people = routes
            .MapGroup("/api/signatures/{userId:guid}")
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithTags("Assinatura");

        people.MapGet("/", GetFor)
            .WithSummary("A assinatura de uma pessoa, com a correção gravada para ela. 409 com o gerador desligado.");

        people.MapPut("/adjustment", Adjust)
            .ValidatingBody<EmailSignatureAdjustmentRequest>()
            .WithSummary("Grava a correção da assinatura da pessoa: nome, cargo, foto e ajuste vertical. Tudo vazio apaga.");

        people.MapPost("/preview", PreviewFor)
            .ValidatingBody<EmailSignatureAdjustmentRequest>()
            .WithSummary("A assinatura da pessoa com uma correção ainda não gravada, sem gravar.");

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

    private static async Task<IResult> GetFor(
        Guid userId, EmailSignatureService signatures, CancellationToken cancellationToken) =>
        ToResult(await signatures.GetForAsync(userId, cancellationToken: cancellationToken));

    private static async Task<IResult> Adjust(
        Guid userId,
        EmailSignatureAdjustmentRequest request,
        EmailSignatureService signatures,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        ToResult(await signatures.AdjustAsync(userId, request, currentUser.Viewer.UserId, cancellationToken));

    private static async Task<IResult> PreviewFor(
        Guid userId,
        EmailSignatureAdjustmentRequest request,
        EmailSignatureService signatures,
        CancellationToken cancellationToken) =>
        ToResult(await signatures.GetForAsync(userId, request, cancellationToken));

    private static IResult ToResult(PersonEmailSignatureResult result) => result switch
    {
        PersonEmailSignatureResult.Found found => TypedResults.Ok(found.Signature),
        PersonEmailSignatureResult.UserNotFound => TypedResults.NotFound(),
        PersonEmailSignatureResult.Disabled => TypedResults.Problem(
            detail: "O gerador de assinatura está desligado. Quem o liga é o administrador, em Configurações, aba Assinatura.",
            statusCode: StatusCodes.Status409Conflict,
            title: "Gerador desligado"),
        _ => throw new InvalidOperationException($"Resultado de assinatura não tratado: {result.GetType().Name}.")
    };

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
