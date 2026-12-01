using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests.Lab;

public sealed class LabDbContext : GovCloudDbContext
{
    public LabDbContext(DbContextOptions<LabDbContext> options)
        : base(options, "lab")
    {
    }

    public DbSet<LabNote> Notes => Set<LabNote>();

    public DbSet<LabProjectRow> ProjectRows => Set<LabProjectRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<LabNote>();
        modelBuilder.Entity<LabProjectRow>(entity =>
        {
            entity.HasIndex(row => row.SubprojectId);
            entity.Ignore(row => row.Classification);
            entity.Property(row => row.ClassificationCode)
                .IsRequired()
                .HasDefaultValue(DataClassification.NormalCode);
            entity.ToTable(table => table.HasCheckConstraint(
                "ck_lab_project_row_classification_code",
                "classification_code IN ('normal', 'internal', 'confidential')"));
        });
        ApplyGovCloudConventions(modelBuilder);
    }
}
