using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class AuditEventChainTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task App_role_cannot_update_or_delete_and_a_healthy_chain_verifies()
    {
        await ArrangeAsync();
        await AssertPrivilegesAsync();

        var writer = Writer();
        var occurredAt = At(2026, 11, 28, 12, 0);
        var receipt = await AppendAsync(writer, Draft(occurredAt, "trace-1"));
        var store = new NpgsqlAuditEventStore(fixture.AppConnectionString);
        var chain = await store.ReadChainAsync();

        Assert.True(AuditChainVerifier.Verify(chain).IsSuccess);
        Assert.Equal(AuditHash.GenesisHex, receipt.PreviousHashHex);
        Assert.Matches("^[0-9a-f]{64}$", receipt.RecordHashHex);
        await AssertPartitionedAsync();
        await AssertColumnsMatchModelAsync();

        await using var app = new NpgsqlConnection(fixture.AppConnectionString);
        await app.OpenAsync();
        await AssertDeniedAsync(app, "UPDATE audit.events SET action = 'tamper' WHERE id = @id", receipt.Id, "permission denied");
        await AssertDeniedAsync(app, "DELETE FROM audit.events WHERE id = @id", receipt.Id, "permission denied");
        var truncate = await Assert.ThrowsAsync<PostgresException>(() =>
            new NpgsqlCommand("TRUNCATE TABLE audit.events", app).ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, truncate.SqlState);
        var setval = await Assert.ThrowsAsync<PostgresException>(() =>
            new NpgsqlCommand("SELECT setval('audit.event_chain_seq', 1, false)", app).ExecuteScalarAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, setval.SqlState);

        await using var migrator = new NpgsqlConnection(fixture.MigratorConnectionString);
        await migrator.OpenAsync();
        await AssertDeniedAsync(migrator, "UPDATE audit.events SET action = 'tamper' WHERE id = @id", receipt.Id, "append-only");
        await AssertDeniedAsync(migrator, "DELETE FROM audit.events WHERE id = @id", receipt.Id, "append-only");

        Assert.Single(await store.ReadChainAsync());
        var drop = await Assert.ThrowsAsync<PostgresException>(() =>
            new NpgsqlCommand("DROP TABLE audit.events_y2028m12", app).ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, drop.SqlState);
    }

    [Fact]
    public async Task First_event_of_the_next_day_links_to_the_previous_day_tip_across_months()
    {
        await ArrangeAsync();
        var writer = Writer();
        var first = await AppendAsync(writer, Draft(At(2026, 11, 30, 22, 0), "day-a"));
        var second = await AppendAsync(writer, Draft(At(2026, 11, 30, 21, 0), "day-b"));
        var third = await AppendAsync(writer, Draft(At(2026, 12, 1, 1, 0), "day-c"));

        Assert.Equal(first.RecordHashHex, second.PreviousHashHex);
        Assert.Equal(second.RecordHashHex, third.PreviousHashHex);
        var chain = await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync();
        Assert.Equal(3, chain.Count);
        Assert.True(AuditChainVerifier.Verify(chain).IsSuccess);
        Assert.Equal(new DateOnly(2026, 11, 30), AuditEventTime.UtcDate(chain[0].Body.OccurredAt));
        Assert.Equal(new DateOnly(2026, 11, 30), AuditEventTime.UtcDate(chain[1].Body.OccurredAt));
        Assert.Equal(new DateOnly(2026, 12, 1), AuditEventTime.UtcDate(chain[2].Body.OccurredAt));
        Assert.True(chain[2].PreviousHash.AsSpan().SequenceEqual(chain[1].RecordHash));
        await AssertPartitionExistsAsync("events_y2026m11");
        await AssertPartitionExistsAsync("events_y2026m12");
    }

    [Fact]
    public async Task Earlier_utc_day_is_rejected_and_leaves_the_chain_intact()
    {
        await ArrangeAsync();
        var writer = Writer();
        await AppendAsync(writer, Draft(At(2026, 12, 2, 8, 0), "later"));
        var rejected = await writer.AppendAsync(Draft(At(2026, 12, 1, 8, 0), "earlier"));

        Assert.Equal(AuditErrors.ClosedDayCode, rejected.Error.Code);
        var chain = await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync();
        Assert.Single(chain);
        Assert.True(AuditChainVerifier.Verify(chain).IsSuccess);
    }

    [Fact]
    public async Task Parallel_appends_keep_one_linked_chain()
    {
        await ArrangeAsync();
        var store = new NpgsqlAuditEventStore(fixture.AppConnectionString);
        var writer = new AuditEventWriter(store, new FixedClock(At(2026, 12, 3, 9, 0)));
        using var barrier = new Barrier(2);
        // Start on thread-pool workers first: SignalAndWait is sync and would
        // deadlock if the second append never begins on the calling thread.
        var first = Task.Run(() => AppendAfterBarrierAsync(writer, barrier, Draft(At(2026, 12, 3, 9, 0), "parallel-a")));
        var second = Task.Run(() => AppendAfterBarrierAsync(writer, barrier, Draft(At(2026, 12, 3, 9, 0), "parallel-b")));
        var receipts = await Task.WhenAll(first, second);

        var chain = await store.ReadChainAsync();
        Assert.Equal(2, chain.Count);
        Assert.True(AuditChainVerifier.Verify(chain).IsSuccess);
        Assert.True(chain[1].PreviousHash.AsSpan().SequenceEqual(chain[0].RecordHash));
        Assert.NotEqual(receipts[0].ChainSequence, receipts[1].ChainSequence);
    }

    [Fact]
    public async Task Insert_outside_the_precreated_window_creates_the_month_partition()
    {
        await ArrangeAsync();
        var receipt = await AppendAsync(Writer(), Draft(At(2038, 6, 15, 10, 0), "future"));

        Assert.Equal(AuditHash.GenesisHex, receipt.PreviousHashHex);
        await AssertPartitionExistsAsync("events_y2038m06");
        var chain = await new NpgsqlAuditEventStore(fixture.AppConnectionString).ReadChainAsync();
        Assert.True(AuditChainVerifier.Verify(chain).IsSuccess);
    }

    private async Task ArrangeAsync()
    {
        await using var migrator = new NpgsqlConnection(fixture.MigratorConnectionString);
        await migrator.OpenAsync();
        await RuntimeRoleGrants.ApplyAsync(migrator, "audit", RuntimeTablePrivileges.AppendOnly);
        await using (var truncate = new NpgsqlCommand("TRUNCATE TABLE audit.events", migrator))
        {
            await truncate.ExecuteNonQueryAsync();
        }

        await using var reset = new NpgsqlCommand("SELECT setval('audit.event_chain_seq', 1, false)", migrator);
        await reset.ExecuteScalarAsync();
    }

    private AuditEventWriter Writer() =>
        new(new NpgsqlAuditEventStore(fixture.AppConnectionString), new FixedClock(At(2026, 11, 28, 12, 0)));

    private static async Task<AuditEventReceipt> AppendAsync(AuditEventWriter writer, AuditEventDraft draft)
    {
        var result = await writer.AppendAsync(draft);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : string.Empty);
        return result.Value;
    }

    private static async Task<AuditEventReceipt> AppendAfterBarrierAsync(
        AuditEventWriter writer,
        Barrier barrier,
        AuditEventDraft draft)
    {
        barrier.SignalAndWait();
        return await AppendAsync(writer, draft);
    }

    private static AuditEventDraft Draft(Instant occurredAt, string traceId) =>
        new(
            Guid.Parse("019a0700-0000-7000-8000-0000000000aa"),
            "auditor",
            "record.update",
            "lab.note",
            Guid.Parse("019a0700-0000-7000-8000-0000000000b1"),
            Guid.Parse("019a0700-0000-7000-8000-0000000000c1"),
            "محرمانه",
            "203.0.113.10",
            traceId,
            [
                AuditChangeField.Value("title", "قبل", "بعد"),
                AuditChangeField.Financial("contract.amount", false),
                AuditChangeField.Confidential("narrative"),
            ],
            occurredAt);

    private static Instant At(int year, int month, int day, int hour, int minute = 0) =>
        Instant.FromUtc(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc));

    private async Task AssertPrivilegesAsync()
    {
        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"""
            SELECT has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'INSERT'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'SELECT'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'UPDATE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'DELETE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'TRUNCATE'),
                   pg_get_userbyid(c.relowner),
                   c.relkind
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'audit' AND c.relname = 'events'
            """,
            superuser);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.True(reader.GetBoolean(0));
        Assert.True(reader.GetBoolean(1));
        Assert.False(reader.GetBoolean(2));
        Assert.False(reader.GetBoolean(3));
        Assert.False(reader.GetBoolean(4));
        Assert.Equal(DatabaseRoles.Migrator, reader.GetString(5));
        Assert.Equal('p', reader.GetChar(6));
    }

    private async Task AssertPartitionedAsync()
    {
        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT count(*)
            FROM pg_trigger t
            JOIN pg_class c ON c.oid = t.tgrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'audit'
              AND c.relname = 'events_y2026m11'
              AND NOT t.tgisinternal
              AND t.tgname IN ('events_reject_update', 'events_reject_delete')
            """,
            superuser);
        var triggers = (long)(await command.ExecuteScalarAsync() ?? 0L);
        Assert.Equal(2L, triggers);
    }

    private async Task AssertPartitionExistsAsync(string partitionName)
    {
        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT EXISTS (
                SELECT 1
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'audit' AND c.relname = @name)
            """,
            superuser);
        command.Parameters.AddWithValue("name", partitionName);
        Assert.True((bool)(await command.ExecuteScalarAsync() ?? false));
    }

    private async Task AssertColumnsMatchModelAsync()
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql(fixture.SuperuserConnectionString)
            .Options;
        await using var context = new AuditDbContext(options);
        var expected = context.Model.GetEntityTypes().Single().GetProperties()
            .Select(property => property.GetColumnName() ?? throw new InvalidOperationException("Column name is missing."))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT column_name
            FROM information_schema.columns
            WHERE table_schema = 'audit' AND table_name = 'events'
            ORDER BY column_name
            """,
            superuser);
        await using var reader = await command.ExecuteReaderAsync();
        var actual = new List<string>();
        while (await reader.ReadAsync())
        {
            actual.Add(reader.GetString(0));
        }

        Assert.Equal(expected, actual);
    }

    private static async Task AssertDeniedAsync(NpgsqlConnection connection, string sql, Guid id, string messageFragment)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        Assert.Contains(messageFragment, denied.MessageText, StringComparison.OrdinalIgnoreCase);
    }
}
