using GovCloud.Persistence.IntegrationTests.Lab;
using Testcontainers.PostgreSql;

namespace GovCloud.Persistence.IntegrationTests;

public sealed class PersistencePostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("govcloud")
        .WithUsername("app")
        .WithPassword("persistence-test")
        .Build();

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        ConnectionString = _postgres.GetConnectionString();
        var migrator = new LabModuleMigrations();
        await migrator.ApplyMigrationsAsync(ConnectionString);
    }

    public async Task DisposeAsync() => await _postgres.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class PersistenceCollection : ICollectionFixture<PersistencePostgresFixture>
{
    public const string Name = "persistence-postgres";
}