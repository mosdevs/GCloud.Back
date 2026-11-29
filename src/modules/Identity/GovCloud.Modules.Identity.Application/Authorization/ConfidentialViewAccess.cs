using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// Access-service entry for viewing one resource. Records confidential views here so
/// controllers cannot skip the audit (P071). <see cref="IAuthorizationDecision"/> stays pure.
/// </summary>
public sealed class ConfidentialViewAccess(
    IAuthorizationDecision decisions,
    IAuditEventWriter writer)
{
    public const string UnspecifiedRole = "unspecified";

    public async Task<Result<AuthorizationDecision>> ViewAsync(
        AuthorizationSubject? subject,
        AuthorizationResource resource,
        string? clientIp,
        string? traceId,
        DbTransaction? transaction = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var decision = decisions.Authorize(subject, AuthorizationAction.View, resource);
        if (!decision.IsAllowed
            || !DataClassification.TryParse(resource.ClassificationCode, out var classification)
            || classification != DataClassification.Confidential)
        {
            return Result.Success(decision);
        }

        if (subject is null || subject.UserAccountId == Guid.Empty)
        {
            return Result.Success(decision);
        }

        var draft = new AuditEventDraft(
            subject.UserAccountId,
            SoleRoleOrUnspecified(subject),
            AuditActions.ConfidentialView,
            EntityTypeFor(resource.Type),
            resource.ResourceId == Guid.Empty ? null : resource.ResourceId,
            resource.SubprojectId,
            DataClassification.Confidential.Code,
            clientIp,
            traceId,
            []);

        var append = transaction is null
            ? await writer.AppendAsync(draft, cancellationToken)
            : await writer.AppendAsync(draft, transaction, cancellationToken);
        if (append.IsFailure)
        {
            return Result.Failure<AuthorizationDecision>(append.Error);
        }

        return Result.Success(decision);
    }

    private static string SoleRoleOrUnspecified(AuthorizationSubject subject)
    {
        var assignments = subject.Assignments;
        if (assignments is null || assignments.Count != 1 || string.IsNullOrWhiteSpace(assignments[0].RoleCode))
        {
            return UnspecifiedRole;
        }

        return assignments[0].RoleCode;
    }

    private static string EntityTypeFor(AuthorizationResourceType type) => type switch
    {
        AuthorizationResourceType.StrategicDashboard => "strategic_dashboard",
        AuthorizationResourceType.PlanProgress => "plan_progress",
        AuthorizationResourceType.CostPayment => "cost_payment",
        AuthorizationResourceType.ContractObligation => "contract_obligation",
        AuthorizationResourceType.RiskIssueAction => "risk_issue_action",
        AuthorizationResourceType.ChangeRequest => "change_request",
        AuthorizationResourceType.ContractorEvaluation => "contractor_evaluation",
        AuthorizationResourceType.Document => "document",
        AuthorizationResourceType.UsersAndConfiguration => "users_and_configuration",
        AuthorizationResourceType.AuditLog => "audit_log",
        _ => throw new InvalidOperationException($"Unknown authorization resource type '{type}'."),
    };
}
