using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.Persistence.IntegrationTests.Lab;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.Rls;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GovCloud.Persistence.IntegrationTests;

public sealed class PersistencePostgresFixture : IAsyncLifetime
{
    public const string MigratorPassword = "migrator-test";
    public const string AppPassword = "app-role-test";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("govcloud")
        .WithUsername("app")
        .WithPassword("persistence-test")
        .Build();

    /// <summary>Cluster superuser from the container. Bypasses row level security. Existing tests keep using this.</summary>
    public string ConnectionString => SuperuserConnectionString;

    public string SuperuserConnectionString { get; private set; } = string.Empty;

    public string MigratorConnectionString { get; private set; } = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var superuser = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        if (string.IsNullOrWhiteSpace(superuser.Database))
        {
            throw new InvalidOperationException("Test Postgres database name is missing.");
        }

        SuperuserConnectionString = superuser.ConnectionString;
        MigratorConnectionString = new NpgsqlConnectionStringBuilder(superuser.ConnectionString)
        {
            Username = DatabaseRoles.Migrator,
            Password = MigratorPassword,
        }.ConnectionString;
        AppConnectionString = new NpgsqlConnectionStringBuilder(superuser.ConnectionString)
        {
            Username = DatabaseRoles.App,
            Password = AppPassword,
        }.ConnectionString;

        await using (var connection = new NpgsqlConnection(SuperuserConnectionString))
        {
            await connection.OpenAsync();
            await DatabaseRoleBootstrap.EnsureAsync(
                connection,
                MigratorPassword,
                AppPassword,
                superuser.Database);
        }

        await new LabModuleMigrations().ApplyMigrationsAsync(MigratorConnectionString);
        await new IdentityModuleMigrations().ApplyMigrationsAsync(MigratorConnectionString);
        await new AuditModuleMigrations().ApplyMigrationsAsync(MigratorConnectionString);
        await new CodingModuleMigrations().ApplyMigrationsAsync(MigratorConnectionString);
        await CodingTestUnits.SeedAsync(MigratorConnectionString);

        await using var migrator = new NpgsqlConnection(MigratorConnectionString);
        await migrator.OpenAsync();
        await RuntimeRoleGrants.ApplyAsync(migrator, "identity");
        await RuntimeRoleGrants.ApplyAsync(migrator, "audit", RuntimeTablePrivileges.AppendOnly);
        await new AuditModuleMigrations().ApplyRuntimePrivilegeOverridesAsync(migrator);
        await RuntimeRoleGrants.ApplyAsync(migrator, "coding");
    }

    public async Task ResetAuditChainAsync()
    {
        await using var migrator = new NpgsqlConnection(MigratorConnectionString);
        await migrator.OpenAsync();
        await RuntimeRoleGrants.ApplyAsync(migrator, "audit", RuntimeTablePrivileges.AppendOnly);
        await new AuditModuleMigrations().ApplyRuntimePrivilegeOverridesAsync(migrator);
        await using (var truncate = new NpgsqlCommand(
            "TRUNCATE TABLE audit.siem_export_queue, audit.events",
            migrator))
        {
            await truncate.ExecuteNonQueryAsync();
        }

        await using var reset = new NpgsqlCommand("SELECT setval('audit.event_chain_seq', 1, false)", migrator);
        await reset.ExecuteScalarAsync();
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class PersistenceCollection : ICollectionFixture<PersistencePostgresFixture>
{
    public const string Name = "persistence-postgres";
}
