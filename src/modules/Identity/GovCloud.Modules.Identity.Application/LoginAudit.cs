using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

/// <summary>
/// Independent login audit (no business transaction). Failed and successful local
/// account decisions from JWT validation call this. The authenticated Keycloak event importer
/// separately records actual password failures and lockouts before a token exists.
/// </summary>
public sealed class LoginAudit(IAuditEventWriter writer)
{
    public const string EntityType = "identity.user_account";
    public const string UnspecifiedRole = "unspecified";

    public Task<Result<AuditEventReceipt>> RecordSuccessAsync(
        AuthenticatedAccount account,
        string? clientIp,
        string? traceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        return writer.AppendAsync(
            Draft(
                AuditActions.LoginSuccess,
                account.UserAccountId,
                SoleRoleOrUnspecified(account.Roles),
                account.UserAccountId,
                clientIp,
                traceId),
            cancellationToken);
    }

    public Task<Result<AuditEventReceipt>> RecordFailureAsync(
        Guid? userAccountId,
        string? clientIp,
        string? traceId,
        CancellationToken cancellationToken = default) =>
        writer.AppendAsync(
            Draft(
                AuditActions.LoginFailure,
                userAccountId is Guid id && id != Guid.Empty ? id : LoginAuditActors.Unknown,
                UnspecifiedRole,
                userAccountId is Guid entity && entity != Guid.Empty ? entity : null,
                clientIp,
                traceId),
            cancellationToken);

    private static AuditEventDraft Draft(
        string action,
        Guid actorId,
        string activeRole,
        Guid? entityId,
        string? clientIp,
        string? traceId) =>
        new(
            actorId,
            activeRole,
            action,
            EntityType,
            entityId,
            SubprojectId: null,
            DataClassification.Normal.Code,
            clientIp,
            traceId,
            []);

    private static string SoleRoleOrUnspecified(IReadOnlyList<RoleAssignmentView> roles)
    {
        if (roles is null || roles.Count != 1 || string.IsNullOrWhiteSpace(roles[0].RoleCode))
        {
            return UnspecifiedRole;
        }

        return roles[0].RoleCode;
    }
}
