using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Domain;
using GovCloud.Modules.Audit.Infrastructure.Siem;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging.Abstractions;

namespace GovCloud.Modules.Audit.Tests;

public sealed class SiemExportProcessorTests
{
    private static readonly Instant Now = Instant.FromUtc(new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc));

    [Fact]
    public async Task Sink_failure_increments_the_attempt_and_keeps_the_queued_event()
    {
        var claim = Claim();
        var queue = new FakeQueue([claim]);
        var keptEventIds = new List<Guid> { claim.EventId };
        var processor = Processor(queue, new ThrowingSink(new IOException("disk full")));

        var result = await processor.ExportDueAsync(CancellationToken.None);

        Assert.Equal(0, result.Exported);
        Assert.Equal(1, result.Failed);
        Assert.Empty(queue.Exported);
        Assert.Equal(claim.EventId, queue.Failures[0].EventId);
        Assert.Equal(1, queue.Failures[0].Attempt);
        Assert.Equal("disk full", queue.Failures[0].Error);
        Assert.Equal(new Instant(Now.UtcDateTimeOffset.Add(SiemExportBackoff.ForAttempt(1))), queue.Failures[0].NextAttemptAt);
        Assert.Equal([claim.EventId], keptEventIds);
        Assert.Equal(2, SiemExportBackoff.ForAttempt(1).TotalSeconds);
        Assert.Equal(300, SiemExportBackoff.ForAttempt(40).TotalSeconds);
    }

    [Fact]
    public async Task Successful_export_marks_the_row_exported()
    {
        var claim = Claim();
        var queue = new FakeQueue([claim]);
        var processor = Processor(queue, new NoOpSiemExportSink());

        var result = await processor.ExportDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Exported);
        Assert.Equal(0, result.Failed);
        Assert.Equal([claim.EventId], queue.Exported);
        Assert.Empty(queue.Failures);
    }

    [Fact]
    public async Task Cancellation_is_not_stored_as_a_retry()
    {
        var queue = new FakeQueue([Claim()]);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var processor = Processor(queue, new ThrowingSink(new OperationCanceledException()));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processor.ExportDueAsync(cancellation.Token));

        Assert.Empty(queue.Exported);
        Assert.Empty(queue.Failures);
    }

    private static SiemExportProcessor Processor(FakeQueue queue, ISiemExportSink sink) =>
        new(queue, sink, new FixedClock(Now), NullLogger<SiemExportProcessor>.Instance);

    private static SiemExportClaim Claim()
    {
        var occurredAt = Now;
        var payload = new SiemExportPayload(
            Guid.Parse("019a0721-0000-7000-8000-000000000001"),
            AuditEventTime.Format(occurredAt),
            1,
            Guid.Parse("019a0721-0000-7000-8000-0000000000aa"),
            "record.update",
            "lab.note",
            null,
            null,
            AuditHash.GenesisHex,
            new string('b', 64),
            "trace-siem");
        return new SiemExportClaim(payload, occurredAt, 0);
    }

    private sealed class ThrowingSink(Exception exception) : ISiemExportSink
    {
        public Task ExportAsync(SiemExportPayload payload, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw exception;
        }
    }

    private sealed class FakeQueue(IReadOnlyList<SiemExportClaim> due) : ISiemExportQueue
    {
        public List<Guid> Exported { get; } = [];

        public List<(Guid EventId, int Attempt, Instant NextAttemptAt, string Error)> Failures { get; } = [];

        public Task<IReadOnlyList<SiemExportClaim>> ClaimDueAsync(
            int batchSize,
            Instant utcNow,
            CancellationToken cancellationToken) =>
            Task.FromResult(due);

        public Task MarkExportedAsync(SiemExportClaim claim, Instant exportedAt, CancellationToken cancellationToken)
        {
            Exported.Add(claim.EventId);
            return Task.CompletedTask;
        }

        public Task RecordFailureAsync(
            SiemExportClaim claim,
            int attemptCount,
            Instant nextAttemptAt,
            string error,
            CancellationToken cancellationToken)
        {
            Failures.Add((claim.EventId, attemptCount, nextAttemptAt, error));
            return Task.CompletedTask;
        }
    }
}
