namespace GovCloud.Modules.Audit.Application;

/// <summary>
/// Stage 7 SIEM gateway. The employer endpoint is stage 26.
/// A file sink is the allowed gateway until that endpoint is specified.
/// </summary>
public interface ISiemExportSink
{
    Task ExportAsync(SiemExportPayload payload, CancellationToken cancellationToken);
}
