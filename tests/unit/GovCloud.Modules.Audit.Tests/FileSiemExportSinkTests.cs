using System.Text.Json;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Domain;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Audit.Infrastructure.Siem;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Audit.Tests;

public sealed class FileSiemExportSinkTests
{
    [Fact]
    public async Task Appends_one_ndjson_line_per_event_without_the_change_summary()
    {
        var directory = Path.Combine(Path.GetTempPath(), "govcloud-siem-" + Guid.NewGuid().ToString("N"));
        try
        {
            var sink = new FileSiemExportSink(directory);
            var first = Payload(new DateTime(2026, 12, 1, 3, 4, 5, DateTimeKind.Utc), "019a0722-0000-7000-8000-000000000001");
            var second = Payload(new DateTime(2026, 12, 1, 4, 0, 0, DateTimeKind.Utc), "019a0722-0000-7000-8000-000000000002");
            var nextDay = Payload(new DateTime(2026, 12, 2, 1, 0, 0, DateTimeKind.Utc), "019a0722-0000-7000-8000-000000000003");

            await sink.ExportAsync(first, CancellationToken.None);
            await sink.ExportAsync(second, CancellationToken.None);
            await sink.ExportAsync(nextDay, CancellationToken.None);

            var dayOne = await File.ReadAllLinesAsync(Path.Combine(directory, "audit-siem-2026-12-01.ndjson"));
            var dayTwo = await File.ReadAllLinesAsync(Path.Combine(directory, "audit-siem-2026-12-02.ndjson"));
            Assert.Equal(2, dayOne.Length);
            Assert.Single(dayTwo);
            Assert.Contains(first.EventId.ToString(), dayOne[0], StringComparison.Ordinal);
            Assert.Contains(first.RecordHashHex, dayOne[0], StringComparison.Ordinal);
            Assert.Contains("record.update", dayOne[0], StringComparison.Ordinal);
            Assert.DoesNotContain("change_summary", dayOne[0], StringComparison.Ordinal);
            Assert.DoesNotContain("password", dayOne[0], StringComparison.Ordinal);
            using var document = JsonDocument.Parse(dayOne[0]);
            Assert.Equal(first.Action, document.RootElement.GetProperty("action").GetString());
            Assert.Equal(first.PreviousHashHex, document.RootElement.GetProperty("previous_hash_hex").GetString());
            Assert.False(document.RootElement.TryGetProperty("change_summary", out _));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Queue_script_and_grant_do_not_open_update_on_audit_events()
    {
        var script = AuditEventsScript.SiemExportText;
        var grant = AuditModuleMigrations.SiemQueueUpdateGrantSql;

        Assert.Contains("CREATE TABLE IF NOT EXISTS audit.siem_export_queue", script, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT", script, StringComparison.Ordinal);
        Assert.DoesNotContain("UPDATE audit.events", script, StringComparison.Ordinal);
        Assert.Contains("GRANT UPDATE ON TABLE audit.siem_export_queue TO \"govcloud_app\"", grant, StringComparison.Ordinal);
        Assert.Contains("REVOKE UPDATE, DELETE, TRUNCATE ON TABLE audit.events FROM \"govcloud_app\"", grant, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT UPDATE ON TABLE audit.events", grant, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT UPDATE, DELETE", grant, StringComparison.Ordinal);
    }

    private static SiemExportPayload Payload(DateTime occurredAtUtc, string eventId)
    {
        var occurredAt = Instant.FromUtc(occurredAtUtc);
        return new SiemExportPayload(
            Guid.Parse(eventId),
            AuditEventTime.Format(occurredAt),
            1,
            Guid.Parse("019a0722-0000-7000-8000-0000000000aa"),
            "record.update",
            "lab.note",
            null,
            null,
            AuditHash.GenesisHex,
            new string('c', 64),
            "trace-file");
    }
}
