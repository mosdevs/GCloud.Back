using GovCloud.Modules.Audit.Application;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

public readonly record struct SiemExportBatchResult(int Exported, int Failed);

/// <summary>
/// Sends queued audit rows to the SIEM gateway after the local insert has committed.
/// A sink failure updates the retry queue and leaves <c>audit.events</c> unchanged.
/// </summary>
public sealed class SiemExportProcessor : BackgroundService
{
    public const int BatchSize = 50;

    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);

    private readonly ISiemExportQueue _queue;
    private readonly ISiemExportSink _sink;
    private readonly IClock _clock;
    private readonly ILogger<SiemExportProcessor> _logger;

    public SiemExportProcessor(
        ISiemExportQueue queue,
        ISiemExportSink sink,
        IClock clock,
        ILogger<SiemExportProcessor> logger)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
        _queue = queue;
        _sink = sink;
        _clock = clock;
        _logger = logger;
    }

    public async Task<SiemExportBatchResult> ExportDueAsync(CancellationToken cancellationToken)
    {
        var utcNow = _clock.UtcNow;
        var claims = await _queue.ClaimDueAsync(BatchSize, utcNow, cancellationToken);
        var exported = 0;
        var failed = 0;
        foreach (var claim in claims)
        {
            try
            {
                await _sink.ExportAsync(claim.Payload, cancellationToken);
                await _queue.MarkExportedAsync(claim, utcNow, cancellationToken);
                exported++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                var attemptCount = claim.AttemptCount == int.MaxValue
                    ? int.MaxValue
                    : claim.AttemptCount + 1;
                var nextAttemptAt = new Instant(utcNow.UtcDateTimeOffset.Add(SiemExportBackoff.ForAttempt(attemptCount)));
                await _queue.RecordFailureAsync(
                    claim,
                    attemptCount,
                    nextAttemptAt,
                    SiemExportErrors.Sanitize(exception),
                    cancellationToken);
                failed++;
                _logger.LogWarning(
                    "SIEM export failed for audit event {EventId} on attempt {AttemptCount}. The local audit row was kept.",
                    claim.EventId,
                    attemptCount);
            }
        }

        return new SiemExportBatchResult(exported, failed);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ExportDueAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    "SIEM export batch failed ({ExceptionType}). Committed audit events were not rolled back.",
                    exception.GetType().Name);
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
