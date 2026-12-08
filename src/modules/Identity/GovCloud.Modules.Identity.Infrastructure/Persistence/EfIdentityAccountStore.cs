using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class EfIdentityAccountStore(IdentityDbContext db, IAuditEventWriter audit) : IIdentityAccountStore
{
    public async Task BeginMutationAsync(Guid id, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null) await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({id.ToString()}, 814))", cancellationToken);
    }

    public Task<UserAccount?> FindAsync(Guid id, CancellationToken cancellationToken) => db.UserAccounts.AsTracking()
        .Include(a => a.Assignments).SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RoleAssignmentView>> AdditionalAssignmentsAsync(Guid id, CancellationToken cancellationToken) =>
        (await db.AdditionalAccessGrants.AsNoTracking().Where(g => g.UserAccountId == id).ToListAsync(cancellationToken))
            .Select(UserAccountMapper.ToAssignmentView).ToArray();

    public async Task<IReadOnlyList<UserAccount>> ListCandidatesAsync(Guid actorId, int offset, int limit, CancellationToken cancellationToken) =>
        await db.UserAccounts.AsNoTracking().Where(a => a.CreatedBy == actorId || a.Id == actorId)
            .Include(a => a.Assignments).OrderBy(a => a.Id).Skip(offset).Take(limit).ToListAsync(cancellationToken);

    public async Task<Result> QueueSessionRevocationAsync(UserAccount account, string sessionId, AuditEventDraft draft, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.CurrentTransaction ?? await db.Database.BeginTransactionAsync(cancellationToken);
        await NpgsqlSingleSessionRevocation.EnqueueAsync(transaction.GetDbTransaction(), account.Id, account.KeycloakSubjectId, sessionId, draft.ActorId, draft.TraceId, cancellationToken);
        var receipt = await audit.AppendAsync(draft, transaction.GetDbTransaction(), cancellationToken);
        if (receipt.IsFailure) { await transaction.RollbackAsync(cancellationToken); return Result.Failure(receipt.Error); }
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> SaveAsync(UserAccount account, bool creating, bool revokeSessions, AuditEventDraft draft, CancellationToken cancellationToken)
    {
        await using var transaction = db.Database.CurrentTransaction ?? await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({account.Id.ToString()}, 814))", cancellationToken);
        try
        {
            if (creating) db.UserAccounts.Add(account);
            var reactivating = !creating && account.Status == AccountStatus.Active
                && db.Entry(account).Property(a => a.Status).OriginalValue != AccountStatus.Active;
            await db.SaveChangesAsync(cancellationToken);
            if (revokeSessions)
                await NpgsqlKeycloakRevocationQueue.EnqueueAsync(transaction.GetDbTransaction(), account.Id, account.KeycloakSubjectId, cancellationToken);
            else if (reactivating)
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.keycloak_revocation SET completed_at = clock_timestamp() WHERE user_account_id = {account.Id} AND completed_at IS NULL", cancellationToken);
            var appended = await audit.AppendAsync(draft, transaction.GetDbTransaction(), cancellationToken);
            if (appended.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return Result.Failure(appended.Error);
            }
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return Result.Failure(AccountLifecycleErrors.Conflict());
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return Result.Failure(AccountLifecycleErrors.Duplicate());
        }
    }
}
