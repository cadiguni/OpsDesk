using OpsDesk.Api.Authorization;
using OpsDesk.Api.Validation;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Common;
using OpsDesk.Application.Tags;

namespace OpsDesk.Api.Endpoints;

/// <summary>
/// Tags (especificação, seções 7.2 e 13.17). Todas exigem a política de equipe: o solicitante não
/// lê nem põe tag, e chamado de outro perfil responde 403 antes de qualquer consulta.
/// </summary>
public static class TagEndpoints
{
    public static IEndpointRouteBuilder MapTagEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/tags", Search)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithTags("Tags")
            .WithSummary("Tags que contêm o termo, as mais usadas primeiro. Para o autocompletar.");

        var ticket = routes
            .MapGroup("/api/tickets/{id:guid}/tags")
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithTags("Tags");

        ticket.MapGet("/", List)
            .WithSummary("Tags do chamado.");

        ticket.MapPost("/", Add)
            .ValidatingBody<AddTagRequest>()
            .WithSummary("Põe a tag no chamado, criando-a se ainda não existe.");

        ticket.MapDelete("/{tagId:guid}", Remove)
            .WithSummary("Tira a tag do chamado.");

        var admin = routes
            .MapGroup("/api/admin/tags")
            .RequireAuthorization(AuthorizationPolicies.Manager)
            .WithTags("Administração de tags");

        admin.MapGet("/", AdminList)
            .WithSummary("Todas as tags, com quantos chamados cada uma tem.");

        admin.MapPut("/{id:guid}", Rename)
            .ValidatingBody<RenameTagRequest>()
            .WithSummary("Renomeia. Nome de outra tag é recusado: para juntar, use mesclar.");

        admin.MapPost("/{id:guid}/merge", Merge)
            .WithSummary("Junta esta tag na indicada; esta deixa de existir.");

        admin.MapDelete("/{id:guid}", Delete)
            .WithSummary("Exclui a tag e a tira de todos os chamados.");

        return routes;
    }

    private static async Task<IResult> Search(TagService tags, CancellationToken cancellationToken, string? search = null) =>
        TypedResults.Ok(await tags.SearchAsync(search, cancellationToken));

    private static async Task<IResult> List(
        Guid id, TagService tags, ICurrentUser currentUser, CancellationToken cancellationToken) =>
        await tags.ListAsync(id, currentUser.Viewer, cancellationToken) is { } list
            ? TypedResults.Ok(list)
            : TypedResults.NotFound();

    private static async Task<IResult> Add(
        Guid id, AddTagRequest request, TagService tags, ICurrentUser currentUser, CancellationToken cancellationToken) =>
        ToResult(await tags.AddAsync(id, request, currentUser.Viewer, cancellationToken));

    private static async Task<IResult> Remove(
        Guid id, Guid tagId, TagService tags, ICurrentUser currentUser, CancellationToken cancellationToken) =>
        ToResult(await tags.RemoveAsync(id, tagId, currentUser.Viewer, cancellationToken));

    private static IResult ToResult(ChangeTicketTagsResult result) => result switch
    {
        ChangeTicketTagsResult.Changed changed => TypedResults.Ok(changed.Tags),
        ChangeTicketTagsResult.TicketNotFound or ChangeTicketTagsResult.TagNotOnTicket => TypedResults.NotFound(),
        ChangeTicketTagsResult.TooMany tooMany => TypedResults.Problem(
            detail: tooMany.Message, statusCode: StatusCodes.Status409Conflict, title: "Tags demais"),
        _ => throw new InvalidOperationException($"Resultado de tag não tratado: {result.GetType().Name}.")
    };

    private static async Task<IResult> AdminList(
        TagAdministrationService tags,
        CancellationToken cancellationToken,
        string? search = null,
        int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await tags.ListAsync(
            new ManagedTagFilter(search) { Page = new PageRequest(page, pageSize) }, cancellationToken));

    private static async Task<IResult> Rename(
        Guid id, RenameTagRequest request, TagAdministrationService tags, CancellationToken cancellationToken) =>
        ToResult(await tags.RenameAsync(id, request, cancellationToken));

    private static async Task<IResult> Merge(
        Guid id, MergeTagRequest request, TagAdministrationService tags, CancellationToken cancellationToken) =>
        ToResult(await tags.MergeAsync(id, request, cancellationToken));

    private static async Task<IResult> Delete(
        Guid id, TagAdministrationService tags, CancellationToken cancellationToken) =>
        ToResult(await tags.DeleteAsync(id, cancellationToken));

    private static IResult ToResult(ManageTagResult result) => result switch
    {
        ManageTagResult.Saved saved => TypedResults.Ok(saved.Tag),
        ManageTagResult.Deleted => TypedResults.NoContent(),
        ManageTagResult.TagNotFound => TypedResults.NotFound(),
        ManageTagResult.NameTaken taken => TypedResults.Problem(
            detail: taken.Message, statusCode: StatusCodes.Status409Conflict, title: "Nome de tag em uso"),
        ManageTagResult.SameTag same => TypedResults.Problem(
            detail: same.Message, statusCode: StatusCodes.Status400BadRequest, title: "Mescla inválida"),
        _ => throw new InvalidOperationException($"Resultado de administração de tag não tratado: {result.GetType().Name}.")
    };
}
