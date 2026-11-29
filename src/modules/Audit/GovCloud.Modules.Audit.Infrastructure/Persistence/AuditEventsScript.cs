using System.Text;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

public static class AuditEventsScript
{
    public static string Text { get; } = Read();

    private static string Read()
    {
        var assembly = typeof(AuditEventsScript).Assembly;
        var name = Array.Find(
            assembly.GetManifestResourceNames(),
            candidate => candidate.EndsWith("001_audit_events.sql", StringComparison.Ordinal));
        if (name is null)
        {
            throw new InvalidOperationException("Embedded audit migration script was not found.");
        }

        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("Embedded audit migration script was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException("Audit migration script is empty.");
        }

        return text;
    }
}
