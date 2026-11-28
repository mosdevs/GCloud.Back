using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Application;

public sealed class ContractorInvitationService(
    IClock clock,
    IContractorInvitationGracePolicy gracePolicy,
    IRoleDefinitionByCodeQuery roleDefinitionByCodeQuery,
    IContractorInvitationStore store,
    IMfaEnrollmentSync mfaEnrollment,
    ILogger<ContractorInvitationService> logger) : IContractorInvitationService
{
    public async Task<Result<IssuedContractorInvitation>> IssueAsync(
        IssueContractorInvitation command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var issued = ContractorInvitation.Issue(
            clock,
            command.ActorId,
            command.ContractId,
            command.ContractEndsAt,
            command.LetterReference,
            command.DisplayName,
            command.KeycloakSubjectId,
            gracePolicy.PostContractGraceDays);
        if (issued.IsFailure)
        {
            return Result.Failure<IssuedContractorInvitation>(issued.Error);
        }

        var (invitation, plaintext) = issued.Value;
        var marked = await mfaEnrollment.ApplyAsync(
            AccountKind.Human,
            invitation.KeycloakSubjectId,
            mfaRequired: true,
            cancellationToken);
        if (marked.IsFailure)
        {
            logger.LogWarning(
                "MFA enrollment failed before contractor invitation was committed. Outcome={Outcome}",
                marked.Error.Code);
            return Result.Failure<IssuedContractorInvitation>(marked.Error);
        }

        var letter = ContractorInvitationOutboxFactory.Issued(invitation, plaintext, command.TraceId, clock);
        var commit = await store.CommitIssuedAsync(invitation, letter, cancellationToken);
        if (commit.IsFailure)
        {
            return Result.Failure<IssuedContractorInvitation>(commit.Error);
        }

        return Result.Success(
            new IssuedContractorInvitation(
                invitation.Id,
                plaintext,
                invitation.ContractEndsAt,
                invitation.ExpiresAt,
                invitation.GraceDaysApplied));
    }

    public async Task<Result<AcceptedContractorInvitation>> AcceptAsync(
        AcceptContractorInvitation command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!InvitationToken.TryHash(command.Token, out var tokenHash))
        {
            return Result.Failure<AcceptedContractorInvitation>(IdentityErrors.InvitationNotFound());
        }

        var role = await roleDefinitionByCodeQuery.FindAsync(WellKnownRoleCodes.ContractorUser, cancellationToken);
        if (role is null)
        {
            return Result.Failure<AcceptedContractorInvitation>(IdentityErrors.ContractorRoleMissing());
        }

        UserAccount? acceptedAccount = null;
        var committed = await store.CommitAcceptanceAsync(
            tokenHash,
            invitation =>
            {
                var accept = invitation.Accept(clock, role);
                if (accept.IsSuccess)
                {
                    acceptedAccount = accept.Value;
                    var acceptedMessage = ContractorInvitationOutboxFactory.Accepted(
                        invitation,
                        accept.Value.Id,
                        command.TraceId,
                        clock);
                    return AcceptanceDecision.Succeed(accept.Value, acceptedMessage);
                }

                if (accept.Error.Code is IdentityErrors.InvitationExpiredCode
                    or IdentityErrors.InvitationAlreadyUsedCode
                    or IdentityErrors.InvitationRevokedCode)
                {
                    var rejected = ContractorInvitationOutboxFactory.Rejected(
                        invitation,
                        accept.Error,
                        command.TraceId,
                        clock);
                    return AcceptanceDecision.Reject(accept.Error, rejected);
                }

                return AcceptanceDecision.Fail(accept.Error);
            },
            cancellationToken);
        if (committed.IsFailure)
        {
            return committed;
        }

        if (acceptedAccount is null)
        {
            throw new InvalidOperationException("Accepted contractor invitation did not produce a user account.");
        }

        var marked = await mfaEnrollment.ApplyAsync(
            acceptedAccount.Kind,
            acceptedAccount.KeycloakSubjectId,
            acceptedAccount.RequiresMfa(),
            cancellationToken);
        if (marked.IsFailure)
        {
            logger.LogWarning(
                "MFA enrollment failed after contractor acceptance was committed. Outcome={Outcome}",
                IdentityErrors.MfaMarkerFailedCode);
            return Result.Failure<AcceptedContractorInvitation>(IdentityErrors.MfaMarkerFailed());
        }

        return committed;
    }

    public async Task<Result> RevokeAsync(
        RevokeContractorInvitation command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await store.CommitRevocationAsync(
            command.InvitationId,
            invitation =>
            {
                var revoke = invitation.Revoke(clock, command.ActorId);
                if (revoke.IsFailure)
                {
                    return RevocationDecision.Fail(revoke.Error);
                }

                var message = ContractorInvitationOutboxFactory.Revoked(
                    invitation,
                    command.ActorId,
                    command.TraceId,
                    clock);
                return RevocationDecision.Succeed(message);
            },
            cancellationToken);
    }
}
