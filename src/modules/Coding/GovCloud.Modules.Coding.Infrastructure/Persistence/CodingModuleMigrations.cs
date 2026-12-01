using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

public sealed class CodingModuleMigrations : IModuleMigrations
{
    public string Schema => "coding";

    public IReadOnlyList<string> DependsOn { get; } = ["identity", "audit"];

    public async Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var options = new DbContextOptionsBuilder<CodingDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(CodingModuleMigrations).Assembly.GetName().Name))
            .Options;

        await using var context = new CodingDbContext(options);
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await context.Database.MigrateAsync(cancellationToken);
            await WbsLevelSeeder.EnsureDefaultsAsync(context, new SystemClock(), cancellationToken);
        });
    }
}
