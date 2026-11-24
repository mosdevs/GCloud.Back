using System.Data;
using System.Data.Common;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Messaging;

/// <summary>
/// Parameterized PostgreSQL outbox statements. Callers supply the ambient <see cref="DbTransaction"/>.
/// SharedKernel does not take an Npgsql package reference.
/// </summary>
public static class OutboxWriter
{
    public static async Task EnsureSchemaAsync(
        DbConnection connection,
        string schema,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var quoted = OutboxMessageRules.ValidateAndQuoteSchema(schema);
        await EnsureOpenAsync(connection, cancellationToken);

        await using var createSchema = connection.CreateCommand();
        createSchema.CommandText = $"CREATE SCHEMA IF NOT EXISTS {quoted}";
        await createSchema.ExecuteNonQueryAsync(cancellationToken);

        await using var createTable = connection.CreateCommand();
        createTable.CommandText =
            $"""
             CREATE TABLE IF NOT EXISTS {quoted}.outbox_message (
               message_id uuid PRIMARY KEY,
               occurred_at timestamptz NOT NULL,
               type text NOT NULL,
               payload jsonb NOT NULL,
               trace_id text NULL,
               published_at timestamptz NULL,
               attempt_count integer NOT NULL DEFAULT 0
             )
             """;
        await createTable.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task InsertAsync(
        DbTransaction transaction,
        string schema,
        OutboxMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(message);
        if (transaction.Connection is null)
        {
            throw new InvalidOperationException("Outbox insert requires an open transaction connection.");
        }

        var quoted = OutboxMessageRules.ValidateAndQuoteSchema(schema);
        OutboxMessageRules.ValidateType(message.Type);
        OutboxMessageRules.ValidatePayload(message.Payload);
        OutboxMessageRules.ValidateTraceId(message.TraceId);
        if (message.OccurredAt.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("OccurredAt must be UTC.", nameof(message));
        }

        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
             INSERT INTO {quoted}.outbox_message
               (message_id, occurred_at, type, payload, trace_id, published_at, attempt_count)
             VALUES
               (@message_id, @occurred_at, @type, CAST(@payload AS jsonb), @trace_id, NULL, 0)
             """;

        AddParameter(command, "message_id", message.MessageId);
        AddParameter(command, "occurred_at", message.OccurredAt);
        AddParameter(command, "type", message.Type);
        AddParameter(command, "payload", message.Payload);
        AddParameter(command, "trace_id", (object?)message.TraceId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<IReadOnlyList<OutboxMessage>> ClaimPendingAsync(
        DbTransaction transaction,
        string schema,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (transaction.Connection is null)
        {
            throw new InvalidOperationException("Outbox claim requires an open transaction connection.");
        }

        if (limit is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Claim limit must be between 1 and 100.");
        }

        var quoted = OutboxMessageRules.ValidateAndQuoteSchema(schema);
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
             SELECT message_id, occurred_at, type, payload::text, trace_id
             FROM {quoted}.outbox_message
             WHERE published_at IS NULL
               AND attempt_count < {OutboxMessage.MaxPublishAttempts}
             ORDER BY occurred_at
             LIMIT {limit}
             FOR UPDATE SKIP LOCKED
             """;

        var rows = new List<OutboxMessage>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new OutboxMessage
            {
                MessageId = await reader.GetFieldValueAsync<Guid>(0, cancellationToken),
                OccurredAt = await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken),
                Type = await reader.GetFieldValueAsync<string>(2, cancellationToken),
                Payload = await reader.GetFieldValueAsync<string>(3, cancellationToken),
                TraceId = await reader.IsDBNullAsync(4, cancellationToken)
                    ? null
                    : await reader.GetFieldValueAsync<string>(4, cancellationToken),
            });
        }

        return rows;
    }

    public static async Task MarkPublishedAsync(
        DbTransaction transaction,
        string schema,
        Guid messageId,
        Instant publishedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (transaction.Connection is null)
        {
            throw new InvalidOperationException("Outbox mark-published requires an open transaction connection.");
        }

        var quoted = OutboxMessageRules.ValidateAndQuoteSchema(schema);
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
             UPDATE {quoted}.outbox_message
             SET published_at = @published_at
             WHERE message_id = @message_id
             """;
        AddParameter(command, "published_at", publishedAt.UtcDateTimeOffset);
        AddParameter(command, "message_id", messageId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task IncrementAttemptAsync(
        DbTransaction transaction,
        string schema,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        if (transaction.Connection is null)
        {
            throw new InvalidOperationException("Outbox attempt increment requires an open transaction connection.");
        }

        var quoted = OutboxMessageRules.ValidateAndQuoteSchema(schema);
        await using var command = transaction.Connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            $"""
             UPDATE {quoted}.outbox_message
             SET attempt_count = attempt_count + 1
             WHERE message_id = @message_id
             """;
        AddParameter(command, "message_id", messageId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task EnsureOpenAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
