using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Host;

internal static class IdentityPolicyEndpoints
{
    public static IEndpointRouteBuilder MapIdentityPolicyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var roles = endpoints.MapGroup("/api/v1/identity/programs/{programId:guid}/roles")
            .WithTags("مدیریت نقش و مجوز").RequireAuthorization();
        Describe(roles.MapGet("/", ListAsync), "ListIdentityRoles", "فهرست نقش‌های قابل مشاهدهٔ مدیر").Produces<IReadOnlyList<ManagedRoleView>>();
        Describe(roles.MapPost("/", CreateAsync), "CreateIdentityRole", "تعریف نقش و سیاست محدود به کلان‌پروژه").Produces<ManagedRoleView>();
        Describe(roles.MapPut("/{roleId:guid}", UpdateAsync), "UpdateIdentityRole", "ویرایش نقش سفارشی با کنترل نسخه").Produces<ManagedRoleView>();
        var assignments = endpoints.MapGroup("/api/v1/identity/programs/{programId:guid}/users/{userId:guid}/assignments")
            .WithTags("تخصیص نقش و محدوده").RequireAuthorization();
        Describe(assignments.MapPut("/", AssignAsync), "AssignIdentityRole", "تخصیص یا اصلاح نقش و محدودهٔ مجاز").Produces(StatusCodes.Status204NoContent);
        Describe(assignments.MapDelete("/{assignmentId:guid}", RevokeAsync), "RevokeIdentityRole", "لغو تخصیص دائمی یا مدت‌دار").Produces(StatusCodes.Status204NoContent);
        return endpoints;
    }

    private static RouteHandlerBuilder Describe(RouteHandlerBuilder endpoint, string name, string summary) =>
        endpoint.WithName(name).WithSummary(summary)
            .WithDescription("نیازمند مدیر محلی همان کلان‌پروژه و MFA؛ کد نقش پایدار، خودارتقایی ممنوع و تغییرات هم‌تراکنش با ممیزی هستند.")
            .ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(503);

    private static async Task<IResult> ListAsync(Guid programId, ICurrentUser user, IServiceProvider services, CancellationToken ct)
    {
        var service = services.GetService<IIdentityPolicyService>();
        if (service is null) return Unavailable();
        var result = await service.ListAsync(Subject(user), programId, ct);
        return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error);
    }

    private static async Task<IResult> CreateAsync(Guid programId, ManagedRoleInput input, ICurrentUser user, IServiceProvider services, HttpContext http, CancellationToken ct)
    {
        var service = services.GetService<IIdentityPolicyService>();
        if (service is null) return Unavailable();
        var result = await service.CreateAsync(Subject(user), programId, input, http.TraceIdentifier, ct);
        return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error);
    }

    private static async Task<IResult> UpdateAsync(Guid programId, Guid roleId, ManagedRoleUpdate input, ICurrentUser user, IServiceProvider services, HttpContext http, CancellationToken ct)
    {
        var service = services.GetService<IIdentityPolicyService>();
        if (service is null) return Unavailable();
        var result = await service.UpdateAsync(Subject(user), programId, roleId, input, http.TraceIdentifier, ct);
        return result.IsSuccess ? Results.Ok(result.Value) : Failure(result.Error);
    }

    private static async Task<IResult> AssignAsync(Guid programId, Guid userId, ManagedAssignmentInput input, ICurrentUser user, IServiceProvider services, HttpContext http, CancellationToken ct)
    {
        var service = services.GetService<IIdentityPolicyService>();
        if (service is null) return Unavailable();
        var result = await service.AssignAsync(Subject(user), programId, userId, input, http.TraceIdentifier, ct);
        return result.IsSuccess ? Results.NoContent() : Failure(result.Error);
    }

    private static async Task<IResult> RevokeAsync(Guid programId, Guid userId, Guid assignmentId, bool? temporary, ICurrentUser user, IServiceProvider services, HttpContext http, CancellationToken ct)
    {
        var service = services.GetService<IIdentityPolicyService>();
        if (service is null) return Unavailable();
        var result = await service.RevokeAsync(Subject(user), programId, userId, assignmentId, temporary ?? false, http.TraceIdentifier, ct);
        return result.IsSuccess ? Results.NoContent() : Failure(result.Error);
    }

    private static AuthorizationSubject? Subject(ICurrentUser user) => user is { IsAuthenticated: true, Account: not null }
        ? AuthorizationSubject.FromAccount(user.Account) : null;
    private static IResult Unavailable() => Results.Problem(statusCode: 503, detail: "ذخیره‌سازی مدیریت هویت پیکربندی نشده است.");
    private static IResult Failure(Error error) => Results.Problem(statusCode: error.Code switch
    {
        "identity.administration_forbidden" => 403,
        "identity.policy_not_found" => 404,
        "identity.policy_conflict" => 409,
        _ => 400,
    }, detail: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}
