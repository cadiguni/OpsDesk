using OpsDesk.Api.Authorization;
using OpsDesk.Api.Validation;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Categories;
using OpsDesk.Application.Common;
using OpsDesk.Application.Staff;
using OpsDesk.Application.Tickets;
using OpsDesk.Application.Users;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Api.Endpoints;

/// <summary>
/// Endpoints de chamado.
///
/// Nenhum deles filtra por usuário: quem faz isso é o <c>VisibleTo</c> dentro do
/// <c>TicketService</c>, no <c>IQueryable</c>. O que estes endpoints fazem é exigir
/// autenticação e traduzir a consulta em parâmetros.
/// </summary>
public static class TicketEndpoints
{
    public static IEndpointRouteBuilder MapTicketEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes
            .MapGroup("/api/tickets")
            .RequireAuthorization()
            .WithTags("Chamados");

        group.MapPost("/", Create)
            .ValidatingBody<CreateTicketRequest>()
            .WithSummary("Abre um chamado.");

        group.MapGet("/", List)
            .WithSummary("Lista os chamados visíveis para o usuário, com filtros e paginação.");

        group.MapGet("/{id:guid}", Get)
            .WithSummary("Detalhe do chamado.");

        group.MapGet("/{id:guid}/comments", ListComments)
            .WithSummary("Comentarios visiveis para o usuario.");

        group.MapPost("/{id:guid}/comments", AddComment)
            .ValidatingBody<AddCommentRequest>()
            .WithSummary("Registra um comentario publico ou interno.");

        group.MapGet("/{id:guid}/history", ListHistory)
            .WithSummary("Historico de alteracoes do chamado.");

        group.MapPost("/{id:guid}/status", ChangeStatus)
            .ValidatingBody<ChangeStatusRequest>()
            .WithSummary("Move o chamado na maquina de estados.");

        group.MapPost("/bulk/status", BulkChangeStatus)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .ValidatingBody<BulkChangeStatusRequest>()
            .WithSummary("Aplica a mesma mudança de status a vários chamados; cada um tem o seu resultado.");

        group.MapPost("/{id:guid}/classification", ChangeClassification)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .ValidatingBody<ChangeClassificationRequest>()
            .WithSummary("Troca prioridade e categoria. Prioridade recalcula o SLA.");

        group.MapPost("/{id:guid}/assignment", Assign)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithSummary("Define ou remove o tecnico responsavel.");

        routes.MapGet("/api/categories", ListCategories)
            .RequireAuthorization()
            .WithTags("Categorias")
            .WithSummary("Categorias ativas, para os seletores da interface.");

        // POST e não GET: título e descrição de chamado não vão para a URL, que fica em log
        // de proxy e no histórico do navegador.
        routes.MapPost("/api/categories/suggestion", SuggestCategory)
            .RequireAuthorization()
            .ValidatingBody<CategorySuggestionRequest>()
            .WithTags("Categorias")
            .WithSummary("Categoria sugerida pelas palavras-chave para o título e a descrição; 204 quando nenhuma decide.");

        routes.MapGet("/api/users", ListUsers)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithTags("Usuarios")
            .WithSummary("Usuarios ativos, para abrir chamado em nome de outra pessoa.");

        routes.MapGet("/api/staff", ListStaff)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithTags("Usuarios")
            .WithSummary("Técnicos e administradores ativos, para o seletor de responsável.");

        routes.MapPost("/api/staff/{id:guid}/absence", SetAbsence)
            .RequireAuthorization(AuthorizationPolicies.Staff)
            .WithTags("Usuarios")
            .WithSummary("Marca ou tira a ausência. A própria pessoa marca a sua; o administrador, a de qualquer um da equipe.");

        return routes;
    }

    private static async Task<IResult> Create(
        CreateTicketRequest request,
        TicketService tickets,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var result = await tickets.CreateAsync(request, currentUser.Viewer, cancellationToken);

        return result switch
        {
            CreateTicketResult.Created created =>
                TypedResults.Created($"/api/tickets/{created.Ticket.Id}", created.Ticket),

            CreateTicketResult.CategoryNotFound notFound => TypedResults.Problem(
                detail: notFound.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Categoria inválida"),

            CreateTicketResult.RequesterNotFound requesterNotFound => TypedResults.Problem(
                detail: requesterNotFound.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Solicitante inválido"),

            // 403 e não 400: o pedido está correto, o perfil é que não pode fazê-lo.
            CreateTicketResult.RequesterNotAllowed notAllowed => TypedResults.Problem(
                detail: notAllowed.Message,
                statusCode: StatusCodes.Status403Forbidden,
                title: "Abertura em nome de terceiro não permitida"),

            CreateTicketResult.AttachmentsInvalid attachmentsInvalid => TypedResults.Problem(
                detail: attachmentsInvalid.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Anexo inválido"),

            // Falta de política de SLA é erro de configuração do sistema, não do pedido do
            // usuário — daí 500 e não 400. O log do Serilog registra a prioridade.
            CreateTicketResult.SlaPolicyMissing missing => TypedResults.Problem(
                detail: missing.Message,
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Política de SLA ausente"),

            _ => throw new InvalidOperationException(
                $"Resultado de criação não tratado: {result.GetType().Name}.")
        };
    }

    private static async Task<IResult> List(
        TicketService tickets,
        ICurrentUser currentUser,
        CancellationToken cancellationToken,
        // Os arrays vêm repetidos na query string: ?status=Open&status=Triage
        TicketStatus[]? status = null,
        TicketPriority[]? priority = null,
        Guid? categoryId = null,
        Guid? assignedTechnicianId = null,
        bool? unassigned = null,
        bool? overdue = null,
        string? search = null,
        TicketSort sort = TicketSort.CreatedAtDescending,
        DateTimeOffset? createdFrom = null,
        DateTimeOffset? createdBefore = null,
        string? tag = null,
        bool? absentAssignee = null,
        int? page = null,
        int? pageSize = null)
    {
        var filter = new TicketFilter(
            status, priority, categoryId, assignedTechnicianId, unassigned, overdue, search, sort)
        {
            // PageRequest limita o tamanho; pedido maior é reduzido em silêncio, nunca
            // honrado. Ver PageRequest.MaxPageSize.
            Page = new PageRequest(page, pageSize),
            CreatedFrom = createdFrom,
            CreatedBefore = createdBefore,
            Tag = tag,
            AbsentAssignee = absentAssignee
        };

        var result = await tickets.ListAsync(filter, currentUser.Viewer, cancellationToken);

        return TypedResults.Ok(result);
    }

    private static async Task<IResult> Get(
        Guid id,
        TicketService tickets,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var ticket = await tickets.GetAsync(id, currentUser.Viewer, cancellationToken);

        // 404 tanto para inexistente quanto para chamado de terceiro. Um 403 aqui
        // confirmaria que o chamado existe para quem estivesse testando identificadores.
        return ticket is null ? TypedResults.NotFound() : TypedResults.Ok(ticket);
    }

    private static async Task<IResult> ListComments(
        Guid id,
        TicketCommentService comments,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await comments.ListAsync(id, currentUser.Viewer, cancellationToken));

    private static async Task<IResult> AddComment(
        Guid id,
        AddCommentRequest request,
        TicketCommentService comments,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var result = await comments.AddAsync(id, request, currentUser.Viewer, cancellationToken);

        return result switch
        {
            AddCommentResult.Added added => TypedResults.Created(
                $"/api/tickets/{id}/comments/{added.Comment.Id}", added.Comment),

            AddCommentResult.TicketNotFound => TypedResults.NotFound(),

            AddCommentResult.ClosingNotAllowed => TypedResults.Problem(
                detail: "Seu perfil não permite fechar o chamado neste status. O comentário não foi enviado.",
                statusCode: StatusCodes.Status409Conflict,
                title: "Fechamento não permitido"),

            AddCommentResult.InternalNotAllowed forbidden => TypedResults.Problem(
                detail: forbidden.Message,
                statusCode: StatusCodes.Status403Forbidden,
                title: "Comentário interno não permitido"),

            AddCommentResult.AttachmentsInvalid attachmentsInvalid => TypedResults.Problem(
                detail: attachmentsInvalid.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Anexo inválido"),

            AddCommentResult.TicketClosed closed => TypedResults.Problem(
                detail: closed.Message,
                statusCode: StatusCodes.Status409Conflict,
                title: "Chamado encerrado"),

            AddCommentResult.ReopenWindowExpired expired => TypedResults.Problem(
                detail: expired.Message,
                statusCode: StatusCodes.Status409Conflict,
                title: "Prazo de reabertura encerrado"),

            _ => throw new InvalidOperationException(
                $"Resultado de comentário não tratado: {result.GetType().Name}.")
        };
    }

    private static async Task<IResult> ListHistory(
        Guid id,
        TicketService tickets,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await tickets.ListHistoryAsync(id, currentUser.Viewer, cancellationToken));

    private static async Task<IResult> ChangeStatus(
        Guid id,
        ChangeStatusRequest request,
        TicketWorkflowService workflow,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var result = await workflow.ChangeStatusAsync(id, request, currentUser.Viewer, cancellationToken);

        return result switch
        {
            ChangeStatusResult.Changed changed => TypedResults.Ok(changed.Ticket),

            ChangeStatusResult.TicketNotFound => TypedResults.NotFound(),

            // 409 e não 400: o pedido está bem formado, mas conflita com o estado atual do
            // chamado — que pode ter mudado entre a tela carregar e o clique.
            ChangeStatusResult.TransitionRejected rejected => TypedResults.Problem(
                detail: rejected.Message,
                statusCode: StatusCodes.Status409Conflict,
                title: "Transição não permitida"),

            ChangeStatusResult.ReopenWindowExpired expired => TypedResults.Problem(
                detail: expired.Message,
                statusCode: StatusCodes.Status409Conflict,
                title: "Prazo de reabertura encerrado"),

            _ => throw new InvalidOperationException(
                $"Resultado de mudança de status não tratado: {result.GetType().Name}.")
        };
    }

    private static async Task<IResult> BulkChangeStatus(
        BulkChangeStatusRequest request,
        TicketWorkflowService workflow,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await workflow.BulkChangeStatusAsync(request, currentUser.Viewer, cancellationToken));

    private static async Task<IResult> ChangeClassification(
        Guid id,
        ChangeClassificationRequest request,
        TicketWorkflowService workflow,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var result = await workflow.ChangeClassificationAsync(
            id, request, currentUser.Viewer, cancellationToken);

        return result switch
        {
            ChangeClassificationResult.Changed changed => TypedResults.Ok(changed.Ticket),

            ChangeClassificationResult.TicketNotFound => TypedResults.NotFound(),

            ChangeClassificationResult.NotAllowed notAllowed => TypedResults.Problem(
                detail: notAllowed.Message,
                statusCode: StatusCodes.Status403Forbidden,
                title: "Reclassificação não permitida"),

            ChangeClassificationResult.CategoryNotFound categoryNotFound => TypedResults.Problem(
                detail: categoryNotFound.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Categoria inválida"),

            // 409 e não 400: o pedido está bem formado, mas conflita com o estado atual.
            ChangeClassificationResult.TicketClosed closed => TypedResults.Problem(
                detail: closed.Message,
                statusCode: StatusCodes.Status409Conflict,
                title: "Chamado encerrado"),

            ChangeClassificationResult.SlaPolicyMissing missing => TypedResults.Problem(
                detail: missing.Message,
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Política de SLA ausente"),

            _ => throw new InvalidOperationException(
                $"Resultado de reclassificação não tratado: {result.GetType().Name}.")
        };
    }

    private static async Task<IResult> Assign(
        Guid id,
        AssignRequest request,
        TicketWorkflowService workflow,
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var result = await workflow.AssignAsync(id, request, currentUser.Viewer, cancellationToken);

        return result switch
        {
            AssignResult.Assigned assigned => TypedResults.Ok(assigned.Ticket),

            AssignResult.TicketNotFound => TypedResults.NotFound(),

            AssignResult.NotAllowed notAllowed => TypedResults.Problem(
                detail: notAllowed.Message,
                statusCode: StatusCodes.Status403Forbidden,
                title: "Atribuição não permitida"),

            AssignResult.TechnicianInvalid invalid => TypedResults.Problem(
                detail: invalid.Message,
                statusCode: StatusCodes.Status400BadRequest,
                title: "Responsável inválido"),

            _ => throw new InvalidOperationException(
                $"Resultado de atribuição não tratado: {result.GetType().Name}.")
        };
    }

    private static async Task<IResult> ListUsers(
        UserDirectoryService users,
        CancellationToken cancellationToken,
        string? search = null) =>
        TypedResults.Ok(await users.SearchAsync(search, cancellationToken));

    private static async Task<IResult> SetAbsence(
        Guid id,
        SetAbsenceRequest request,
        StaffAbsenceService absences,
        ICurrentUser currentUser,
        CancellationToken cancellationToken) =>
        await absences.SetAsync(id, request, currentUser.Viewer, cancellationToken) switch
        {
            SetAbsenceResult.Saved saved => TypedResults.Ok(saved.Person),
            SetAbsenceResult.NotFound => TypedResults.NotFound(),
            SetAbsenceResult.Forbidden => TypedResults.Forbid(),
            SetAbsenceResult.Invalid invalid => TypedResults.Problem(
                detail: invalid.Message, statusCode: StatusCodes.Status400BadRequest, title: "Ausência inválida"),
            var other => throw new InvalidOperationException($"Resultado de ausência não tratado: {other.GetType().Name}.")
        };

    private static async Task<IResult> ListStaff(
        TicketWorkflowService workflow, CancellationToken cancellationToken) =>
        TypedResults.Ok(await workflow.ListStaffAsync(cancellationToken));

    private static async Task<IResult> ListCategories(
        TicketService tickets, ICurrentUser currentUser, CancellationToken cancellationToken, bool includeInactive = false) =>
        // Solicitante pedindo as desativadas recebe as ativas: ele só usa a lista para abrir
        // chamado, e categoria desativada não serve para isso.
        TypedResults.Ok(await tickets.ListCategoriesAsync(includeInactive && currentUser.Viewer.IsStaff, cancellationToken));

    /// <summary>
    /// A sugestão da abertura pelo portal (especificação, seção 7.1). Só sugere: quem escolhe é
    /// quem abre, e depois a triagem. Nada é gravado.
    /// </summary>
    private static async Task<IResult> SuggestCategory(
        CategorySuggestionRequest request,
        CategoryClassificationService classifier,
        CancellationToken cancellationToken) =>
        await classifier.ClassifyAsync(request.Title, request.Description, cancellationToken) is { } classification
            ? TypedResults.Ok(CategorySuggestion.From(classification))
            : TypedResults.NoContent();
}
