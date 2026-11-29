using System.Data;
using System.Data.Common;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditOutcomeRecorderTests
{
    private static readonly Instant Now = Instant.FromUtc(new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc));
    private static readonly Guid ActorId = Guid.Parse("019a0711-0000-7000-8000-000000000001");

    [Theory]
    [InlineData(nameof(IAuditOutcomeRecorder.ApproveAsync), AuditActions.Approve)]
    [InlineData(nameof(IAuditOutcomeRecorder.ReturnAsync), AuditActions.Return)]
    [InlineData(nameof(IAuditOutcomeRecorder.ChangeAsync), AuditActions.Change)]
    [InlineData(nameof(IAuditOutcomeRecorder.ExportAsync), AuditActions.Export)]
    [InlineData(nameof(IAuditOutcomeRecorder.AccessChangeAsync), AuditActions.AccessChange)]
    public async Task Recorder_forces_the_mandatory_action_and_passes_the_transaction(string method, string action)
    {
        var writer = new CapturingWriter();
        var recorder = new AuditOutcomeRecorder(writer);
        var draft = Draft("ignored.action");
        await using var transaction = new FakeTransaction();

        var result = method switch
        {
            nameof(IAuditOutcomeRecorder.ApproveAsync) => await recorder.ApproveAsync(draft, transaction),
            nameof(IAuditOutcomeRecorder.ReturnAsync) => await recorder.ReturnAsync(draft, transaction),
            nameof(IAuditOutcomeRecorder.ChangeAsync) => await recorder.ChangeAsync(draft, transaction),
            nameof(IAuditOutcomeRecorder.ExportAsync) => await recorder.ExportAsync(draft, transaction),
            nameof(IAuditOutcomeRecorder.AccessChangeAsync) => await recorder.AccessChangeAsync(draft, transaction),
            _ => throw new InvalidOperationException(method),
        };

        Assert.True(result.IsSuccess);
        Assert.Same(transaction, writer.Transaction);
        Assert.Equal(action, writer.Draft!.Action);
    }

    private static AuditEventDraft Draft(string action) =>
        new(
            ActorId,
            "auditor",
            action,
            "document",
            Guid.Parse("019a0711-0000-7000-8000-000000000002"),
            null,
            DataClassification.Normal.Code,
            null,
            "trace",
            [],
            Now);

    private sealed class CapturingWriter : IAuditEventWriter
    {
        public AuditEventDraft? Draft { get; private set; }

        public DbTransaction? Transaction { get; private set; }

        public Task<Result<AuditEventReceipt>> AppendAsync(
            AuditEventDraft draft,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Independent append must not be used.");

        public Task<Result<AuditEventReceipt>> AppendAsync(
            AuditEventDraft draft,
            DbTransaction transaction,
            CancellationToken cancellationToken = default)
        {
            Draft = draft;
            Transaction = transaction;
            return Task.FromResult(Result.Success(new AuditEventReceipt(
                Guid.Parse("019a0711-0000-7000-8000-0000000000aa"),
                Now,
                1,
                AuditHash.GenesisHex,
                new string('a', 64))));
        }
    }

    private sealed class FakeTransaction : DbTransaction
    {
        public override IsolationLevel IsolationLevel => IsolationLevel.ReadCommitted;

        protected override DbConnection? DbConnection => null;

        public override void Commit()
        {
        }

        public override void Rollback()
        {
        }
    }
}
