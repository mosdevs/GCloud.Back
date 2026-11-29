using GovCloud.Modules.Audit.Application;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

public sealed class SiemExportClaim
{
    public SiemExportClaim(SiemExportPayload payload, Instant occurredAt, int attemptCount)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (attemptCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptCount));
        }

        Payload = payload;
        OccurredAt = occurredAt;
        AttemptCount = attemptCount;
    }

    public SiemExportPayload Payload { get; }

    public Instant OccurredAt { get; }

    public int AttemptCount { get; }

    public Guid EventId => Payload.EventId;
}
