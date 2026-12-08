using System.Data.Common;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class SingleSessionRevocationPersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Exact_session_retry_survives_provider_and_audit_failure_without_revoking_other_sessions()
    {
        await fixture.ResetAuditChainAsync();
        var now = new SystemClock().UtcNow;
        var account = UserAccount.Register(new FixedClock(now), Guid.NewGuid(), "single-" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "نشست مجاز").Value;
        var writer = new ToggleAudit(new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new FixedClock(now)));
        await using (var db = Db())
        {
            db.UserAccounts.Add(account); await db.SaveChangesAsync();
            var store = new EfIdentityAccountStore(db, writer);
            await store.BeginMutationAsync(account.Id, default);
            Assert.True((await store.QueueSessionRevocationAsync(account, "target-session", Draft(account), default)).IsSuccess);
        }
        var provider = new Provider { Fail = true };
        await new NpgsqlSingleSessionRevocation(fixture.AppConnectionString, provider, writer, new FixedClock(new Instant(now.UtcDateTimeOffset.AddSeconds(1)))).ProcessDueAsync(default);
        Assert.Equal(0, provider.Revocations);
        Assert.False(await CompletedAsync(account.Id));
        provider.Fail = false; writer.Fail = true;
        await new NpgsqlSingleSessionRevocation(fixture.AppConnectionString, provider, writer, new FixedClock(new Instant(now.UtcDateTimeOffset.AddMinutes(2)))).ProcessDueAsync(default);
        Assert.Equal(1, provider.Revocations);
        Assert.Equal("other-session", Assert.Single(provider.Sessions).Id);
        Assert.False(await CompletedAsync(account.Id));
        writer.Fail = false;
        var resumed = new NpgsqlSingleSessionRevocation(fixture.AppConnectionString, provider, writer, new FixedClock(new Instant(now.UtcDateTimeOffset.AddMinutes(20))));
        await resumed.ProcessDueAsync(default);
        await resumed.ProcessDueAsync(default);
        Assert.True(await CompletedAsync(account.Id));
        Assert.Equal(1, provider.Revocations);
        var audit = await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync();
        Assert.Equal(2, audit.Count);
        Assert.Equal("auth.session.revoke", audit.Last().Body.Action);
        Assert.DoesNotContain("target-session", audit.Last().Body.ChangeSummaryJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Audit_failure_rolls_back_pending_job_and_role_mutation_lock_is_held_until_queue_commit()
    {
        await fixture.ResetAuditChainAsync();
        var account = UserAccount.Register(new SystemClock(), Guid.NewGuid(), "queue-" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "صف نشست").Value;
        var writer = new ToggleAudit(new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock())) { Fail = true };
        await using var db = Db(); db.UserAccounts.Add(account); await db.SaveChangesAsync();
        var store = new EfIdentityAccountStore(db, writer); await store.BeginMutationAsync(account.Id, default);
        await using var competitor = new NpgsqlConnection(fixture.AppConnectionString); await competitor.OpenAsync();
        await using (var transaction = await competitor.BeginTransactionAsync())
        await using (var attempt = new NpgsqlCommand("SELECT pg_try_advisory_xact_lock(hashtextextended(@id,814))", competitor, transaction))
        { attempt.Parameters.AddWithValue("id", account.Id.ToString()); Assert.False((bool)(await attempt.ExecuteScalarAsync())!); }
        Assert.True((await store.QueueSessionRevocationAsync(account, "target-session", Draft(account), default)).IsFailure);
        await using var count = new NpgsqlCommand("SELECT COUNT(*) FROM identity.single_session_revocation WHERE user_account_id=@id", competitor); count.Parameters.AddWithValue("id", account.Id);
        Assert.Equal(0L, await count.ExecuteScalarAsync());
    }
    [Fact]
    public async Task Reenqueued_request_invalidates_old_worker_lease_and_preserves_latest_actor()
    {
        await fixture.ResetAuditChainAsync();
        var now = new SystemClock().UtcNow;
        var account = UserAccount.Register(new FixedClock(now), Guid.NewGuid(), "fence-" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "حصار نشست").Value;
        var writer = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new FixedClock(now));
        await using (var db = Db()) { db.UserAccounts.Add(account); await db.SaveChangesAsync(); Assert.True((await new EfIdentityAccountStore(db, writer).QueueSessionRevocationAsync(account, "target-session", Draft(account), default)).IsSuccess); }
        var provider = new Provider { Pause = true };
        var processing = new NpgsqlSingleSessionRevocation(fixture.AppConnectionString, provider, writer, new FixedClock(new Instant(now.UtcDateTimeOffset.AddMinutes(1)))).ProcessDueAsync(default);
        await provider.Started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var latestActor = Guid.NewGuid();
        await using (var db = Db()) Assert.True((await new EfIdentityAccountStore(db, writer).QueueSessionRevocationAsync(account, "target-session", Draft(account) with { ActorId = latestActor }, default)).IsSuccess);
        provider.Continue.TrySetResult(); await processing;
        Assert.False(await CompletedAsync(account.Id));
        Assert.Equal(2, (await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync()).Count);
        await new NpgsqlSingleSessionRevocation(fixture.AppConnectionString, provider, writer, new FixedClock(new Instant(now.UtcDateTimeOffset.AddMinutes(2)))).ProcessDueAsync(default);
        var records = await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync();
        Assert.Equal(3, records.Count); Assert.Equal(latestActor, records.Last().Body.ActorId);
        Assert.Contains("already_absent", records.Last().Body.ChangeSummaryJson, StringComparison.Ordinal);
        Assert.Equal(1, provider.Revocations);
    }

    [Fact]
    public async Task Exhausted_attempt_counter_remains_pending_instead_of_reusing_a_lease_fence()
    {
        await fixture.ResetAuditChainAsync();
        var account = UserAccount.Register(new SystemClock(), Guid.NewGuid(), "limit-" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "سقف تلاش").Value;
        var writer = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new SystemClock());
        await using (var db = Db()) { db.UserAccounts.Add(account); await db.SaveChangesAsync(); Assert.True((await new EfIdentityAccountStore(db, writer).QueueSessionRevocationAsync(account, "target-session", Draft(account), default)).IsSuccess); }
        await using (var connection = new NpgsqlConnection(fixture.AppConnectionString))
        { await connection.OpenAsync(); await using var command = new NpgsqlCommand("UPDATE identity.single_session_revocation SET attempt_count=2147483647 WHERE user_account_id=@id", connection); command.Parameters.AddWithValue("id", account.Id); await command.ExecuteNonQueryAsync(); }
        var provider = new Provider(); await new NpgsqlSingleSessionRevocation(fixture.AppConnectionString, provider, writer, new FixedClock(new Instant(DateTimeOffset.UtcNow.AddMinutes(1)))).ProcessDueAsync(default);
        Assert.False(await CompletedAsync(account.Id)); Assert.Equal(0, provider.Revocations);
    }
    private IdentityDbContext Db() => new(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql(fixture.AppConnectionString).Options);
    private static AuditEventDraft Draft(UserAccount account) => new(account.Id, "unspecified", "auth.session.revoke.requested", "identity.user_account", account.Id, null, "internal", null, null, [AuditChangeField.Value("outcome", null, "pending")]);
    private async Task<bool> CompletedAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT completed_at IS NOT NULL FROM identity.single_session_revocation WHERE user_account_id=@id", connection); command.Parameters.AddWithValue("id", id);
        return (bool)(await command.ExecuteScalarAsync())!;
    }
    private sealed class Provider : IIdentityProviderAccounts
    {
        public bool IsAvailable => true; public bool Fail { get; set; }
        public int Revocations { get; private set; }
        public bool Pause { get; init; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously); public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<ProviderSession> Sessions { get; } = [new("target-session", 1, 2), new("other-session", 1, 2)];
        public async Task<IReadOnlyList<ProviderSession>> SessionsAsync(string subject, CancellationToken cancellationToken) { if (Fail) throw new HttpRequestException("unavailable"); if (Pause) { Started.TrySetResult(); await Continue.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken); } return Sessions.ToArray(); }
        public Task RevokeSessionAsync(string subject, string sessionId, CancellationToken cancellationToken) { Assert.Equal("target-session", sessionId); Sessions.RemoveAll(s => s.Id == sessionId); Revocations++; return Task.CompletedTask; }
        public Task<string> CreateDisabledAsync(string username, string email, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task EnableAndRevokeAsync(string subject, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SendRecoveryAsync(string subject, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
    private sealed class ToggleAudit(IAuditEventWriter inner) : IAuditEventWriter
    {
        public bool Fail { get; set; }
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) => Fail ? Task.FromResult(Result.Failure<AuditEventReceipt>(new Error("audit.test_failure", "آزمون خطای ممیزی"))) : inner.AppendAsync(draft, transaction, cancellationToken);
    }
}
