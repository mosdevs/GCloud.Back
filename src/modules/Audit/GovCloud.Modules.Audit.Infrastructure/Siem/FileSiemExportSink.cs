using System.Globalization;
using System.Text;
using GovCloud.Modules.Audit.Application;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

/// <summary>
/// Stage 7 SIEM gateway: one NDJSON line per audit event under the configured directory.
/// The employer SIEM endpoint is deferred to stage 26.
/// </summary>
public sealed class FileSiemExportSink : ISiemExportSink
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _directory;

    public FileSiemExportSink(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var trimmed = directory.Trim();
        if (!Path.IsPathRooted(trimmed))
        {
            throw new ArgumentException("SIEM directory must be an absolute path.", nameof(directory));
        }

        _directory = trimmed;
    }

    public async Task ExportAsync(SiemExportPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var line = SiemExportJson.Serialize(payload) + "\n";
        var path = Path.Combine(_directory, DayFileName(payload.OccurredAt));
        var bytes = Utf8.GetBytes(line);

        await Gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_directory);
            await using var stream = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read,
                bufferSize: 4096,
                FileOptions.Asynchronous);
            await stream.WriteAsync(bytes, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static string DayFileName(string occurredAt)
    {
        if (occurredAt.Length < 10
            || !DateOnly.TryParseExact(
                occurredAt[..10],
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var day))
        {
            throw new InvalidOperationException("SIEM payload occurred_at is not a UTC timestamp.");
        }

        return FormattableString.Invariant($"audit-siem-{day:yyyy-MM-dd}.ndjson");
    }
}
