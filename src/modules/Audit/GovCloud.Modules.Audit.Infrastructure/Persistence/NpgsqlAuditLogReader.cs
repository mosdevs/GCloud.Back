using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using Npgsql;
using NpgsqlTypes;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

public sealed class NpgsqlAuditLogReader(string connectionString) : IAuditLogReader
{
    public async Task<IReadOnlyList<AuditLogEntry>> ReadAsync(
        AuditLogQuery query, AuditLogAccess access, CancellationToken cancellationToken = default)
    {
        // One extra row detects overflow/next page. The public caller validates its own bound.
        if (!AuditLogRules.IsValid(query, access, export: true))
        {
            throw new ArgumentException("درخواست خواندن ممیزی معتبر نیست.", nameof(query));
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT id, chain_sequence, occurred_at, actor_id, action, entity_type, entity_id, subproject_id, classification_code
            FROM audit.events
            WHERE occurred_at >= @from AND occurred_at < @to AND chain_sequence > @after
              AND ((@global AND subproject_id IS NULL) OR (NOT @global AND subproject_id = @subproject))
              AND classification_code = ANY(@classifications)
              AND (@actor IS NULL OR actor_id = @actor) AND (@action IS NULL OR action = @action)
            ORDER BY chain_sequence ASC LIMIT @limit
            """, connection);
        command.Parameters.AddWithValue("from", query.From);
        command.Parameters.AddWithValue("to", query.To);
        command.Parameters.AddWithValue("after", query.AfterSequence);
        command.Parameters.AddWithValue("global", access.Global);
        command.Parameters.AddWithValue("subproject", NpgsqlDbType.Uuid, (object?)access.SubprojectId ?? DBNull.Value);
        command.Parameters.AddWithValue("classifications", NpgsqlDbType.Array | NpgsqlDbType.Text, access.Classifications.ToArray());
        command.Parameters.AddWithValue("actor", NpgsqlDbType.Uuid, (object?)query.ActorId ?? DBNull.Value);
        command.Parameters.AddWithValue("action", NpgsqlDbType.Text, (object?)query.Action ?? DBNull.Value);
        command.Parameters.AddWithValue("limit", query.Limit + 1);
        var entries = new List<AuditLogEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            entries.Add(new(reader.GetGuid(0), reader.GetInt64(1), new DateTimeOffset(reader.GetDateTime(2)),
                reader.GetGuid(3), reader.GetString(4), reader.GetString(5),
                await reader.IsDBNullAsync(6, cancellationToken) ? null : reader.GetGuid(6),
                await reader.IsDBNullAsync(7, cancellationToken) ? null : reader.GetGuid(7), reader.GetString(8)));
        }

        return entries;
    }
}
