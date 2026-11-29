using System.Data;
using System.Threading;
using GovCloud.Persistence.IntegrationTests.Lab;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class RlsSessionIsolationTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0610-0000-7000-8000-0000000000aa");
    private static readonly DateTime CreatedAt = new(2026, 11, 28, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task App_role_has_no_bypassrls_and_project_table_forces_rls()
    {
        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using (var roles = new NpgsqlCommand(
            """
            SELECT rolname, rolsuper, rolbypassrls, rolcanlogin
            FROM pg_roles
            WHERE rolname IN ('govcloud_app', 'govcloud_migrator')
            ORDER BY rolname
            """,
            superuser))
        await using (var reader = await roles.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(DatabaseRoles.App, reader.GetString(0));
            Assert.False(reader.GetBoolean(1));
            Assert.False(reader.GetBoolean(2));
            Assert.True(reader.GetBoolean(3));

            Assert.True(await reader.ReadAsync());
            Assert.Equal(DatabaseRoles.Migrator, reader.GetString(0));
            Assert.False(reader.GetBoolean(1));
            Assert.True(reader.GetBoolean(2));
            Assert.True(reader.GetBoolean(3));
            Assert.False(await reader.ReadAsync());
        }

        await using (var table = new NpgsqlCommand(
            """
            SELECT pg_get_userbyid(c.relowner), c.relrowsecurity, c.relforcerowsecurity
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'lab' AND c.relname = 'lab_project_row'
            """,
            superuser))
        await using (var reader = await table.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal(DatabaseRoles.Migrator, reader.GetString(0));
            Assert.True(reader.GetBoolean(1));
            Assert.True(reader.GetBoolean(2));
        }

        await using var app = new NpgsqlConnection(fixture.AppConnectionString);
        await app.OpenAsync();
        var disable = new NpgsqlCommand(
            "ALTER TABLE lab.lab_project_row DISABLE ROW LEVEL SECURITY",
            app);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => disable.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }

    [Fact]
    public async Task Concurrent_connections_do_not_leak_subproject_rows()
    {
        var subprojectA = Guid.Parse("019a0610-0000-7000-8000-0000000000a1");
        var subprojectB = Guid.Parse("019a0610-0000-7000-8000-0000000000b2");
        var rowA = Guid.Parse("019a0610-0000-7000-8000-0000000001a1");
        var rowB = Guid.Parse("019a0610-0000-7000-8000-0000000001b2");
        await InsertRowAsync(fixture.MigratorConnectionString, rowA, subprojectA, "RLS-A");
        await InsertRowAsync(fixture.MigratorConnectionString, rowB, subprojectB, "RLS-B");

        await using var connectionA = new NpgsqlConnection(fixture.AppConnectionString);
        await using var connectionB = new NpgsqlConnection(fixture.AppConnectionString);
        await connectionA.OpenAsync();
        await connectionB.OpenAsync();
        await using var transactionA = await connectionA.BeginTransactionAsync();
        await using var transactionB = await connectionB.BeginTransactionAsync();

        await RlsSessionApplicator.Instance.ApplyAsync(
            connectionA,
            transactionA,
            Session(Guid.Parse("019a0610-0000-7000-8000-000000000aa1"), subprojectA, "internal"));
        await RlsSessionApplicator.Instance.ApplyAsync(
            connectionB,
            transactionB,
            Session(Guid.Parse("019a0610-0000-7000-8000-000000000bb2"), subprojectB, "internal"));

        using var barrier = new Barrier(2);
        var hiddenFromA = ReadTogetherAsync(connectionA, transactionA, rowB, barrier);
        var hiddenFromB = ReadTogetherAsync(connectionB, transactionB, rowA, barrier);

        Assert.Null(await hiddenFromA);
        Assert.Null(await hiddenFromB);
        Assert.Equal(rowA, await SelectIdAsync(connectionA, transactionA, rowA));
        Assert.Equal(rowB, await SelectIdAsync(connectionB, transactionB, rowB));

        await using (var update = new NpgsqlCommand(
            "UPDATE lab.lab_project_row SET business_code = 'hacked' WHERE id = @id",
            connectionA,
            transactionA))
        {
            update.Parameters.AddWithValue("id", rowB);
            Assert.Equal(0, await update.ExecuteNonQueryAsync());
        }

        var insertForeign = await Assert.ThrowsAsync<PostgresException>(() =>
            InsertOnConnectionAsync(connectionA, transactionA, Guid.Parse("019a0610-0000-7000-8000-0000000001ff"), subprojectB, "RLS-LEAK"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, insertForeign.SqlState);
        Assert.Contains("row-level security", insertForeign.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Machine_scope_cannot_read_human_subproject_row()
    {
        var humanSubproject = Guid.Parse("019a0610-0000-7000-8000-0000000000d4");
        var machineSubproject = Guid.Parse("019a0610-0000-7000-8000-0000000000e5");
        var humanRow = Guid.Parse("019a0610-0000-7000-8000-0000000001d4");
        var machineRow = Guid.Parse("019a0610-0000-7000-8000-0000000001e5");
        await InsertRowAsync(fixture.MigratorConnectionString, humanRow, humanSubproject, "RLS-HUMAN");
        await InsertRowAsync(fixture.MigratorConnectionString, machineRow, machineSubproject, "RLS-MACHINE");

        await using var human = new NpgsqlConnection(fixture.AppConnectionString);
        await using var machine = new NpgsqlConnection(fixture.AppConnectionString);
        await human.OpenAsync();
        await machine.OpenAsync();
        await using var humanTx = await human.BeginTransactionAsync();
        await using var machineTx = await machine.BeginTransactionAsync();

        await RlsSessionApplicator.Instance.ApplyAsync(
            human,
            humanTx,
            Session(Guid.Parse("019a0610-0000-7000-8000-00000000a011"), humanSubproject, "internal"));
        await RlsSessionApplicator.Instance.ApplyAsync(
            machine,
            machineTx,
            Session(
                Guid.Parse("019a0610-0000-7000-8000-00000000b011"),
                machineSubproject,
                "محرمانه",
                isAuditor: true));

        using var barrier = new Barrier(2);
        var humanSeesMachine = ReadTogetherAsync(human, humanTx, machineRow, barrier);
        var machineSeesHuman = ReadTogetherAsync(machine, machineTx, humanRow, barrier);

        Assert.Null(await humanSeesMachine);
        Assert.Null(await machineSeesHuman);
        Assert.Equal(humanRow, await SelectIdAsync(human, humanTx, humanRow));
        Assert.Equal(machineRow, await SelectIdAsync(machine, machineTx, machineRow));

        await using var settings = new NpgsqlCommand(
            """
            SELECT current_setting('govcloud.max_classification', true),
                   current_setting('govcloud.is_auditor', true),
                   current_setting('govcloud.user_id', true)
            """,
            machine,
            machineTx);
        await using var reader = await settings.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("محرمانه", reader.GetString(0));
        Assert.Equal("true", reader.GetString(1));
        Assert.Equal("019a0610-0000-7000-8000-00000000b011", reader.GetString(2));
    }

    [Fact]
    public async Task Unset_or_cleared_session_sees_no_project_rows()
    {
        var subprojectId = Guid.Parse("019a0610-0000-7000-8000-0000000000f6");
        var rowId = Guid.Parse("019a0610-0000-7000-8000-0000000001f6");
        await InsertRowAsync(fixture.MigratorConnectionString, rowId, subprojectId, "RLS-CLEAR");

        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();

        await using (var unset = await connection.BeginTransactionAsync())
        {
            Assert.Null(await SelectIdAsync(connection, unset, rowId));
            await RlsSessionApplicator.Instance.ApplyAsync(
                connection,
                unset,
                new RlsSessionContext(ActorId, [], "internal"));
            Assert.Null(await SelectIdAsync(connection, unset, rowId));
            await unset.RollbackAsync();
        }

        await using (var allowed = await connection.BeginTransactionAsync())
        {
            await RlsSessionApplicator.Instance.ApplyAsync(
                connection,
                allowed,
                Session(ActorId, subprojectId, "internal"));
            Assert.Equal(rowId, await SelectIdAsync(connection, allowed, rowId));
            await allowed.CommitAsync();
        }

        await using var cleared = await connection.BeginTransactionAsync();
        await using var setting = new NpgsqlCommand(
            "SELECT current_setting('govcloud.allowed_subprojects', true)",
            connection,
            cleared);
        var value = await setting.ExecuteScalarAsync();
        var text = value switch
        {
            null or DBNull => null,
            string settingText => settingText,
            _ => value.ToString(),
        };
        // A custom GUC cleared by SET LOCAL comes back missing or blank, not the previous caller's list.
        Assert.True(
            string.IsNullOrWhiteSpace(text),
            $"Cleared allowed-subprojects setting must be blank, was '{text}'.");
        Assert.Null(await SelectIdAsync(connection, cleared, rowId));
    }

    [Fact]
    public async Task Ef_context_honors_the_same_subproject_policy()
    {
        var subprojectA = Guid.Parse("019a0610-0000-7000-8000-0000000000c7");
        var subprojectB = Guid.Parse("019a0610-0000-7000-8000-0000000000c8");
        var clock = new FixedClock(Instant.FromUtc(CreatedAt));
        var row = LabProjectRow.Create(clock, ActorId, "RLS-EF", subprojectA).Value;

        await using (var writer = CreateAppContext())
        {
            await using var transaction = await writer.Database.BeginTransactionAsync();
            await writer.Database.ApplyRlsSessionAsync(
                Session(ActorId, subprojectA, "internal"));
            writer.ProjectRows.Add(row);
            await writer.SaveChangesAsync();
            Assert.Equal(subprojectA, await writer.ProjectRows.Where(item => item.Id == row.Id).Select(item => item.SubprojectId).SingleAsync());
            await transaction.CommitAsync();
        }

        await using var reader = CreateAppContext();
        await using var readTransaction = await reader.Database.BeginTransactionAsync();
        await reader.Database.ApplyRlsSessionAsync(
            Session(Guid.Parse("019a0610-0000-7000-8000-0000000000c9"), subprojectB, "محرمانه", isAuditor: true));
        Assert.Empty(await reader.ProjectRows.Where(item => item.Id == row.Id).ToListAsync());
    }

    private LabDbContext CreateAppContext()
    {
        var options = new DbContextOptionsBuilder<LabDbContext>()
            .UseNpgsql(
                fixture.AppConnectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(LabModuleMigrations).Assembly.GetName().Name))
            .Options;
        return new LabDbContext(options);
    }

    private static RlsSessionContext Session(Guid userId, Guid subprojectId, string ceiling, bool isAuditor = false) =>
        new(userId, [subprojectId], ceiling, isAuditor);

    private static async Task<Guid?> ReadTogetherAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid id,
        Barrier barrier)
    {
        barrier.SignalAndWait(TimeSpan.FromSeconds(30));
        return await SelectIdAsync(connection, transaction, id);
    }

    private static async Task InsertRowAsync(string connectionString, Guid id, Guid subprojectId, string businessCode)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await InsertOnConnectionAsync(connection, transaction: null, id, subprojectId, businessCode);
    }

    private static async Task InsertOnConnectionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        Guid id,
        Guid subprojectId,
        string businessCode)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO lab.lab_project_row (id, business_code, created_at, created_by, subproject_id)
            VALUES (@id, @business_code, @created_at, @created_by, @subproject_id)
            """,
            connection,
            transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("business_code", businessCode);
        command.Parameters.AddWithValue("created_at", CreatedAt);
        command.Parameters.AddWithValue("created_by", ActorId);
        command.Parameters.AddWithValue("subproject_id", subprojectId);
        _ = await command.ExecuteNonQueryAsync();
    }

    private static async Task<Guid?> SelectIdAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid id)
    {
        await using var command = new NpgsqlCommand(
            "SELECT id FROM lab.lab_project_row WHERE id = @id",
            connection,
            transaction);
        command.Parameters.AddWithValue("id", id);
        var result = await command.ExecuteScalarAsync();
        return result is Guid found ? found : null;
    }
}
