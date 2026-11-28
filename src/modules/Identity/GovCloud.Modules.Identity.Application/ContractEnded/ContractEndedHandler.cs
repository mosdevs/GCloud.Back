using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Application;

public sealed class ContractEndedHandler(
    IContractEndedQuery query,
    IContractorInvitationService invitations,
    IAccountDeactivationService deactivation,
    ILogger<ContractEndedHandler> logger) : IContractEndedHandler
{
    public async Task<Result<ContractEndedEffect>> HandleAsync(
        ContractEnded message,
        string? traceId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.ContractId == Guid.Empty)
        {
            return Result.Failure<ContractEndedEffect>(CommonErrors.RequiredField(nameof(message.ContractId)));
        }

        var invitationsRevoked = 0;
        var invitationsAlreadyClosed = 0;
        var accountsDeactivated = 0;
        var accountsAlreadyInactive = 0;
        var hardFailure = false;

        var pendingIds = await query.ListPendingInvitationIdsAsync(message.ContractId, cancellationToken);
        foreach (var invitationId in pendingIds)
        {
            var revoke = await invitations.RevokeAsync(
                new RevokeContractorInvitation(invitationId, ContractEndedActors.System, traceId),
                cancellationToken);
            if (revoke.IsSuccess)
            {
                invitationsRevoked++;
                continue;
            }

            if (revoke.Error.Code is IdentityErrors.InvitationNotPendingCode
                or IdentityErrors.InvitationNotFoundCode)
            {
                invitationsAlreadyClosed++;
                continue;
            }

            hardFailure = true;
            logger.LogWarning(
                "ContractEnded invitation revoke failed. ContractId={ContractId} InvitationId={InvitationId} ErrorCode={ErrorCode}",
                message.ContractId,
                invitationId,
                revoke.Error.Code);
        }

        var accountIds = await query.ListContractorAccountIdsAsync(message.ContractId, cancellationToken);
        foreach (var accountId in accountIds)
        {
            var disable = await deactivation.DeactivateAsync(
                new DeactivateUserAccount(
                    ContractEndedActors.System,
                    accountId,
                    ContractEndedReasons.Text,
                    traceId),
                cancellationToken);
            if (disable.IsSuccess)
            {
                accountsDeactivated++;
                continue;
            }

            if (disable.Error.Code is IdentityErrors.AccountDisabledCode
                or IdentityErrors.AccountNotFoundCode
                or CommonErrors.AlreadyDeletedCode)
            {
                accountsAlreadyInactive++;
                continue;
            }

            hardFailure = true;
            logger.LogWarning(
                "ContractEnded account deactivation failed. ContractId={ContractId} UserAccountId={UserAccountId} ErrorCode={ErrorCode}",
                message.ContractId,
                accountId,
                disable.Error.Code);
        }

        var effect = new ContractEndedEffect(
            invitationsRevoked,
            invitationsAlreadyClosed,
            accountsDeactivated,
            accountsAlreadyInactive);

        if (hardFailure)
        {
            return Result.Failure<ContractEndedEffect>(IdentityErrors.ContractEndedIncomplete());
        }

        return Result.Success(effect);
    }
}
