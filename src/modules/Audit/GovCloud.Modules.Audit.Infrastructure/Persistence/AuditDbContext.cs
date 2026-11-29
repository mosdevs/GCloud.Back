using GovCloud.SharedKernel.Persistence.EntityFramework;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

public sealed class AuditDbContext : GovCloudDbContext
{
    public AuditDbContext(DbContextOptions<AuditDbContext> options)
        : base(options, "audit")
    {
    }

    public DbSet<AuditEventRow> Events => Set<AuditEventRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<AuditEventRow>();
        ApplyGovCloudConventions(modelBuilder);

        var entity = modelBuilder.Entity<AuditEventRow>();
        entity.ToTable("events", Schema);
        entity.HasKey(row => new { row.Id, row.OccurredAt });
        entity.Property(row => row.Id).ValueGeneratedNever();
        entity.Property(row => row.ChainSequence).ValueGeneratedNever();
        entity.Property(row => row.ChangeSummary).HasColumnType("jsonb");
        entity.Property(row => row.PreviousHash).HasColumnType("bytea");
        entity.Property(row => row.RecordHash).HasColumnType("bytea");
    }
}
