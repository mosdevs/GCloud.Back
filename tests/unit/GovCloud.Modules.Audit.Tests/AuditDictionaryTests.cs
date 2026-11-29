using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Audit.Tests;

public sealed class AuditDictionaryTests
{
    [Fact]
    public void Data_dictionary_describes_audit_events_in_persian()
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=govcloud;Username=govcloud_app")
            .Options;
        using var context = new AuditDbContext(options);
        var markdown = DataDictionaryWriter.WriteMarkdown(context);

        Assert.Contains("## audit.events", markdown, StringComparison.Ordinal);
        Assert.Contains("رویداد ممیزی افزودنی", markdown, StringComparison.Ordinal);
        Assert.Contains("درهم رکورد قبلی", markdown, StringComparison.Ordinal);
        Assert.Contains("درهم این رکورد", markdown, StringComparison.Ordinal);
        Assert.Contains("خلاصه تغییر", markdown, StringComparison.Ordinal);
        Assert.Contains("زمان رویداد", markdown, StringComparison.Ordinal);
        Assert.Contains("jsonb", markdown, StringComparison.Ordinal);
        Assert.Contains("bytea", markdown, StringComparison.Ordinal);

        var outputPath = Path.Combine(LocateRepoRoot(), "docs", "data-dictionary", "audit.md");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllText(outputPath, markdown);
    }

    [Fact]
    public void Migration_script_is_monthly_range_partitioned_and_does_not_grant_update()
    {
        var script = AuditEventsScript.Text;

        Assert.Contains("PARTITION BY RANGE (occurred_at)", script, StringComparison.Ordinal);
        Assert.Contains("2026-01-01 00:00:00+00", script, StringComparison.Ordinal);
        Assert.Contains("2029-01-01 00:00:00+00", script, StringComparison.Ordinal);
        Assert.Contains("2100-01-01 00:00:00+00", script, StringComparison.Ordinal);
        Assert.Contains(AuditAdvisoryLocks.PartitionClassId.ToString(), script, StringComparison.Ordinal);
        Assert.NotEqual(AuditAdvisoryLocks.ChainClassId, AuditAdvisoryLocks.PartitionClassId);
        Assert.Contains("audit.reject_mutation", script, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT SELECT, INSERT, UPDATE, DELETE", script, StringComparison.Ordinal);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GovCloud.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
