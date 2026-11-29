using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

public interface ISiemExportQueue
{
    Task<IReadOnlyList<SiemExportClaim>> ClaimDueAsync(
        int batchSize,
        Instant utcNow,
        CancellationToken cancellationToken);

    Task MarkExportedAsync(
        SiemExportClaim claim,
        Instant exportedAt,
        CancellationToken cancellationToken);

    Task RecordFailureAsync(
        SiemExportClaim claim,
        int attemptCount,
        Instant nextAttemptAt,
        string error,
        CancellationToken cancellationToken);
}
