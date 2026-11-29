using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Domain;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Npgsql;
using NpgsqlTypes;

namespace GovCloud.Modules.Audit.Infrastructure.Siem;

public sealed class NpgsqlSiemExportQueue : ISiemExportQueue
{
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    private readonly string _connectionString;

    public NpgsqlSiemExportQueue(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<SiemExportClaim>> ClaimDueAsync(
        int batchSize,
        Instant utcNow,
        CancellationToken cancellationToken)
    {
        if (batchSize < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize));
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var claims = await SelectDueAsync(connection, transaction, batchSize, utcNow, cancellationToken);
        var leaseUntil = new Instant(utcNow.UtcDateTimeOffset.Add(Lease));
        foreach (var claim in claims)
        {
            await LeaseAsync(connection, transaction, claim, leaseUntil, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return claims;
    }

    public async Task MarkExportedAsync(
        SiemExportClaim claim,
        Instant exportedAt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claim);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            UPDATE audit.siem_export_queue
            SET exported_at = @exported_at,
                last_error = NULL
            WHERE event_id = @event_id
              AND occurred_at = @occurred_at
              AND exported_at IS NULL
            """,
            connection);
        AddIdentity(command, claim);
        command.Parameters.Add(Timestamp("exported_at", exportedAt));
        var updated = await command.ExecuteNonQueryAsync(cancellationToken);
        if (updated != 1)
        {
            throw new InvalidOperationException("SIEM queue row was not marked exported.");
        }
    }

    public async Task RecordFailureAsync(
        SiemExportClaim claim,
        int attemptCount,
        Instant nextAttemptAt,
        string error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claim);
        if (attemptCount < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptCount));
        }

        if (string.IsNullOrWhiteSpace(error) || error.Length > 500)
        {
            throw new ArgumentException("SIEM retry error must be 1 to 500 characters.", nameof(error));
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            UPDATE audit.siem_export_queue
            SET attempt_count = @attempt_count,
                next_attempt_at = @next_attempt_at,
                last_error = @last_error
            WHERE event_id = @event_id
              AND occurred_at = @occurred_at
              AND exported_at IS NULL
            """,
            connection);
        AddIdentity(command, claim);
        command.Parameters.Add(new NpgsqlParameter("attempt_count", NpgsqlDbType.Integer) { Value = attemptCount });
        command.Parameters.Add(Timestamp("next_attempt_at", nextAttemptAt));
        command.Parameters.Add(new NpgsqlParameter("last_error", NpgsqlDbType.Text) { Value = error });
        var updated = await command.ExecuteNonQueryAsync(cancellationToken);
        if (updated != 1)
        {
            throw new InvalidOperationException("SIEM queue retry was not recorded.");
        }
    }

    private static async Task<List<SiemExportClaim>> SelectDueAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int batchSize,
        Instant utcNow,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT q.event_id,
                   q.occurred_at,
                   q.attempt_count,
                   e.chain_sequence,
                   e.actor_id,
                   e.action,
                   e.entity_type,
                   e.entity_id,
                   e.subproject_id,
                   e.trace_id,
                   e.previous_hash,
                   e.record_hash
            FROM audit.siem_export_queue AS q
            INNER JOIN audit.events AS e
                ON e.id = q.event_id
               AND e.occurred_at = q.occurred_at
            WHERE q.exported_at IS NULL
              AND q.next_attempt_at <= @now
            ORDER BY q.next_attempt_at, q.event_id
            LIMIT @batch
            FOR UPDATE OF q SKIP LOCKED
            """,
            connection,
            transaction);
        command.Parameters.Add(Timestamp("now", utcNow));
        command.Parameters.Add(new NpgsqlParameter("batch", NpgsqlDbType.Integer) { Value = batchSize });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var claims = new List<SiemExportClaim>();
        while (await reader.ReadAsync(cancellationToken))
        {
            claims.Add(ReadClaim(reader));
        }

        return claims;
    }

    private static async Task LeaseAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        SiemExportClaim claim,
        Instant leaseUntil,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            UPDATE audit.siem_export_queue
            SET next_attempt_at = @lease_until
            WHERE event_id = @event_id
              AND occurred_at = @occurred_at
              AND exported_at IS NULL
            """,
            connection,
            transaction);
        AddIdentity(command, claim);
        command.Parameters.Add(Timestamp("lease_until", leaseUntil));
        var updated = await command.ExecuteNonQueryAsync(cancellationToken);
        if (updated != 1)
        {
            throw new InvalidOperationException("SIEM queue row was not leased.");
        }
    }

    private static SiemExportClaim ReadClaim(NpgsqlDataReader reader)
    {
        var eventId = reader.GetGuid(0);
        var occurredAt = NpgsqlAuditEventStore.ReadInstant(reader, 1);
        var attemptCount = reader.GetInt32(2);
        var payload = new SiemExportPayload(
            eventId,
            AuditEventTime.Format(occurredAt),
            reader.GetInt64(3),
            reader.GetGuid(4),
            reader.GetString(5),
            reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetGuid(7),
            reader.IsDBNull(8) ? null : reader.GetGuid(8),
            AuditHash.ToHex(NpgsqlAuditEventStore.ReadHash(reader, 10)),
            AuditHash.ToHex(NpgsqlAuditEventStore.ReadHash(reader, 11)),
            reader.IsDBNull(9) ? null : reader.GetString(9));
        return new SiemExportClaim(payload, occurredAt, attemptCount);
    }

    private static void AddIdentity(NpgsqlCommand command, SiemExportClaim claim)
    {
        command.Parameters.Add(new NpgsqlParameter("event_id", NpgsqlDbType.Uuid) { Value = claim.EventId });
        command.Parameters.Add(Timestamp("occurred_at", claim.OccurredAt));
    }

    private static NpgsqlParameter Timestamp(string name, Instant instant) =>
        new(name, NpgsqlDbType.TimestampTz) { Value = instant.UtcDateTimeOffset };
}
