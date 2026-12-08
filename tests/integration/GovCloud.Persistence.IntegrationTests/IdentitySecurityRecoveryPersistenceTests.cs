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
public sealed class IdentitySecurityRecoveryPersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Duplicate_source_events_and_overlap_replay_produce_one_audit_record()
    {
        await fixture.ResetAuditChainAsync();
        var now = new SystemClock().UtcNow;
        var realm = "test-" + Guid.NewGuid().ToString("N");
        var inbox = Inbox(realm, now);
        var cursor = (await inbox.GetCursorAsync(now, CancellationToken.None))!;
        var item = Event(now);
        Assert.True(await inbox.CommitPageAsync(cursor, [item, item], CancellationToken.None));
        Assert.Equal(1, await CountInboxAsync(realm));
        Assert.Single(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
        Assert.False(await inbox.CommitPageAsync(cursor, [item], CancellationToken.None));
        var replay = (await inbox.GetCursorAsync(now, CancellationToken.None))!;
        Assert.True(await inbox.CommitPageAsync(replay, [item], CancellationToken.None));
        Assert.Equal(1, await CountInboxAsync(realm));
        Assert.Single(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
    }

    [Theory]
    [InlineData("LOGOUT", AuditActions.LogoutSuccess)]
    [InlineData("LOGOUT_ERROR", AuditActions.LogoutFailure)]
    public async Task Logout_outcome_is_preserved_and_replays_are_deduplicated(string type, string action)
    {
        await fixture.ResetAuditChainAsync();
        var now = new SystemClock().UtcNow;
        var realm = "logout-" + Guid.NewGuid().ToString("N");
        var inbox = Inbox(realm, now);
        var cursor = (await inbox.GetCursorAsync(now, CancellationToken.None))!;
        var item = Event(now) with { Type = type };
        Assert.True(await inbox.CommitPageAsync(cursor, [item, item], CancellationToken.None));
        var record = Assert.Single(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
        Assert.Equal(action, record.Body.Action);
        Assert.Contains(item.OccurredAt.ToString(), record.Body.ChangeSummaryJson, StringComparison.Ordinal);
        Assert.Equal(1, await CountInboxAsync(realm));
    }

    [Fact]
    public async Task Audit_failure_rolls_back_inbox_and_checkpoint_then_retry_imports_once()
    {
        await fixture.ResetAuditChainAsync();
        var now = new SystemClock().UtcNow;
        var realm = "test-" + Guid.NewGuid().ToString("N");
        var audit = new ToggleAudit(new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new FixedClock(now))) { Fail = true };
        var inbox = new NpgsqlKeycloakSecurityEventInbox(fixture.AppConnectionString, realm, audit);
        var cursor = (await inbox.GetCursorAsync(now, CancellationToken.None))!;
        var item = Event(now);
        await Assert.ThrowsAsync<InvalidOperationException>(() => inbox.CommitPageAsync(cursor, [item], CancellationToken.None));
        Assert.Equal(0, await CountInboxAsync(realm));
        Assert.Equal(cursor, await inbox.GetCursorAsync(now, CancellationToken.None));
        Assert.Empty(await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync());
        audit.Fail = false;
        Assert.True(await inbox.CommitPageAsync(cursor, [item], CancellationToken.None));
        Assert.Equal(1, await CountInboxAsync(realm));
    }

    [Fact]
    public async Task Revocation_enqueue_is_atomic_and_leased_work_survives_retry()
    {
        var now = new SystemClock().UtcNow;
        var account = UserAccount.Register(new FixedClock(now), Guid.NewGuid(), "retry-" + Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "بازیابی ابطال نشست").Value;
        await using (var context = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql(fixture.AppConnectionString).Options))
        {
            context.UserAccounts.Add(account);
            await context.SaveChangesAsync();
        }

        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using (var rollback = await connection.BeginTransactionAsync())
        {
            await NpgsqlKeycloakRevocationQueue.EnqueueAsync(rollback, account.Id, account.KeycloakSubjectId, CancellationToken.None);
            await rollback.RollbackAsync();
        }

        Assert.Equal(0L, await CountRevocationAsync(account.Id));
        await using (var commit = await connection.BeginTransactionAsync())
        {
            await NpgsqlKeycloakRevocationQueue.EnqueueAsync(commit, account.Id, account.KeycloakSubjectId, CancellationToken.None);
            await commit.CommitAsync();
        }

        var queue = new NpgsqlKeycloakRevocationQueue(fixture.AppConnectionString);
        var due = new Instant(now.UtcDateTimeOffset.AddSeconds(5));
        var job = Assert.Single(await queue.ClaimDueAsync(due, CancellationToken.None), item => item.UserAccountId == account.Id);
        Assert.DoesNotContain(await queue.ClaimDueAsync(due, CancellationToken.None), item => item.UserAccountId == account.Id);
        await queue.RetryAsync(job, new Instant(due.UtcDateTimeOffset.AddMinutes(1)), CancellationToken.None);
        Assert.DoesNotContain(await queue.ClaimDueAsync(due, CancellationToken.None), item => item.UserAccountId == account.Id);
        var retry = Assert.Single(await queue.ClaimDueAsync(new Instant(due.UtcDateTimeOffset.AddMinutes(2)), CancellationToken.None), item => item.UserAccountId == account.Id);
        Assert.Equal(2, retry.AttemptCount);
        await queue.CompleteAsync(retry, CancellationToken.None);
        Assert.DoesNotContain(await queue.ClaimDueAsync(new Instant(due.UtcDateTimeOffset.AddHours(1)), CancellationToken.None), item => item.UserAccountId == account.Id);
    }

    private NpgsqlKeycloakSecurityEventInbox Inbox(string realm, Instant now) =>
        new(fixture.AppConnectionString, realm, new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), new FixedClock(now)));

    private static KeycloakSecurityEvent Event(Instant now) =>
        new(Guid.NewGuid().ToString("D"), "LOGIN_ERROR", new Instant(now.UtcDateTimeOffset.AddMinutes(-1)), null, "203.0.113.9");

    private async Task<long> CountInboxAsync(string realm)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM identity.keycloak_event_inbox WHERE realm = @realm", connection);
        command.Parameters.AddWithValue("realm", realm);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountRevocationAsync(Guid accountId)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM identity.keycloak_revocation WHERE user_account_id = @id", connection);
        command.Parameters.AddWithValue("id", accountId);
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
