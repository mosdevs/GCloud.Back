using GovCloud.Migrator;
using GovCloud.SharedKernel.Persistence;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var connectionString = configuration.GetConnectionString("Primary");
if (string.IsNullOrWhiteSpace(connectionString))
{
    await Console.Error.WriteLineAsync("ConnectionStrings:Primary is required.");
    return 1;
}

var ordered = ModuleMigrationPlan.Order(ModuleRegistry.All);
foreach (var module in ordered)
{
    await Console.Out.WriteLineAsync($"Applying migrations for schema «{module.Schema}»...");
    await module.ApplyMigrationsAsync(connectionString);
}

await Console.Out.WriteLineAsync("Migrations complete.");
return 0;