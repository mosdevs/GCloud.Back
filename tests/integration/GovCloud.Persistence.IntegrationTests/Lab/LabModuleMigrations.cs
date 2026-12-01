using GovCloud.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests.Lab;

public sealed class LabModuleMigrations : IModuleMigrations
{
    public string Schema => "lab";

    public IReadOnlyList<string> DependsOn { get; } = [];

    public async Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        var options = new DbContextOptionsBuilder<LabDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(LabModuleMigrations).Assembly.GetName().Name))
            .Options;

        await using var context = new LabDbContext(options);
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () => await context.Database.MigrateAsync(cancellationToken));
    }
}
