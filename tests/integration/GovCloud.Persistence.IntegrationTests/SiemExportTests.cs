using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Audit.Infrastructure.Siem;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NpgsqlTypes;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class SiemExportTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Append_enqueues_in_the_same_transaction_and_app_can_update_only_the_queue()
    {
        await fixture.ResetAuditChainAsync();
        var receipt = await AppendAsync(At(2026, 12, 5, 9, 0), "enqueue-1");

        Assert.Equal(1L, await ScalarAsync(fixture.AppConnectionString, "SELECT COUNT(*) FROM audit.siem_export_queue WHERE event_id = @id", receipt.Id));
        await using var app = new NpgsqlConnection(fixture.AppConnectionString);
        await app.OpenAsync();
        await using (var updateQueue = new NpgsqlCommand(
            """
            UPDATE audit.siem_export_queue
            SET attempt_count = attempt_count
            WHERE event_id = @id
            """,
            app))
        {
            updateQueue.Parameters.AddWithValue("id", receipt.Id);
            Assert.Equal(1, await updateQueue.ExecuteNonQueryAsync());
        }

        var updateEvent = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(app, "UPDATE audit.events SET action = 'tamper' WHERE id = @id", receipt.Id));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, updateEvent.SqlState);
        var deleteQueue = await Assert.ThrowsAsync<PostgresException>(() =>
            ExecuteAsync(app, "DELETE FROM audit.siem_export_queue WHERE event_id = @id", receipt.Id));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, deleteQueue.SqlState);

        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using var privileges = new NpgsqlCommand(
            $"""
            SELECT has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'UPDATE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.siem_export_queue', 'UPDATE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.siem_export_queue', 'DELETE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'INSERT')
            """,
            superuser);
        await using var reader = await privileges.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.False(reader.GetBoolean(0));
        Assert.True(reader.GetBoolean(1));
        Assert.False(reader.GetBoolean(2));
        Assert.True(reader.GetBoolean(3));
    }

    [Fact]
    public async Task Processor_writes_ndjson_and_leaves_the_audit_event_in_place()
    {
        await fixture.ResetAuditChainAsync();
        var occurredAt = At(2026, 12, 6, 11, 0);
        var receipt = await AppendAsync(occurredAt, "export-ok");
        var directory = Path.Combine(Path.GetTempPath(), "govcloud-siem-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = await ExportAsync(new FileSiemExportSink(directory));

            Assert.Equal(1, result.Exported);
            Assert.Equal(0, result.Failed);
            var lines = await File.ReadAllLinesAsync(Path.Combine(directory, "audit-siem-2026-12-06.ndjson"));
            Assert.Contains(receipt.Id.ToString(), lines.Single(), StringComparison.Ordinal);
            Assert.Equal(1L, await ScalarAsync(fixture.AppConnectionString, "SELECT COUNT(*) FROM audit.events WHERE id = @id", receipt.Id));
            Assert.Equal(1L, await ScalarAsync(
                fixture.AppConnectionString,
                "SELECT COUNT(*) FROM audit.siem_export_queue WHERE event_id = @id AND exported_at IS NOT NULL",
                receipt.Id));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Processor_failure_retries_without_removing_the_audit_event()
    {
        await fixture.ResetAuditChainAsync();
        var receipt = await AppendAsync(At(2026, 12, 7, 11, 0), "export-fail");

        var result = await ExportAsync(new ThrowingSiemExportSink());

        Assert.Equal(0, result.Exported);
        Assert.Equal(1, result.Failed);
        Assert.Equal(1L, await ScalarAsync(fixture.AppConnectionString, "SELECT COUNT(*) FROM audit.events WHERE id = @id", receipt.Id));
        Assert.Equal(1L, await ScalarAsync(
            fixture.AppConnectionString,
            """
            SELECT COUNT(*) FROM audit.siem_export_queue
            WHERE event_id = @id AND exported_at IS NULL AND attempt_count = 1 AND last_error IS NOT NULL
            """,
            receipt.Id));
    }

    [Fact]
    public async Task Verify_command_is_green_for_a_healthy_multi_day_chain()
    {
        await fixture.ResetAuditChainAsync();
        await AppendAsync(At(2026, 12, 8, 22, 0), "day-1");
        await AppendAsync(At(2026, 12, 9, 1, 0), "day-2");
        var store = new NpgsqlAuditEventStore(fixture.AppConnectionString);

        var window = await store.ReadChainAsync(new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9));
        var nextDay = await store.ReadChainAsync(new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9));

        Assert.Equal(2, window.Count);
        Assert.Equal(2, nextDay.Count);
        Assert.True(AuditChainVerificationCommand.VerifyRange(window, new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 9)).IsSuccess);
        Assert.True(AuditChainVerificationCommand.VerifyRange(nextDay, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9)).IsSuccess);
    }

    [Fact]
    public async Task Verify_command_is_red_after_a_one_byte_in_day_tamper()
    {
        await fixture.ResetAuditChainAsync();
        await AppendAsync(At(2026, 12, 10, 8, 0), "tamper-day");
        var receipt = await AppendAsync(At(2026, 12, 11, 8, 0), "tamper-byte");
        await WithTriggersSuspendedAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(
                """
                UPDATE audit.events
                SET record_hash = set_byte(record_hash, 0, get_byte(record_hash, 0) # 1)
                WHERE id = @id AND occurred_at = @occurred_at
                """,
                connection);
            command.Parameters.AddWithValue("id", receipt.Id);
            command.Parameters.Add(new NpgsqlParameter("occurred_at", NpgsqlDbType.TimestampTz)
            {
                Value = receipt.OccurredAt.UtcDateTimeOffset,
            });
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        });

        var links = await new NpgsqlAuditEventStore(fixture.AppConnectionString)
            .ReadChainAsync(new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11));
        var result = AuditChainVerificationCommand.VerifyRange(links, new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 11));

        Assert.Equal(AuditErrors.HashMismatchCode, result.Error.Code);
    }

    [Fact]
    public async Task Verify_command_is_red_when_the_inter_day_link_is_broken()
    {
        await fixture.ResetAuditChainAsync();
        await AppendAsync(At(2026, 12, 12, 8, 0), "link-day-1");
        var second = await AppendAsync(At(2026, 12, 13, 8, 0), "link-day-2");
        var store = new NpgsqlAuditEventStore(fixture.AppConnectionString);
        var before = await store.ReadChainAsync();
        var prior = before[0];
        var brokenPrevious = prior.PreviousHash.ToArray();
        var recomputed = AuditHashChain.Compute(before[1].Body, before[1].ChainSequence, brokenPrevious);
        await WithTriggersSuspendedAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(
                """
                UPDATE audit.events
                SET previous_hash = @previous_hash,
                    record_hash = @record_hash
                WHERE id = @id AND occurred_at = @occurred_at
                """,
                connection);
            command.Parameters.AddWithValue("id", second.Id);
            command.Parameters.Add(new NpgsqlParameter("occurred_at", NpgsqlDbType.TimestampTz)
            {
                Value = second.OccurredAt.UtcDateTimeOffset,
            });
            command.Parameters.Add(new NpgsqlParameter("previous_hash", NpgsqlDbType.Bytea) { Value = brokenPrevious });
            command.Parameters.Add(new NpgsqlParameter("record_hash", NpgsqlDbType.Bytea) { Value = recomputed });
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        });

        var links = await store.ReadChainAsync(new DateOnly(2026, 12, 13), new DateOnly(2026, 12, 13));
        var result = AuditChainVerificationCommand.VerifyRange(links, new DateOnly(2026, 12, 13), new DateOnly(2026, 12, 13));

        Assert.Equal(AuditErrors.ChainBrokenCode, result.Error.Code);
    }

    private async Task<SiemExportBatchResult> ExportAsync(ISiemExportSink sink)
    {
        var clock = new FixedClock(Instant.FromDateTimeOffset(DateTimeOffset.UtcNow.AddMinutes(1)));
        var processor = new SiemExportProcessor(
            new NpgsqlSiemExportQueue(fixture.AppConnectionString),
            sink,
            clock,
            NullLogger<SiemExportProcessor>.Instance);
        return await processor.ExportDueAsync(CancellationToken.None);
    }

    private async Task<AuditEventReceipt> AppendAsync(Instant occurredAt, string traceId)
    {
        var writer = new AuditEventWriter(
            new NpgsqlAuditEventStore(fixture.AppConnectionString),
            new FixedClock(occurredAt));
        var result = await writer.AppendAsync(new AuditEventDraft(
            Guid.Parse("019a0723-0000-7000-8000-0000000000aa"),
            "auditor",
            "record.update",
            "lab.note",
            Guid.Parse("019a0723-0000-7000-8000-0000000000b1"),
            null,
            "internal",
            null,
            traceId,
            [],
            occurredAt));
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.ToString() : string.Empty);
        return result.Value;
    }

    private static async Task<long> ScalarAsync(string connectionString, string sql, Guid eventId)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", eventId);
        return (long)(await command.ExecuteScalarAsync() ?? -1L);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, Guid eventId)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", eventId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task WithTriggersSuspendedAsync(Func<NpgsqlConnection, Task> action)
    {
        await using var connection = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await connection.OpenAsync();
        try
        {
            await SetReplicationRoleAsync(connection, "replica");
            await action(connection);
        }
        finally
        {
            try
            {
                await SetReplicationRoleAsync(connection, "origin");
            }
            finally
            {
                NpgsqlConnection.ClearPool(connection);
            }
        }
    }

    private static async Task SetReplicationRoleAsync(NpgsqlConnection connection, string role)
    {
        await using var command = new NpgsqlCommand($"SET session_replication_role = {role}", connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Instant At(int year, int month, int day, int hour, int minute = 0) =>
        Instant.FromUtc(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc));

    private sealed class ThrowingSiemExportSink : ISiemExportSink
    {
        public Task ExportAsync(SiemExportPayload payload, CancellationToken cancellationToken) =>
            throw new IOException("SIEM file export failed.");
    }
}
