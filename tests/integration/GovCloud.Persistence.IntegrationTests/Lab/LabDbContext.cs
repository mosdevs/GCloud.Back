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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<LabNote>();
        ApplyGovCloudConventions(modelBuilder);
    }
}