using GovCloud.Modules.Audit.Application;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

/// <summary>
/// Used when <c>Integrations:Siem</c> is false.
/// The processor still marks the queue row exported so the retry queue drains.
/// This does not contact an employer SIEM and does not write a file. Stage 26 owns that endpoint.
/// </summary>
public sealed class NoOpSiemExportSink : ISiemExportSink
{
    public Task ExportAsync(SiemExportPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
