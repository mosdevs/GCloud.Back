using System.Data.Common;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class IdentityAccountLifecyclePersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Reactivation_invalidates_claimed_logout_and_worker_lease_serializes_new_sessions()
    {
        await fixture.ResetAuditChainAsync();
        var account = NewAccount();
        var writer = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock());
        await using (var db = Db())
        {
            db.UserAccounts.Add(account);
            await db.SaveChangesAsync();
            _ = account.Suspend();
            Assert.True((await new EfIdentityAccountStore(db, writer).SaveAsync(account, false, true, Draft(account), default)).IsSuccess);
        }
        var queue = new NpgsqlKeycloakRevocationQueue(fixture.AppConnectionString);
        var future = new Instant(new SystemClock().UtcNow.UtcDateTimeOffset.AddSeconds(5));
        var stale = Assert.Single(await queue.ClaimDueAsync(future, default), j => j.UserAccountId == account.Id);
        await using (var db = Db())
        {
            var store = new EfIdentityAccountStore(db, writer);
            await store.BeginMutationAsync(account.Id, default);
            var tracked = (await store.FindAsync(account.Id, default))!;
            _ = tracked.Reactivate();
            Assert.True((await store.SaveAsync(tracked, false, false, Draft(tracked), default)).IsSuccess);
        }
        Assert.Null(await queue.AcquireLeaseAsync(stale, default));
        await using (var db = Db())
        {
            var store = new EfIdentityAccountStore(db, writer);
            var tracked = (await store.FindAsync(account.Id, default))!;
            _ = tracked.Suspend();
            Assert.True((await store.SaveAsync(tracked, false, true, Draft(tracked), default)).IsSuccess);
        }
        var current = Assert.Single(await queue.ClaimDueAsync(future, default), j => j.UserAccountId == account.Id);
        Assert.True(current.AttemptCount > stale.AttemptCount);
        Assert.Null(await queue.AcquireLeaseAsync(stale, default));
        await using (var workerLease = await queue.AcquireLeaseAsync(current, default))
        {
            Assert.NotNull(workerLease);
            await using var competing = new NpgsqlConnection(fixture.AppConnectionString);
            await competing.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(hashtextextended(@id, 814))", competing);
            command.Parameters.AddWithValue("id", account.Id.ToString());
            Assert.False((bool)(await command.ExecuteScalarAsync())!);
            await queue.CompleteAsync(current, default);
        }
        await using (var db = Db())
        {
            var store = new EfIdentityAccountStore(db, writer);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await store.BeginMutationAsync(account.Id, timeout.Token);
            var tracked = (await store.FindAsync(account.Id, default))!;
            _ = tracked.Reactivate();
            Assert.True((await store.SaveAsync(tracked, false, false, Draft(tracked), default)).IsSuccess);
        }
        Assert.Null(await queue.AcquireLeaseAsync(current, default));
    }

    [Fact]
    public async Task Suspend_status_audit_and_revocation_queue_commit_together_and_audit_failure_rolls_back()
    {
        await fixture.ResetAuditChainAsync();
        var account = NewAccount();
        await using (var setup = Db()) { setup.UserAccounts.Add(account); await setup.SaveChangesAsync(); }
        var writer = new ToggleAudit(new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock())) { Fail = true };
        await using (var failedDb = Db())
        {
            var store = new EfIdentityAccountStore(failedDb, writer);
            var tracked = (await store.FindAsync(account.Id, default))!;
            Assert.True(tracked.Suspend().IsSuccess);
            Assert.True((await store.SaveAsync(tracked, false, true, Draft(tracked), default)).IsFailure);
        }
        await using (var verify = Db()) Assert.Equal(AccountStatus.Active, (await verify.UserAccounts.SingleAsync(a => a.Id == account.Id)).Status);
        Assert.Equal(0L, await QueueCountAsync(account.Id));
        Assert.Empty(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
        writer.Fail = false;
        await using (var goodDb = Db())
        {
            var store = new EfIdentityAccountStore(goodDb, writer);
            var tracked = (await store.FindAsync(account.Id, default))!;
            _ = tracked.Suspend();
            Assert.True((await store.SaveAsync(tracked, false, true, Draft(tracked), default)).IsSuccess);
        }
        await using (var verify = Db()) Assert.Equal(AccountStatus.Suspended, (await verify.UserAccounts.SingleAsync(a => a.Id == account.Id)).Status);
        Assert.Equal(1L, await QueueCountAsync(account.Id));
        Assert.Single(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
    }

    [Fact]
    public async Task Concurrent_profile_edit_rejects_lost_update_and_preserves_first_committed_value()
    {
        await fixture.ResetAuditChainAsync();
        var account = NewAccount();
        await using (var setup = Db()) { setup.UserAccounts.Add(account); await setup.SaveChangesAsync(); }
        var writer = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock());
        await using var first = Db();
        await using var second = Db();
        var firstStore = new EfIdentityAccountStore(first, writer);
        var secondStore = new EfIdentityAccountStore(second, writer);
        var a = (await firstStore.FindAsync(account.Id, default))!;
        var b = (await secondStore.FindAsync(account.Id, default))!;
        _ = a.UpdateDisplayName("نام مدیر اول");
        _ = b.UpdateDisplayName("نام مدیر دوم");
        Assert.True((await firstStore.SaveAsync(a, false, false, Draft(a), default)).IsSuccess);
        Assert.Equal("identity.account_revision_conflict", (await secondStore.SaveAsync(b, false, false, Draft(b), default)).Error.Code);
        await using var verify = Db();
        Assert.Equal("نام مدیر اول", (await verify.UserAccounts.SingleAsync(row => row.Id == account.Id)).DisplayName);
        Assert.Single(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
    }

    private IdentityDbContext Db() => new(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql(fixture.AppConnectionString).Options);
    private static UserAccount NewAccount() => UserAccount.Register(new SystemClock(), Guid.NewGuid(), "lifecycle-" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "مدیریت حساب").Value;
    private static AuditEventDraft Draft(UserAccount account) => new(account.CreatedBy, "system-administrator", AuditActions.AccessChange, "identity.user_account", account.Id, null, "internal", null, null, [AuditChangeField.Value("status", "Active", account.Status.ToString())]);
    private async Task<long> QueueCountAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM identity.keycloak_revocation WHERE user_account_id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync())!;
    }
    private sealed class ToggleAudit(IAuditEventWriter inner) : IAuditEventWriter
    {
        public bool Fail { get; set; }
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) =>
            Fail ? Task.FromResult(Result.Failure<AuditEventReceipt>(new Error("audit.test_failure", "آزمون خطای ممیزی"))) : inner.AppendAsync(draft, transaction, cancellationToken);
    }
}
