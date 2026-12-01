using GovCloud.Migrator;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.Rls;
using Microsoft.Extensions.Configuration;
using Npgsql;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var connectionString = configuration.GetConnectionString("Migrator");
if (string.IsNullOrWhiteSpace(connectionString))
{
    await Console.Error.WriteLineAsync(
        "ConnectionStrings:Migrator is required. The migrator must connect as govcloud_migrator, not the runtime app role.");
    return 1;
}

var ordered = ModuleMigrationPlan.Order(ModuleRegistry.All);
await using var grantConnection = new NpgsqlConnection(connectionString);
await grantConnection.OpenAsync();
foreach (var module in ordered)
{
    await Console.Out.WriteLineAsync($"Applying migrations for schema «{module.Schema}»...");
    await module.ApplyMigrationsAsync(connectionString);
    await RuntimeRoleGrants.ApplyAsync(grantConnection, module.Schema, module.RuntimePrivileges);
    // Append-only schemas revoke UPDATE on every table. A module may grant it back
    // for one side table. Audit grants UPDATE on audit.siem_export_queue only.
    await module.ApplyRuntimePrivilegeOverridesAsync(grantConnection);
    var grant = module.RuntimePrivileges == RuntimeTablePrivileges.AppendOnly
        ? "SELECT, INSERT"
        : "SELECT, INSERT, UPDATE, DELETE";
    await Console.Out.WriteLineAsync(
        $"Granted runtime {grant} on schema «{module.Schema}» to {DatabaseRoles.App}.");
}

await Console.Out.WriteLineAsync("Migrations complete.");
return 0;
