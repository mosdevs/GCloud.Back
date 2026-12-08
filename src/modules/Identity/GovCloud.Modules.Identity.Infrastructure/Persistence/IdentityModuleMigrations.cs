using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityModuleMigrations : IModuleMigrations
{
    public string Schema => "identity";

    public IReadOnlyList<string> DependsOn { get; } = [];

    public async Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(IdentityModuleMigrations).Assembly.GetName().Name))
            .Options;

        await using var context = new IdentityDbContext(options);
        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await context.Database.MigrateAsync(cancellationToken);
            var clock = new SystemClock();
            await IdentityRoleSeeder.EnsureDefaultsAsync(context, clock, cancellationToken);
            await IdentityPermissionSeeder.EnsureDefaultsAsync(context, clock, cancellationToken);
            await IdentityPolicySeeder.EnsureDefaultsAsync(context, clock, cancellationToken);
        });
    }
}
