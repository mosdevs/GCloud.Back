using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Time;
using Npgsql;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class NpgsqlKeycloakSecurityEventInbox(string connectionString, string realm, IAuditEventWriter audit) : IKeycloakSecurityEventInbox
{
    public async Task<KeycloakSecurityEventCursor?> GetCursorAsync(Instant now, CancellationToken cancellationToken)
    {
        var cutoff = now.UtcDateTimeOffset.AddSeconds(-30).ToUnixTimeMilliseconds();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using (var setup = new NpgsqlCommand("""
            INSERT INTO identity.keycloak_event_checkpoint (realm) VALUES (@realm) ON CONFLICT DO NOTHING;
            UPDATE identity.keycloak_event_checkpoint SET to_ms = @cutoff
            WHERE realm = @realm AND to_ms IS NULL AND from_ms < @cutoff;
            """, connection))
        {
            setup.Parameters.AddWithValue("realm", realm);
            setup.Parameters.AddWithValue("cutoff", cutoff);
            await setup.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var read = new NpgsqlCommand("SELECT from_ms, to_ms, page_offset FROM identity.keycloak_event_checkpoint WHERE realm = @realm", connection);
        read.Parameters.AddWithValue("realm", realm);
        await using var reader = await read.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken) || await reader.IsDBNullAsync(1, cancellationToken))
        {
            return null;
        }

        return new(realm, reader.GetInt64(0), reader.GetInt64(1), reader.GetInt32(2));
    }

    public async Task<bool> CommitPageAsync(KeycloakSecurityEventCursor cursor, IReadOnlyList<KeycloakSecurityEvent> events, CancellationToken cancellationToken)
    {
        if (!string.Equals(cursor.Realm, realm, StringComparison.Ordinal) || events.Count > IKeycloakSecurityEventSource.PageSize)
        {
            throw new InvalidOperationException("Invalid security event checkpoint.");
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var locked = new NpgsqlCommand("SELECT from_ms, to_ms, page_offset FROM identity.keycloak_event_checkpoint WHERE realm = @realm FOR UPDATE", connection, transaction))
        {
            locked.Parameters.AddWithValue("realm", realm);
            await using var reader = await locked.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken) || await reader.IsDBNullAsync(1, cancellationToken)
                || reader.GetInt64(0) != cursor.FromMilliseconds || reader.GetInt64(1) != cursor.ToMilliseconds || reader.GetInt32(2) != cursor.Offset)
            {
                return false;
            }
        }

        foreach (var item in events)
        {
            if (!KeycloakAdminSecurityEventSource.IsSupportedType(item.Type) || !Guid.TryParse(item.Id, out var eventId)
                || item.OccurredAt.UtcDateTimeOffset.ToUnixTimeMilliseconds() < cursor.FromMilliseconds
                || item.OccurredAt.UtcDateTimeOffset.ToUnixTimeMilliseconds() > cursor.ToMilliseconds)
            {
                throw new InvalidOperationException("Invalid security event.");
            }

            await using var insert = new NpgsqlCommand("""
                INSERT INTO identity.keycloak_event_inbox (realm, event_id) VALUES (@realm, @id)
                ON CONFLICT DO NOTHING RETURNING event_id
                """, connection, transaction);
            insert.Parameters.AddWithValue("realm", realm);
            insert.Parameters.AddWithValue("id", eventId);
            if (await insert.ExecuteScalarAsync(cancellationToken) is null)
            {
                continue;
            }

            Guid? accountId = null;
            if (item.Subject is not null)
            {
                await using var lookup = new NpgsqlCommand("SELECT id FROM identity.user_account WHERE keycloak_subject_id = @subject", connection, transaction);
                lookup.Parameters.AddWithValue("subject", item.Subject);
                accountId = await lookup.ExecuteScalarAsync(cancellationToken) is Guid id ? id : null;
            }

            var draft = new AuditEventDraft(
                accountId ?? LoginAuditActors.Unknown,
                LoginAudit.UnspecifiedRole,
                item.Type switch
                {
                    "LOGIN_ERROR" => AuditActions.LoginFailure,
                    "LOGOUT" => AuditActions.LogoutSuccess,
                    "LOGOUT_ERROR" => AuditActions.LogoutFailure,
                    _ => "auth.account.lockout",
                },
                LoginAudit.EntityType,
                accountId,
                SubprojectId: null,
                DataClassification.Normal.Code,
                item.ClientIp,
                TraceId: null,
                [AuditChangeField.Value("source_event_id", null, item.Id),
                 AuditChangeField.Value("source_event_type", null, item.Type),
                 AuditChangeField.Value("source_occurred_at", null, item.OccurredAt.ToString())]);
            var receipt = await audit.AppendAsync(draft, transaction, cancellationToken);
            if (receipt.IsFailure)
            {
                throw new InvalidOperationException("Security event audit append failed.");
            }
        }

        var completed = events.Count < IKeycloakSecurityEventSource.PageSize;
        await using (var update = new NpgsqlCommand(completed
            ? "UPDATE identity.keycloak_event_checkpoint SET from_ms = @from, to_ms = NULL, page_offset = 0 WHERE realm = @realm"
            : "UPDATE identity.keycloak_event_checkpoint SET page_offset = @offset WHERE realm = @realm", connection, transaction))
        {
            update.Parameters.AddWithValue("realm", realm);
            if (completed)
            {
                update.Parameters.AddWithValue("from", Math.Max(0, cursor.ToMilliseconds - 300_000));
            }
            else
            {
                update.Parameters.AddWithValue("offset", checked(cursor.Offset + events.Count));
            }

            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
