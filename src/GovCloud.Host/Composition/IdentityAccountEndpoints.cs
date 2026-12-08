using System.Threading.RateLimiting;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Results;
using Microsoft.AspNetCore.RateLimiting;

namespace GovCloud.Host;

internal static class IdentityAccountEndpoints
{
    public static IServiceCollection AddIdentityAccountRateLimits(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("identity-recovery", context =>
                RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst(GovCloudClaimTypes.UserAccountId)?.Value ?? "anonymous",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
        });
        return services;
    }

    public static IEndpointRouteBuilder MapIdentityAccountEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var accounts = endpoints.MapGroup("/api/v1/identity/programs/{programId:guid}/accounts")
            .WithTags("مدیریت حساب کاربری").RequireAuthorization();
        accounts.MapGet("/", ListAsync).WithName("ListManagedAccounts").WithSummary("فهرست حساب‌های ایجادشده توسط مدیر در محدوده مجاز")
            .Produces<IReadOnlyList<ManagedAccountView>>();
        accounts.MapGet("/{accountId:guid}", GetAsync).WithName("GetManagedAccount").WithSummary("مشاهده مشخصات مجاز حساب")
            .Produces<ManagedAccountView>();
        accounts.MapPost("/", CreateAsync).WithName("CreateManagedAccount").WithSummary("ایجاد حساب انسانی بدون نقش و بدون دریافت رمز")
            .Produces<ManagedAccountView>(StatusCodes.Status201Created);
        accounts.MapPut("/{accountId:guid}", UpdateAsync).WithName("UpdateManagedAccount").WithSummary("ویرایش نام نمایشی با کنترل همزمانی")
            .Produces<ManagedAccountView>();
        accounts.MapPut("/{accountId:guid}/status", StatusAsync).WithName("ChangeManagedAccountStatus").WithSummary("تعلیق، غیرفعال‌سازی یا فعال‌سازی مجدد حساب")
            .Produces<ManagedAccountView>();
        accounts.MapPost("/{accountId:guid}/recovery", RecoverAsync).WithName("RecoverManagedAccount").WithSummary("درخواست ارسال پیوند بازیابی از ارائه‌دهنده هویت")
            .RequireRateLimiting("identity-recovery").Produces(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status429TooManyRequests);
        accounts.MapGet("/{accountId:guid}/sessions", SessionsAsync).WithName("ListAccountSessions").WithSummary("مشاهده نشست‌های خود یا حساب تحت مدیریت")
            .Produces<IReadOnlyList<AccountSessionView>>();
        accounts.MapDelete("/{accountId:guid}/sessions/{handle}", RevokeAsync).WithName("RevokeAccountSession").WithSummary("پایان نشست با بررسی مالکیت")
            .Produces(StatusCodes.Status202Accepted);
        foreach (var endpoint in new[] { accounts })
        {
            endpoint.ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized)
                .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
                .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        }
        return endpoints;
    }

    private static async Task<IResult> ListAsync(Guid programId, ICurrentUser current, HttpContext http, int offset = 0, int limit = 50)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.ListAsync(current.Account, programId, offset, limit, http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Ok(result.Value);
    }
    private static async Task<IResult> GetAsync(Guid programId, Guid accountId, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.GetAsync(current.Account, programId, accountId, http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Ok(result.Value);
    }
    private static async Task<IResult> CreateAsync(Guid programId, CreateManagedAccount command, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.CreateAsync(current.Account, programId, command, Trace(http), http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Created($"/api/v1/identity/programs/{programId:D}/accounts/{result.Value.Id:D}", result.Value);
    }
    private static async Task<IResult> UpdateAsync(Guid programId, Guid accountId, UpdateManagedAccount command, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.UpdateAsync(current.Account, programId, accountId, command, Trace(http), http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Ok(result.Value);
    }
    private static async Task<IResult> StatusAsync(Guid programId, Guid accountId, ChangeManagedAccountStatus command, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.ChangeStatusAsync(current.Account, programId, accountId, command, Trace(http), http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Ok(result.Value);
    }
    private static async Task<IResult> SessionsAsync(Guid programId, Guid accountId, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.SessionsAsync(current.Account, programId, accountId, http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Ok(result.Value);
    }
    private static async Task<IResult> RevokeAsync(Guid programId, Guid accountId, string handle, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.RevokeSessionAsync(current.Account, programId, accountId, handle, Trace(http), http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Accepted(value: new { status = "pending" });
    }
    private static async Task<IResult> RecoverAsync(Guid programId, Guid accountId, ICurrentUser current, HttpContext http)
    {
        if (current.Account is null) return Results.Unauthorized();
        var service = http.RequestServices.GetService<IIdentityAccountService>();
        if (service is null) return Unavailable();
        var result = await service.RecoverAsync(current.Account, programId, accountId, Trace(http), http.RequestAborted);
        return result.IsFailure ? Failure(result.Error) : Results.Accepted(value: new { status = "requested" });
    }
    private static string? Trace(HttpContext http) => http.RequestServices.GetService<RequestTrace>()?.TraceId;
    private static IResult Unavailable() => Failure(AccountLifecycleErrors.ProviderUnavailable());
    private static IResult Failure(Error error) => Results.Problem(detail: error.Message, statusCode: error.Code switch
    {
        "identity.account_forbidden" => StatusCodes.Status403Forbidden,
        "identity.account_not_found" or "identity.session_not_found" => StatusCodes.Status404NotFound,
        "identity.account_revision_conflict" or "identity.account_duplicate" => StatusCodes.Status409Conflict,
        "identity.provider_unavailable" or "identity.session_revocation_pending" => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest,
    }, extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}
