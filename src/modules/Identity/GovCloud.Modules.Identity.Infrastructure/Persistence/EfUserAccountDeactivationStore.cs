using System.Data;
using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class EfUserAccountDeactivationStore(
    IdentityDbContext db,
    IAuditOutcomeRecorder audit,
    ILogger<EfUserAccountDeactivationStore> logger) : IUserAccountDeactivationStore
{
    private const string OutboxSchema = "identity";

    public Task<UserAccount?> FindTrackedAsync(Guid userAccountId, CancellationToken cancellationToken) =>
        db.UserAccounts
            .AsTracking()
            .IncludeDeleted()
            .Include(account => account.Assignments)
            .SingleOrDefaultAsync(account => account.Id == userAccountId, cancellationToken);

    public async Task<Result> CommitDisableAsync(
        UserAccount account,
        OutboxMessage message,
        AuditEventDraft accessChangeAudit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(accessChangeAudit);

        if (!string.Equals(message.Type, AccountDeactivationEventTypes.Deactivated, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Deactivation outbox type is not identity.user.deactivated.");
        }

        if (db.Entry(account).State == EntityState.Detached)
        {
            throw new InvalidOperationException("Deactivation requires a tracked user account from this store.");
        }

        if (account.Status != AccountStatus.Disabled)
        {
            throw new InvalidOperationException("CommitDisableAsync requires Disable() to have succeeded.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);
        var completed = false;

        try
        {
            var locked = await LockRowAsync(transaction.GetDbTransaction(), account.Id, cancellationToken);
            if (!locked.Found)
            {
                await transaction.RollbackAsync(cancellationToken);
                completed = true;
                return Result.Failure(IdentityErrors.AccountNotFound());
            }

            if (locked.Deleted)
            {
                await transaction.RollbackAsync(cancellationToken);
                completed = true;
                LogReject(account.Id, CommonErrors.AlreadyDeletedCode);
                return Result.Failure(CommonErrors.AlreadyDeleted());
            }

            if (locked.Status is not (nameof(AccountStatus.Active) or nameof(AccountStatus.Suspended)))
            {
                await transaction.RollbackAsync(cancellationToken);
                completed = true;
                LogReject(account.Id, IdentityErrors.AccountDisabledCode);
                return Result.Failure(IdentityErrors.AccountDisabled());
            }

            await db.SaveChangesAsync(cancellationToken);
            await NpgsqlKeycloakRevocationQueue.EnqueueAsync(
                transaction.GetDbTransaction(), account.Id, account.KeycloakSubjectId, cancellationToken);
            await OutboxWriter.InsertAsync(
                transaction.GetDbTransaction(),
                OutboxSchema,
                message,
                cancellationToken);
            var audited = await audit.AccessChangeAsync(
                accessChangeAudit,
                transaction.GetDbTransaction(),
                cancellationToken);
            if (audited.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                completed = true;
                return Result.Failure(audited.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            completed = true;
            return Result.Success();
        }
        catch (Exception)
        {
            if (!completed)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            throw;
        }
    }

    private static async Task<LockedAccountRow> LockRowAsync(
        DbTransaction transaction,
        Guid userAccountId,
        CancellationToken cancellationToken)
    {
        var connection = transaction.Connection
            ?? throw new InvalidOperationException("Deactivation lock requires an open transaction connection.");

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT status, deleted_at
            FROM identity.user_account
            WHERE id = @id
            FOR UPDATE
            """;

        var parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = userAccountId;
        command.Parameters.Add(parameter);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new LockedAccountRow(false, null, false);
        }

        var status = reader.GetString(0);
        var deleted = !await reader.IsDBNullAsync(1, cancellationToken);
        return new LockedAccountRow(true, status, deleted);
    }

    private void LogReject(Guid userAccountId, string errorCode) =>
        logger.LogWarning(
            "User account deactivation was rejected. UserAccountId={UserAccountId} ErrorCode={ErrorCode}",
            userAccountId,
            errorCode);

    public async Task CompleteSessionRevocationAsync(Guid userAccountId, CancellationToken cancellationToken) =>
        _ = await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE identity.keycloak_revocation SET completed_at = clock_timestamp() WHERE user_account_id = {userAccountId} AND completed_at IS NULL",
            cancellationToken);

    private readonly record struct LockedAccountRow(bool Found, string? Status, bool Deleted);
}
