using System.Data;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class EfContractorInvitationStore(
    IdentityDbContext db,
    ILogger<EfContractorInvitationStore> logger) : IContractorInvitationStore
{
    private const string OutboxSchema = "identity";

    public async Task<Result> CommitIssuedAsync(
        ContractorInvitation invitation,
        OutboxMessage letter,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        ArgumentNullException.ThrowIfNull(letter);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            db.ContractorInvitations.Add(invitation);
            await db.SaveChangesAsync(cancellationToken);
            await OutboxWriter.InsertAsync(
                transaction.GetDbTransaction(),
                OutboxSchema,
                letter,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception exception) when (exception is DbUpdateException or PostgresException)
        {
            await transaction.RollbackAsync(cancellationToken);

            if (TryMapIssueDuplicate(exception, out var duplicate))
            {
                LogFailure(invitation.Id, duplicate.Code);
                return Result.Failure(duplicate);
            }

            if (IsUniqueViolation(exception, "ux_contractor_invitation_token_hash"))
            {
                LogFailure(invitation.Id, "token_hash_collision");
                throw new InvalidOperationException(
                    "Contractor invitation token hash collision during issue.",
                    exception);
            }

            throw;
        }
    }

    public async Task<Result<AcceptedContractorInvitation>> CommitAcceptanceAsync(
        byte[] tokenHash,
        Func<ContractorInvitation, AcceptanceDecision> decide,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tokenHash);
        ArgumentNullException.ThrowIfNull(decide);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);
        var completed = false;

        try
        {
            var invitation = await LockByTokenHashAsync(tokenHash, cancellationToken);
            if (invitation is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                completed = true;
                return Result.Failure<AcceptedContractorInvitation>(IdentityErrors.InvitationNotFound());
            }

            var decision = decide(invitation);
            var result = await CompleteAcceptanceAsync(invitation, decision, transaction, cancellationToken);
            completed = true;
            return result;
        }
        catch (Exception exception)
        {
            if (!completed)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            if (exception is DbUpdateException or PostgresException && IsUserAccountUniqueViolation(exception))
            {
                var invitationId = await TryReadInvitationIdAfterLockAsync(tokenHash, cancellationToken);
                if (invitationId.HasValue)
                {
                    LogFailure(invitationId.Value, IdentityErrors.DuplicateKeycloakSubjectCode);
                }

                return Result.Failure<AcceptedContractorInvitation>(IdentityErrors.DuplicateKeycloakSubject());
            }

            throw;
        }
    }

    public async Task<Result> CommitRevocationAsync(
        Guid invitationId,
        Func<ContractorInvitation, RevocationDecision> decide,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decide);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);

        try
        {
            var invitation = await LockByIdAsync(invitationId, cancellationToken);
            if (invitation is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return Result.Failure(IdentityErrors.InvitationNotFound());
            }

            var decision = decide(invitation);
            if (!decision.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                LogFailure(invitation.Id, decision.Error.Code);
                return Result.Failure(decision.Error);
            }

            if (decision.Message is null)
            {
                throw new InvalidOperationException("Revocation success requires an outbox message.");
            }

            await db.SaveChangesAsync(cancellationToken);
            await OutboxWriter.InsertAsync(
                transaction.GetDbTransaction(),
                OutboxSchema,
                decision.Message,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private async Task<Result<AcceptedContractorInvitation>> CompleteAcceptanceAsync(
        ContractorInvitation invitation,
        AcceptanceDecision decision,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        switch (decision.Kind)
        {
            case AcceptanceDecisionKind.Fail:
                await transaction.RollbackAsync(cancellationToken);
                LogFailure(invitation.Id, decision.Error.Code);
                return Result.Failure<AcceptedContractorInvitation>(decision.Error);

            case AcceptanceDecisionKind.Reject:
                if (decision.Account is not null)
                {
                    throw new InvalidOperationException("Reject decisions must not carry an account.");
                }

                if (decision.Message is null)
                {
                    throw new InvalidOperationException("Reject decisions require an outbox message.");
                }

                db.Entry(invitation).State = EntityState.Unchanged;
                await OutboxWriter.InsertAsync(
                    transaction.GetDbTransaction(),
                    OutboxSchema,
                    decision.Message,
                    cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                LogFailure(invitation.Id, decision.Error.Code);
                return Result.Failure<AcceptedContractorInvitation>(decision.Error);

            case AcceptanceDecisionKind.Succeed:
                if (decision.Account is null)
                {
                    throw new InvalidOperationException("Succeed decisions require an account.");
                }

                if (decision.Message is null)
                {
                    throw new InvalidOperationException("Succeed decisions require an outbox message.");
                }

                if (!ValidateAcceptedAccount(decision.Account, invitation))
                {
                    await transaction.RollbackAsync(cancellationToken);
                    LogFailure(invitation.Id, IdentityErrors.InvitationRoleInvalidCode);
                    return Result.Failure<AcceptedContractorInvitation>(IdentityErrors.InvitationRoleInvalid());
                }

                db.UserAccounts.Add(decision.Account);
                await db.SaveChangesAsync(cancellationToken);
                await OutboxWriter.InsertAsync(
                    transaction.GetDbTransaction(),
                    OutboxSchema,
                    decision.Message,
                    cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return Result.Success(
                    new AcceptedContractorInvitation(
                        invitation.Id,
                        decision.Account.Id,
                        invitation.ContractId,
                        invitation.KeycloakSubjectId));

            default:
                throw new InvalidOperationException($"Unknown acceptance decision kind '{decision.Kind}'.");
        }
    }

    private async Task<ContractorInvitation?> LockByTokenHashAsync(
        byte[] tokenHash,
        CancellationToken cancellationToken) =>
        await db.ContractorInvitations
            .FromSql(
                $"""
                 SELECT id, contract_id, letter_reference, letter_reference_normalized, display_name,
                        keycloak_subject_id, token_hash, status, contract_ends_at, expires_at,
                        grace_days_applied, accepted_at, revoked_at, revoked_by, user_account_id,
                        business_code, created_at, created_by, deleted_at, deleted_by
                 FROM identity.contractor_invitation
                 WHERE token_hash = {tokenHash} AND deleted_at IS NULL
                 FOR UPDATE
                 """)
            .AsTracking()
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<ContractorInvitation?> LockByIdAsync(Guid invitationId, CancellationToken cancellationToken) =>
        await db.ContractorInvitations
            .FromSql(
                $"""
                 SELECT id, contract_id, letter_reference, letter_reference_normalized, display_name,
                        keycloak_subject_id, token_hash, status, contract_ends_at, expires_at,
                        grace_days_applied, accepted_at, revoked_at, revoked_by, user_account_id,
                        business_code, created_at, created_by, deleted_at, deleted_by
                 FROM identity.contractor_invitation
                 WHERE id = {invitationId} AND deleted_at IS NULL
                 FOR UPDATE
                 """)
            .AsTracking()
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<Guid?> TryReadInvitationIdAfterLockAsync(
        byte[] tokenHash,
        CancellationToken cancellationToken)
    {
        return await db.ContractorInvitations
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(row => row.TokenHash == tokenHash && row.DeletedAt == null)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(cancellationToken);
    }

    private static bool ValidateAcceptedAccount(UserAccount account, ContractorInvitation invitation)
    {
        if (account.IsDeleted
            || account.Status != AccountStatus.Active
            || account.Kind != AccountKind.Human)
        {
            return false;
        }

        if (account.Assignments.Count != 1)
        {
            return false;
        }

        var assignment = account.Assignments[0];
        if (assignment.RoleCode != WellKnownRoleCodes.ContractorUser
            || assignment.ScopeKind != ScopeKind.Contract
            || assignment.ScopeIds.Count != 1
            || assignment.ScopeIds[0] != invitation.ContractId)
        {
            return false;
        }

        return account.CanAccessDetailedData(ScopeKind.Contract, invitation.ContractId);
    }

    private static bool TryMapIssueDuplicate(Exception exception, out Error duplicate)
    {
        if (IsUniqueViolation(exception, "ux_contractor_invitation_letter")
            || IsUniqueViolation(exception, "ux_contractor_invitation_business_code"))
        {
            duplicate = IdentityErrors.InvitationLetterDuplicate();
            return true;
        }

        if (IsUniqueViolation(exception, "ux_contractor_invitation_pending_subject"))
        {
            duplicate = IdentityErrors.InvitationPendingDuplicate();
            return true;
        }

        duplicate = default;
        return false;
    }

    private static bool IsUserAccountUniqueViolation(Exception exception) =>
        IsUniqueViolation(exception, "IX_user_account_keycloak_subject_id")
        || IsUniqueViolation(exception, "IX_user_account_business_code");

    private static bool IsUniqueViolation(Exception exception, string constraintName)
    {
        foreach (var postgres in EnumeratePostgresExceptions(exception))
        {
            if (postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && string.Equals(postgres.ConstraintName, constraintName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<PostgresException> EnumeratePostgresExceptions(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                yield return postgres;
            }
        }
    }

    private void LogFailure(Guid invitationId, string errorCode) =>
        logger.LogWarning(
            "Contractor invitation store commit failed. InvitationId={InvitationId} ErrorCode={ErrorCode}",
            invitationId,
            errorCode);
}
