using System.Text;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

public static class AuditEventsScript
{
    public static string Text { get; } = Read("001_audit_events.sql");

    public static string SiemExportText { get; } = Read("002_audit_siem_export.sql");

    private static string Read(string suffix)
    {
        var assembly = typeof(AuditEventsScript).Assembly;
        var name = Array.Find(
            assembly.GetManifestResourceNames(),
            candidate => candidate.EndsWith(suffix, StringComparison.Ordinal));
        if (name is null)
        {
            throw new InvalidOperationException($"Embedded audit migration script '{suffix}' was not found.");
        }

        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded audit migration script '{suffix}' was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException($"Audit migration script '{suffix}' is empty.");
        }

        return text;
    }
}
