using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Application;

public sealed class AccountDeactivationService(
    IClock clock,
    IUserAccountDeactivationStore store,
    IKeycloakSessionRevoker sessionRevoker,
    ILogger<AccountDeactivationService> logger) : IAccountDeactivationService
{
    public const string ActiveRole = "system";
    public const string EntityType = "identity.user_account";

    public async Task<Result> DeactivateAsync(DeactivateUserAccount command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var reason = AccountDeactivationOutboxFactory.NormalizeReason(command.Reason);
        if (reason is { Length: > AccountDeactivationOutboxFactory.MaxReasonLength })
        {
            return Result.Failure(IdentityErrors.DeactivationReasonInvalid());
        }

        var account = await store.FindTrackedAsync(command.UserAccountId, cancellationToken);
        if (account is null)
        {
            return Result.Failure(IdentityErrors.AccountNotFound());
        }

        var disabled = account.Disable();
        if (disabled.IsFailure)
        {
            return Result.Failure(disabled.Error);
        }

        var message = AccountDeactivationOutboxFactory.Deactivated(
            account,
            command.ActorId,
            reason,
            command.TraceId,
            clock);
        var audit = new AuditEventDraft(
            command.ActorId,
            ActiveRole,
            AuditActions.AccessChange,
            EntityType,
            account.Id,
            SubprojectId: null,
            DataClassification.Normal.Code,
            ClientIp: null,
            command.TraceId,
            [AuditChangeField.Value("status", "active", "disabled")]);
        var commit = await store.CommitDisableAsync(account, message, audit, cancellationToken);
        if (commit.IsFailure)
        {
            return commit;
        }

        // Local disable is already committed. Keycloak failure must not roll it back:
        // the next Host request rejects the JWT from the local status (USR-03).
        try
        {
            await sessionRevoker.RevokeAllSessionsAsync(account.KeycloakSubjectId, cancellationToken);
            await store.CompleteSessionRevocationAsync(account.Id, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Keycloak session revoke failed after local deactivation. UserAccountId={UserAccountId} Outcome={Outcome}",
                account.Id,
                "pending");
            return Result.Failure(IdentityErrors.SessionRevocationPending());
        }

        return Result.Success();
    }
}
