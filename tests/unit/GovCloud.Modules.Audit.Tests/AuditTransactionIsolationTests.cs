using System.Data;
using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditTransactionIsolationTests
{
    [Theory]
    [InlineData(IsolationLevel.RepeatableRead)]
    [InlineData(IsolationLevel.Serializable)]
    [InlineData(IsolationLevel.Snapshot)]
    [InlineData(IsolationLevel.ReadUncommitted)]
    [InlineData(IsolationLevel.Unspecified)]
    [InlineData(IsolationLevel.Chaos)]
    public async Task Unsupported_isolation_is_rejected_before_accessing_the_connection(IsolationLevel isolation)
    {
        var occurredAt = Instant.FromUtc(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));
        var body = AuditEventBody.Create(new AuditEventDraft(
            Guid.NewGuid(), "auditor", "record.update", "lab.note", Guid.NewGuid(), null,
            "normal", null, "isolation-test", [], occurredAt), occurredAt).Value;
        var store = new NpgsqlAuditEventStore("Host=localhost;Database=unused");
        using var transaction = new ConnectionMustNotBeReadTransaction(isolation);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AppendAsync(body, transaction, CancellationToken.None));

        Assert.Contains("ReadCommitted", error.Message, StringComparison.Ordinal);
    }

    private sealed class ConnectionMustNotBeReadTransaction(IsolationLevel isolation) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => isolation;

        protected override DbConnection DbConnection =>
            throw new InvalidOperationException("Connection was accessed before isolation validation.");

        public override void Commit() => throw new InvalidOperationException("Caller transaction was committed.");

        public override void Rollback() => throw new InvalidOperationException("Caller transaction was rolled back.");
    }
}
