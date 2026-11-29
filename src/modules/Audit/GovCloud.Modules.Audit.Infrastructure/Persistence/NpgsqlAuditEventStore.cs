using System.Data;
using System.Data.Common;
using System.Globalization;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Npgsql;
using NpgsqlTypes;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

/// <summary>
/// Appends audit rows as <c>govcloud_app</c>: that role can insert and select, and cannot update or delete.
/// The independent overload opens its own connection and commits on success.
/// The enlisted overload joins the caller's open <see cref="NpgsqlTransaction"/> and never commits it.
/// Parallel appends take <see cref="AuditAdvisoryLocks.ChainClassId"/> for the transaction,
/// then read the chain tip. A new UTC day links to that tip. An earlier UTC day is rejected.
/// Sequence gaps are possible when a transaction rolls back after <c>nextval</c>.
/// </summary>
public sealed class NpgsqlAuditEventStore : IAuditEventStore
{
    private readonly string _connectionString;

    public NpgsqlAuditEventStore(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _connectionString = connectionString;
    }

    public async Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventBody body,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var result = await AppendCoreAsync(connection, transaction, body, cancellationToken);
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    public async Task<Result<AuditEventReceipt>> AppendAsync(
        AuditEventBody body,
        DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(transaction);
        if (transaction is not NpgsqlTransaction npgsqlTransaction
            || transaction.Connection is not NpgsqlConnection connection
            || connection.State != ConnectionState.Open)
        {
            throw new InvalidOperationException(
                "Audit enlistment requires an open NpgsqlConnection and NpgsqlTransaction.");
        }

        return await AppendCoreAsync(connection, npgsqlTransaction, body, cancellationToken);
    }

    public async Task<IReadOnlyList<AuditChainLink>> ReadChainAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """
            SELECT id,
                   occurred_at,
                   chain_sequence,
                   actor_id,
                   active_role,
                   action,
                   entity_type,
                   entity_id,
                   subproject_id,
                   classification_code,
                   client_ip,
                   trace_id,
                   change_summary::text,
                   previous_hash,
                   record_hash
            FROM audit.events
            ORDER BY chain_sequence ASC
            """,
            connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var links = new List<AuditChainLink>();
        while (await reader.ReadAsync(cancellationToken))
        {
            links.Add(ReadLink(reader));
        }

        return links;
    }

    private static async Task<Result<AuditEventReceipt>> AppendCoreAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        AuditEventBody body,
        CancellationToken cancellationToken)
    {
        await ExecuteAsync(
            connection,
            transaction,
            "SELECT audit.ensure_month_partition(@occurred_at)",
            cancellationToken,
            Timestamp(body.OccurredAt));
        await ExecuteAsync(
            connection,
            transaction,
            "SELECT pg_advisory_xact_lock(@class_id, @object_id)",
            cancellationToken,
            new NpgsqlParameter("class_id", NpgsqlDbType.Integer) { Value = AuditAdvisoryLocks.ChainClassId },
            new NpgsqlParameter("object_id", NpgsqlDbType.Integer) { Value = AuditAdvisoryLocks.ChainObjectId });

        var tip = await ReadTipAsync(connection, transaction, cancellationToken);
        if (tip is not null
            && AuditEventTime.UtcDate(body.OccurredAt) < AuditEventTime.UtcDate(tip.OccurredAt))
        {
            return Result.Failure<AuditEventReceipt>(AuditErrors.ClosedDay());
        }

        var previousHash = tip is null ? AuditHash.CopyGenesis() : tip.RecordHash.ToArray();
        var sequence = await NextSequenceAsync(connection, transaction, cancellationToken);
        var recordHash = AuditHashChain.Compute(body, sequence, previousHash);
        await InsertAsync(connection, transaction, body, sequence, previousHash, recordHash, cancellationToken);
        return Result.Success(new AuditEventReceipt(
            body.Id,
            body.OccurredAt,
            sequence,
            AuditHash.ToHex(previousHash),
            AuditHash.ToHex(recordHash)));
    }

    private static async Task<ChainTip?> ReadTipAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT chain_sequence, record_hash, occurred_at
            FROM audit.events
            ORDER BY chain_sequence DESC
            LIMIT 1
            """,
            connection,
            transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new ChainTip(
            reader.GetInt64(0),
            ReadHash(reader, 1),
            ReadInstant(reader, 2));
    }

    private static async Task<long> NextSequenceAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT nextval('audit.event_chain_seq')",
            connection,
            transaction);
        var scalar = await command.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException("audit.event_chain_seq did not return a value.");
        return Convert.ToInt64(scalar, CultureInfo.InvariantCulture);
    }

    private static async Task InsertAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        AuditEventBody body,
        long sequence,
        byte[] previousHash,
        byte[] recordHash,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            INSERT INTO audit.events (
                id, occurred_at, chain_sequence, actor_id, active_role, action, entity_type,
                entity_id, subproject_id, classification_code, client_ip, trace_id,
                change_summary, previous_hash, record_hash)
            VALUES (
                @id, @occurred_at, @chain_sequence, @actor_id, @active_role, @action, @entity_type,
                @entity_id, @subproject_id, @classification_code, @client_ip, @trace_id,
                CAST(@change_summary AS jsonb), @previous_hash, @record_hash)
            RETURNING chain_sequence
            """,
            connection,
            transaction);
        command.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Uuid) { Value = body.Id });
        command.Parameters.Add(Timestamp(body.OccurredAt));
        command.Parameters.Add(new NpgsqlParameter("chain_sequence", NpgsqlDbType.Bigint) { Value = sequence });
        command.Parameters.Add(new NpgsqlParameter("actor_id", NpgsqlDbType.Uuid) { Value = body.ActorId });
        command.Parameters.Add(new NpgsqlParameter("active_role", NpgsqlDbType.Text) { Value = body.ActiveRole });
        command.Parameters.Add(new NpgsqlParameter("action", NpgsqlDbType.Text) { Value = body.Action });
        command.Parameters.Add(new NpgsqlParameter("entity_type", NpgsqlDbType.Text) { Value = body.EntityType });
        command.Parameters.Add(UuidOrNull("entity_id", body.EntityId));
        command.Parameters.Add(UuidOrNull("subproject_id", body.SubprojectId));
        command.Parameters.Add(new NpgsqlParameter("classification_code", NpgsqlDbType.Text) { Value = body.ClassificationCode });
        command.Parameters.Add(TextOrNull("client_ip", body.ClientIp));
        command.Parameters.Add(TextOrNull("trace_id", body.TraceId));
        command.Parameters.Add(new NpgsqlParameter("change_summary", NpgsqlDbType.Text) { Value = body.ChangeSummaryJson });
        command.Parameters.Add(new NpgsqlParameter("previous_hash", NpgsqlDbType.Bytea) { Value = previousHash });
        command.Parameters.Add(new NpgsqlParameter("record_hash", NpgsqlDbType.Bytea) { Value = recordHash });
        var inserted = await command.ExecuteScalarAsync(cancellationToken)
            ?? throw new InvalidOperationException("audit.events insert did not return a sequence.");
        if (Convert.ToInt64(inserted, CultureInfo.InvariantCulture) != sequence)
        {
            throw new InvalidOperationException("audit.events insert returned an unexpected chain sequence.");
        }
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        CancellationToken cancellationToken,
        params NpgsqlParameter[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var parameter in parameters)
        {
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static AuditChainLink ReadLink(NpgsqlDataReader reader)
    {
        var id = reader.GetGuid(0);
        var occurredAt = ReadInstant(reader, 1);
        var sequence = reader.GetInt64(2);
        var summary = reader.GetString(12);
        var parsed = AuditChangeSummaryJson.Parse(summary);
        if (parsed.IsFailure)
        {
            throw new InvalidOperationException(
                $"Stored audit event {id:D} has a change summary that cannot be restored ({parsed.Error.Code}).");
        }

        var draft = new AuditEventDraft(
            reader.GetGuid(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetGuid(7),
            reader.IsDBNull(8) ? null : reader.GetGuid(8),
            reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetString(11),
            parsed.Value,
            occurredAt);
        var body = AuditEventBody.Create(draft, occurredAt, id);
        if (body.IsFailure)
        {
            throw new InvalidOperationException(
                $"Stored audit event {id:D} failed validation ({body.Error.Code}).");
        }

        return new AuditChainLink(body.Value, sequence, ReadHash(reader, 13), ReadHash(reader, 14));
    }

    private static Instant ReadInstant(NpgsqlDataReader reader, int ordinal)
    {
        var value = reader.GetFieldValue<DateTime>(ordinal);
        if (value.Kind == DateTimeKind.Unspecified)
        {
            value = DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }
        else if (value.Kind == DateTimeKind.Local)
        {
            value = value.ToUniversalTime();
        }

        return AuditEventTime.TruncateToMicroseconds(Instant.FromUtc(value));
    }

    private static byte[] ReadHash(NpgsqlDataReader reader, int ordinal)
    {
        var hash = reader.GetFieldValue<byte[]>(ordinal);
        if (hash.Length != AuditLimits.HashLength)
        {
            throw new InvalidOperationException("Audit hash column is not 32 bytes.");
        }

        return hash;
    }

    private static NpgsqlParameter Timestamp(Instant occurredAt) =>
        new("occurred_at", NpgsqlDbType.TimestampTz) { Value = occurredAt.UtcDateTimeOffset };

    private static NpgsqlParameter UuidOrNull(string name, Guid? value) =>
        new(name, NpgsqlDbType.Uuid) { Value = value is Guid id ? id : DBNull.Value };

    private static NpgsqlParameter TextOrNull(string name, string? value) =>
        new(name, NpgsqlDbType.Text) { Value = value is null ? DBNull.Value : value };

    private sealed record ChainTip(long ChainSequence, byte[] RecordHash, Instant OccurredAt);
}
