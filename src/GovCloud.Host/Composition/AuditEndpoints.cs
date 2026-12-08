using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using Microsoft.AspNetCore.Mvc;

namespace GovCloud.Host;

internal static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/audit/events").RequireAuthorization().WithTags("سوابق ممیزی");
        group.MapGet("/", ReadAsync).WithName("SearchAuditEvents")
            .WithSummary("جست‌وجوی محدود سوابق ممیزی")
            .Produces<AuditLogPage>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403);
        group.MapGet("/export", ExportAsync).WithName("ExportAuditEvents")
            .WithSummary("آماده‌سازی خروجی مجاز ممیزی در قالب CSV")
            .Produces(200, contentType: "text/csv").ProducesProblem(400).ProducesProblem(401).ProducesProblem(403);
        return endpoints;
    }

    private static Task<IResult> ReadAsync([AsParameters] AuditHttpQuery query, ICurrentUser user,
        IAuthorizationDecision decisions, IIdentityScopeOwnershipQuery ownership, IAuditLogReader reader,
        IAuditEventWriter writer, HttpContext http, CancellationToken cancellationToken) =>
        ExecuteAsync(query, false, user, decisions, ownership, reader, writer, http, cancellationToken);

    private static Task<IResult> ExportAsync([AsParameters] AuditHttpQuery query, ICurrentUser user,
        IAuthorizationDecision decisions, IIdentityScopeOwnershipQuery ownership, IAuditLogReader reader,
        IAuditEventWriter writer, HttpContext http, CancellationToken cancellationToken) =>
        ExecuteAsync(query, true, user, decisions, ownership, reader, writer, http, cancellationToken);

    private static async Task<IResult> ExecuteAsync(AuditHttpQuery input, bool export, ICurrentUser user,
        IAuthorizationDecision decisions, IIdentityScopeOwnershipQuery ownership, IAuditLogReader reader,
        IAuditEventWriter writer, HttpContext http, CancellationToken cancellationToken)
    {
        if (!user.IsAuthenticated || user.Account is null)
        {
            return Results.Unauthorized();
        }

        var query = new AuditLogQuery(input.From, input.To, input.ActorId, input.Action,
            input.AfterSequence ?? 0, export ? AuditLogRules.MaximumExportSize : input.Limit ?? 100);
        if (input.ProgramId == Guid.Empty || (export && input.Limit is not null)
            || (input.Global ? input.SubprojectId is not null : input.SubprojectId is null))
        {
            return InvalidQuery();
        }

        var subject = AuthorizationSubject.FromAccount(user.Account);
        var resource = new AuthorizationResource(AuthorizationResourceType.AuditLog, Guid.Empty,
            ProgramId: input.ProgramId, SubprojectId: input.SubprojectId, ClassificationCode: DataClassification.NormalCode);
        if (!decisions.Authorize(subject, AuthorizationAction.View, resource).IsAllowed
            || (export && !decisions.Authorize(subject, AuthorizationAction.Export, resource).IsAllowed))
        {
            return Results.Forbid();
        }

        if (input.Global)
        {
            if (!user.Account.CanReadGlobalAudit || !IdentityAdministration.IsAdministrator(subject, input.ProgramId))
            {
                return Results.Forbid();
            }
        }
        else if (!await ownership.BelongsToProgramAsync(input.ProgramId, ScopeKindDto.Subproject,
                     input.SubprojectId!.Value, cancellationToken))
        {
            return Results.Forbid();
        }

        var classifications = new List<string> { DataClassification.NormalCode };
        if (decisions.Authorize(subject, AuthorizationAction.ManageAccounts,
                resource with { Type = AuthorizationResourceType.UsersAndConfiguration }).IsAllowed)
        {
            classifications.Add(DataClassification.InternalCode);
        }
        if (decisions.Authorize(subject, AuthorizationAction.ExportConfidential,
                resource with { ClassificationCode = DataClassification.ConfidentialCode }).IsAllowed)
        {
            classifications.Add(DataClassification.ConfidentialCode);
        }

        var access = new AuditLogAccess(input.SubprojectId, input.Global, classifications);
        if (!AuditLogRules.IsValid(query, access, export))
        {
            return InvalidQuery();
        }

        http.Response.Headers.CacheControl = "no-store";
        try
        {
            var entries = await reader.ReadAsync(query, access, cancellationToken);
            if (export && entries.Count > AuditLogRules.MaximumExportSize)
            {
                await RecordAsync("limit_rejected", cancellationToken);
                return Results.Problem(statusCode: 400, detail: "تعداد سوابق از سقف خروجی بیشتر است؛ فیلتر را محدود کنید.");
            }

            if (export)
            {
                var bytes = AuditLogRules.Csv(entries, cancellationToken);
                if (!await RecordAsync("prepared", cancellationToken))
                {
                    return Results.Problem(statusCode: 503, detail: "ثبت رویداد خروجی ممکن نیست.");
                }

                return Results.File(bytes, "text/csv; charset=utf-8", "audit-events.csv");
            }

            var page = entries.Take(query.Limit).ToArray();
            if (page.Any(e => e.Classification == DataClassification.ConfidentialCode)
                && !await RecordAsync("viewed", cancellationToken))
            {
                return Results.Problem(statusCode: 503, detail: "ثبت مشاهده اطلاعات حساس ممکن نیست.");
            }

            return Results.Ok(new AuditLogPage(page, entries.Count > query.Limit ? page[^1].Sequence : null));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (export)
            {
                using var auditTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await RecordAsync(exception is OperationCanceledException ? "cancelled" : "failed", auditTimeout.Token);
                }
                catch (Exception auditException) when (auditException is not OutOfMemoryException)
                {
                    // Preserve the original failure; audit storage cannot record its own outage.
                }
            }

            throw;
        }

        async Task<bool> RecordAsync(string outcome, CancellationToken token)
        {
            var result = await writer.AppendAsync(new AuditEventDraft(subject.UserAccountId, "audit_authorized",
                export ? AuditActions.Export : AuditActions.ConfidentialView, "audit_report", null, input.SubprojectId,
                DataClassification.InternalCode, null, http.TraceIdentifier,
                [AuditChangeField.Value("outcome", null, outcome)]), token);
            return result.IsSuccess;
        }
    }

    private static IResult InvalidQuery() => Results.Problem(statusCode: 400,
        detail: "فیلتر ممیزی معتبر نیست؛ بازه UTC حداکثر ۳۱ روز و محدوده صریح لازم است.");
}

internal sealed record AuditHttpQuery(Guid ProgramId, DateTimeOffset From, DateTimeOffset To,
    Guid? SubprojectId, bool Global = false, Guid? ActorId = null, string? Action = null, long? AfterSequence = null, int? Limit = null);
