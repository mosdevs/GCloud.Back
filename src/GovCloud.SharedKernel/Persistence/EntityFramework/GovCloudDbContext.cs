using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.SharedKernel.Persistence.EntityFramework;

public abstract class GovCloudDbContext : DbContext
{
    protected GovCloudDbContext(DbContextOptions options, string schema)
        : base(options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        Schema = schema;
        ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
    }

    public string Schema { get; }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Instant>().HaveConversion<InstantValueConverter>();
        configurationBuilder.Properties<Instant?>().HaveConversion<InstantValueConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
    }

    protected void ApplyGovCloudConventions(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyGovCloudConventions();
}
