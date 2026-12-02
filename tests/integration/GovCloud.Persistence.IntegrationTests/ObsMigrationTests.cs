using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class ObsMigrationTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Existing_wbs_rows_are_preserved_and_require_explicit_mapping_before_upgrade()
    {
        var database = "obs_upgrade_" + Guid.NewGuid().ToString("N");
        await using (var admin = new NpgsqlConnection(fixture.SuperuserConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\" OWNER govcloud_migrator", admin);
            await create.ExecuteNonQueryAsync();
        }

        var connectionString = new NpgsqlConnectionStringBuilder(fixture.MigratorConnectionString) { Database = database }.ConnectionString;
        await using var db = new CodingDbContext(new DbContextOptionsBuilder<CodingDbContext>().UseNpgsql(connectionString).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261201101000_ProtectWbsLevelReferences");
        await WbsLevelSeeder.EnsureDefaultsAsync(db, new SystemClock());
        var nodeId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO coding.wbs_node (id, business_code, program_id, subproject_id, level_id, title, title_normalized,
                weight, sort_order, classification_code, is_active, created_at, created_by)
            VALUES ({nodeId}, 'LEGACY', {nodeId}, {nodeId}, {WbsLevelCatalog.ProgramLevelId}, 'legacy', 'legacy',
                1, 0, 'normal', true, now(), {Guid.NewGuid()})
            """);
        await migrator.MigrateAsync("20261202043644_AddObsResponsibility");
        var failure = await Assert.ThrowsAsync<PostgresException>(async () => await migrator.MigrateAsync());
        Assert.Equal(PostgresErrorCodes.NotNullViolation, failure.SqlState);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using (var verify = new NpgsqlCommand("SELECT count(*) FROM coding.wbs_node WHERE responsible_unit_id IS NULL", connection))
        {
            Assert.Equal(1L, await verify.ExecuteScalarAsync());
        }

        var unit = ObsUnit.Create(new SystemClock(), Guid.NewGuid(), "REVIEWED", "واحد واقعی تأییدشده", null).Value;
        db.ObsUnits.Add(unit);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE coding.wbs_node SET responsible_unit_id={unit.Id} WHERE id={nodeId}");
        await migrator.MigrateAsync();
        var stored = await db.WbsNodes.SingleAsync(node => node.Id == nodeId);
        Assert.Equal("LEGACY", stored.BusinessCode);
        Assert.Equal(unit.Id, stored.ResponsibleUnitId);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
