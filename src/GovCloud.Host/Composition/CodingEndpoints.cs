using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GovCloud.Host;

/// <summary>
/// HTTP endpoints for the Coding module (P080: configurable WBS levels and basic WBS tree CRUD).
/// Host only maps HTTP requests to application services and never checks role codes directly.
/// </summary>
internal static class CodingEndpoints
{
    public static IEndpointRouteBuilder MapCodingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var levels = endpoints.MapGroup("/api/v1/coding/wbs-levels")
            .WithTags("ساختار شکست کار — سطوح")
            .RequireAuthorization();

        levels.MapGet("/", ListLevelsAsync)
            .WithName("ListWbsLevels")
            .WithSummary("فهرست سطوح ساختار شکست کار")
            .WithDescription("سطوح تعریف‌شده ساختار شکست کار را برمی‌گرداند.")
            .Produces<IReadOnlyList<WbsLevelView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        levels.MapGet("/{levelId:guid}", GetLevelAsync)
            .WithName("GetWbsLevel")
            .WithSummary("دریافت یک سطح ساختار شکست کار")
            .WithDescription("مشخصات یک سطح ساختار شکست کار را با شناسه برمی‌گرداند.")
            .Produces<WbsLevelView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        levels.MapPost("/", CreateLevelAsync)
            .WithName("CreateWbsLevel")
            .WithSummary("تعریف سطح جدید ساختار شکست کار")
            .WithDescription("سطح جدید ساختار شکست کار را از داده می‌سازد بدون آنکه تغییری در کد یا اسمبلی لازم باشد.")
            .Produces<WbsLevelView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        levels.MapPut("/{levelId:guid}", UpdateLevelAsync)
            .WithName("UpdateWbsLevel")
            .WithSummary("به‌روزرسانی سطح ساختار شکست کار")
            .WithDescription("نام، سطوح والد مجاز و قابلیت پذیرش فعالیت یک سطح را به‌روزرسانی می‌کند.")
            .Produces<WbsLevelView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        levels.MapDelete("/{levelId:guid}", DeleteLevelAsync)
            .WithName("DeleteWbsLevel")
            .WithSummary("حذف منطقی سطح ساختار شکست کار")
            .WithDescription("سطح غیرپیش‌فرض و بدون گره فعال را به‌صورت منطقی حذف می‌کند.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var nodes = endpoints.MapGroup("/api/v1/coding/wbs-nodes")
            .WithTags("ساختار شکست کار — گره‌ها")
            .RequireAuthorization();

        nodes.MapGet("/", ListNodesAsync)
            .WithName("ListWbsNodes")
            .WithSummary("فهرست گره‌های ساختار شکست کار")
            .WithDescription("فیلتر عنوان/کد، نوع، وضعیت اجرا، سطح و مسئول؛ sortBy=order/title/code؛ offset=0..100000 و limit=1..200 (پیش‌فرض 100). ترتیب دارای شناسه پایدار است و فیلترها در محدوده RLS اعمال می‌شوند.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .Produces<IReadOnlyList<WbsNodeView>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        nodes.MapGet("/{nodeId:guid}", GetNodeAsync)
            .WithName("GetWbsNode")
            .WithSummary("دریافت یک گره ساختار شکست کار")
            .WithDescription("مشخصات یک گره ساختار شکست کار را در محدوده دسترسی کاربر برمی‌گرداند.")
            .Produces<WbsNodeView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        nodes.MapPost("/", CreateNodeAsync)
            .WithName("CreateWbsNode")
            .WithSummary("ایجاد گره جدید ساختار شکست کار")
            .WithDescription("گره جدیدی را در درخت ساختار شکست کار با رعایت قواعد سطح، عمق و محدوده ثبت می‌کند.")
            .Produces<WbsNodeView>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        nodes.MapPut("/{nodeId:guid}", UpdateNodeAsync)
            .WithName("UpdateWbsNode")
            .WithSummary("به‌روزرسانی گره ساختار شکست کار")
            .WithDescription("عنوان، مشخصات توصیفی، نوع و وضعیت اجرا، وزن، ترتیب، طبقه‌بندی و وضعیت فعال مستقل گره را با ممیزی به‌روزرسانی می‌کند.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .Produces<WbsNodeView>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        nodes.MapDelete("/{nodeId:guid}", DeleteNodeAsync)
            .WithName("DeleteWbsNode")
            .WithSummary("حذف منطقی گره ساختار شکست کار")
            .WithDescription("گره بدون فرزند فعال را به‌صورت منطقی حذف می‌کند.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        var units = endpoints.MapGroup("/api/v1/coding/obs-units").WithTags("ساختار سازمانی").RequireAuthorization();
        units.MapGet("/", ListUnitsAsync).WithName("ListObsUnits").Produces<IReadOnlyList<ObsUnitView>>();
        units.MapGet("/{unitId:guid}", GetUnitAsync).WithName("GetObsUnit").Produces<ObsUnitView>();
        units.MapPost("/", CreateUnitAsync).WithName("CreateObsUnit").Produces<ObsUnitView>(StatusCodes.Status201Created);
        units.MapPut("/{unitId:guid}", UpdateUnitAsync).WithName("UpdateObsUnit").Produces<ObsUnitView>();
        units.MapDelete("/{unitId:guid}", DeleteUnitAsync).WithName("DeleteObsUnit").Produces(StatusCodes.Status204NoContent);

        var raci = nodes.MapGroup("/{nodeId:guid}/raci").WithTags("ماتریس مسئولیت");
        raci.MapGet("/", GetRaciAsync)
            .WithName("GetRaciMatrix")
            .WithSummary("دریافت ماتریس مسئولیت فعالیت یا تصمیم")
            .WithDescription("نوع تصمیم خالی برای فعالیت است. نبود پاسخگو نیاز به نقش ثابت گردش کار را مشخص می‌کند.")
            .Produces<RaciMatrixView>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        raci.MapPut("/", PutRaciAsync)
            .WithName("PutRaciMatrix")
            .WithSummary("ثبت یا جایگزینی ماتریس مسئولیت")
            .WithDescription("چهار گروه نقش مسئول، پاسخگو، مشاور و مطلع را در محدوده مجاز به‌صورت اتمیک ثبت می‌کند.")
            .Produces<RaciMatrixView>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        return endpoints;
    }

    private static async Task<IResult> GetRaciAsync(Guid nodeId, string? decisionType,
        ICurrentUser currentUser, HttpContext httpContext, RequestTrace requestTrace,
        RaciService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.GetAsync(actor!, nodeId, decisionType, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> PutRaciAsync(Guid nodeId, string? decisionType, RaciRoles request,
        ICurrentUser currentUser, HttpContext httpContext, RequestTrace requestTrace,
        RaciService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.PutAsync(actor!, nodeId, decisionType, request, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> ListUnitsAsync(bool? includeInactive, ICurrentUser currentUser, HttpContext httpContext,
        RequestTrace requestTrace, ObsService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.ListAsync(actor!, includeInactive ?? false, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> CreateUnitAsync(CreateObsUnitRequest request, ICurrentUser currentUser, HttpContext httpContext,
        RequestTrace requestTrace, ObsService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.CreateAsync(actor!, request.Code ?? string.Empty, request.Title ?? string.Empty, request.ParentId, cancellationToken);
        return result.IsSuccess ? Results.Created($"/api/v1/coding/obs-units/{result.Value.Id:D}", result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> GetUnitAsync(Guid unitId, ICurrentUser currentUser, HttpContext httpContext,
        RequestTrace requestTrace, ObsService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.GetAsync(actor!, unitId, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> UpdateUnitAsync(Guid unitId, UpdateObsUnitRequest request, ICurrentUser currentUser, HttpContext httpContext,
        RequestTrace requestTrace, ObsService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.UpdateAsync(actor!, unitId, request.Title ?? string.Empty, request.IsActive, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> DeleteUnitAsync(Guid unitId, ICurrentUser currentUser, HttpContext httpContext,
        RequestTrace requestTrace, ObsService service, CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.DeleteAsync(actor!, unitId, cancellationToken);
        return result.IsSuccess ? Results.NoContent() : MapFailure(result.Error);
    }

    private static async Task<IResult> ListLevelsAsync(
        [FromQuery] bool includeInactive,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsLevelService service,
        CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.ListAsync(actor!, includeInactive, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> GetLevelAsync(
        Guid levelId,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsLevelService service,
        CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.GetByIdAsync(actor!, levelId, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> CreateLevelAsync(
        CreateWbsLevelRequest request,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsLevelService service,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.CreateAsync(
            actor!,
            new CreateWbsLevelCommand(
                request.Code ?? string.Empty,
                request.Title ?? string.Empty,
                request.AllowedParentLevelIds,
                request.AcceptsActivities),
            cancellationToken);

        return result.IsSuccess
            ? Results.Created($"/api/v1/coding/wbs-levels/{result.Value.Id:D}", result.Value)
            : MapFailure(result.Error);
    }

    private static async Task<IResult> UpdateLevelAsync(
        Guid levelId,
        UpdateWbsLevelRequest request,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsLevelService service,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.UpdateAsync(
            actor!,
            new UpdateWbsLevelCommand(
                levelId,
                request.Title ?? string.Empty,
                request.AllowedParentLevelIds,
                request.AcceptsActivities,
                request.IsActive),
            cancellationToken);

        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> DeleteLevelAsync(
        Guid levelId,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsLevelService service,
        CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.DeleteAsync(actor!, levelId, cancellationToken);
        return result.IsSuccess ? Results.NoContent() : MapFailure(result.Error);
    }

    private static async Task<IResult> ListNodesAsync(
        [FromQuery] Guid? subprojectId,
        [FromQuery] string? search,
        [FromQuery] string? projectType,
        [FromQuery] string? executionStatus,
        [FromQuery] Guid? levelId,
        [FromQuery] Guid? responsibleUnitId,
        [FromQuery] string? sortBy,
        [FromQuery] bool? descending,
        [FromQuery] int? offset,
        [FromQuery] int? limit,
        [FromQuery] Guid? parentId,
        [FromQuery] bool? includeInactive,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsNodeService service,
        CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var query = new WbsNodeQuery(search, projectType, executionStatus, levelId, responsibleUnitId,
            sortBy ?? "order", descending ?? false, offset ?? 0, limit ?? 100);
        var result = await service.ListAsync(actor!, subprojectId, parentId, includeInactive ?? false, cancellationToken, query);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> GetNodeAsync(
        Guid nodeId,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsNodeService service,
        CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.GetByIdAsync(actor!, nodeId, cancellationToken);
        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> CreateNodeAsync(
        CreateWbsNodeRequest request,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsNodeService service,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.CreateAsync(
            actor!,
            new CreateWbsNodeCommand(
                request.BusinessCode ?? string.Empty,
                request.LevelId,
                request.ParentId,
                request.ProgramId,
                request.SubprojectId,
                request.Title ?? string.Empty,
                request.Weight,
                request.SortOrder,
                request.ClassificationCode ?? DataClassification.NormalCode,
                request.ResponsibleUnitId,
                request.Description,
                request.Objective,
                request.ScopeDescription,
                request.ProjectType,
                request.ExecutionStatus),
            cancellationToken);

        return result.IsSuccess
            ? Results.Created($"/api/v1/coding/wbs-nodes/{result.Value.Id:D}", result.Value)
            : MapFailure(result.Error);
    }

    private static async Task<IResult> UpdateNodeAsync(
        Guid nodeId,
        UpdateWbsNodeRequest request,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsNodeService service,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.UpdateAsync(
            actor!,
            new UpdateWbsNodeCommand(
                nodeId,
                request.Title ?? string.Empty,
                request.Weight,
                request.SortOrder,
                request.ClassificationCode ?? DataClassification.NormalCode,
                request.IsActive,
                request.ResponsibleUnitId,
                request.Description,
                request.Objective,
                request.ScopeDescription,
                request.ProjectType,
                request.ExecutionStatus),
            cancellationToken);

        return result.IsSuccess ? Results.Ok(result.Value) : MapFailure(result.Error);
    }

    private static async Task<IResult> DeleteNodeAsync(
        Guid nodeId,
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        IWbsNodeService service,
        CancellationToken cancellationToken)
    {
        if (!TryBuildActor(currentUser, httpContext, requestTrace, out var actor))
        {
            return Results.Unauthorized();
        }

        var result = await service.DeleteAsync(actor!, nodeId, cancellationToken);
        return result.IsSuccess ? Results.NoContent() : MapFailure(result.Error);
    }

    private static bool TryBuildActor(
        ICurrentUser currentUser,
        HttpContext httpContext,
        RequestTrace requestTrace,
        out CodingActorContext? actor)
    {
        if (!currentUser.IsAuthenticated || currentUser.Account is null)
        {
            actor = null;
            return false;
        }

        var subject = AuthorizationSubject.FromAccount(currentUser.Account);
        var scopes = AuthorizationRlsScopes.ForProjectResource(
            subject,
            httpContext.RequestServices.GetRequiredService<IAuthorizationDecision>(),
            AuthorizationResourceType.PlanProgress);

        var rls = new RlsSessionContext(
            currentUser.Account.UserAccountId,
            scopes.Subprojects,
            DataClassification.NormalCode,
            isAuditor: AuditorRlsSession.IsEffective(subject),
            allowedPrograms: scopes.Programs);

        var traceId = string.IsNullOrWhiteSpace(requestTrace.TraceId) ? null : requestTrace.TraceId;
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString();
        actor = new CodingActorContext(subject, rls, clientIp, traceId);
        return true;
    }

    private static IResult MapFailure(Error error) =>
        error.Code switch
        {
            CodingErrors.UnauthorizedCode => Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                detail: "دسترسی به این عملیات مجاز نیست."),
            "coding.obs_not_found" or CodingErrors.LevelNotFoundCode or CodingErrors.NodeNotFoundCode or CodingErrors.ParentNodeNotFoundCode =>
                Results.Problem(statusCode: StatusCodes.Status404NotFound, detail: error.Message),
            "coding.obs_in_use" or "coding.obs_duplicate_code" or CodingErrors.LevelDuplicateCodeCode
                or CodingErrors.LevelDuplicateTitleCode
                or CodingErrors.NodeDuplicateTitleCode
                or CodingErrors.NodeDuplicateCodeCode
                or CodingErrors.LevelInUseCode
                or CodingErrors.NodeHasChildrenCode
                or CodingErrors.LevelSystemProtectedCode =>
                Results.Problem(statusCode: StatusCodes.Status409Conflict, detail: error.Message),
            CodingErrors.StoreUnavailableCode =>
                Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: error.Message),
            _ => Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: error.Message),
        };
}

internal sealed record CreateWbsLevelRequest(
    string? Code,
    string? Title,
    IReadOnlyList<Guid>? AllowedParentLevelIds,
    bool AcceptsActivities);

internal sealed record CreateObsUnitRequest(string? Code, string? Title, Guid? ParentId);
internal sealed record UpdateObsUnitRequest(string? Title, bool IsActive);

internal sealed record UpdateWbsLevelRequest(
    string? Title,
    IReadOnlyList<Guid>? AllowedParentLevelIds,
    bool AcceptsActivities,
    bool IsActive);

internal sealed record CreateWbsNodeRequest(
    string? BusinessCode,
    Guid LevelId,
    Guid? ParentId,
    Guid ProgramId,
    Guid SubprojectId,
    string? Title,
    decimal Weight,
    int SortOrder,
    string? ClassificationCode,
    Guid ResponsibleUnitId,
    string? Description = null,
    string? Objective = null,
    string? ScopeDescription = null,
    string? ProjectType = null,
    string? ExecutionStatus = null);

internal sealed record UpdateWbsNodeRequest(
    string? Title,
    decimal Weight,
    int SortOrder,
    string? ClassificationCode,
    bool IsActive,
    Guid ResponsibleUnitId,
    string? Description = null,
    string? Objective = null,
    string? ScopeDescription = null,
    string? ProjectType = null,
    string? ExecutionStatus = null);
