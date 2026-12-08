using System.Data.Common;
using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Time;
using Npgsql;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class NpgsqlKeycloakRevocationQueue(string connectionString) : IKeycloakRevocationQueue
{
    internal static async Task EnqueueAsync(DbTransaction transaction, Guid accountId, string subject, CancellationToken cancellationToken)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO identity.keycloak_revocation (user_account_id, subject, attempt_count, next_attempt_at)
            VALUES (@id, @subject, 0, clock_timestamp())
            ON CONFLICT (user_account_id) DO UPDATE SET completed_at = NULL, next_attempt_at = clock_timestamp(),
                attempt_count = identity.keycloak_revocation.attempt_count + 1
            """;
        Add(command, "id", accountId);
        Add(command, "subject", subject);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<KeycloakRevocationJob>> ClaimDueAsync(Instant now, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            WITH due AS (
                SELECT user_account_id FROM identity.keycloak_revocation
                WHERE completed_at IS NULL AND next_attempt_at <= @now AND attempt_count < 2147483647
                ORDER BY next_attempt_at LIMIT 20 FOR UPDATE SKIP LOCKED
            )
            UPDATE identity.keycloak_revocation q
            SET attempt_count = q.attempt_count + 1, next_attempt_at = @lease
            FROM due WHERE q.user_account_id = due.user_account_id
            RETURNING q.user_account_id, q.subject, q.attempt_count
            """, connection);
        command.Parameters.AddWithValue("now", now.UtcDateTimeOffset);
        command.Parameters.AddWithValue("lease", now.UtcDateTimeOffset.AddMinutes(5));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var jobs = new List<KeycloakRevocationJob>();
        while (await reader.ReadAsync(cancellationToken))
        {
            jobs.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2)));
        }

        return jobs;
    }

    public Task CompleteAsync(KeycloakRevocationJob job, CancellationToken cancellationToken) =>
        UpdateAsync(job, null, cancellationToken);

    public Task RetryAsync(KeycloakRevocationJob job, Instant nextAttempt, CancellationToken cancellationToken) =>
        UpdateAsync(job, nextAttempt, cancellationToken);

    public async Task<IAsyncDisposable?> AcquireLeaseAsync(KeycloakRevocationJob job, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@account, 814))", connection, transaction);
            command.Parameters.AddWithValue("account", job.UserAccountId.ToString());
            await command.ExecuteNonQueryAsync(cancellationToken);
            command.CommandText = "SELECT EXISTS(SELECT 1 FROM identity.keycloak_revocation WHERE user_account_id = @id AND attempt_count = @attempt AND completed_at IS NULL)";
            command.Parameters.Clear();
            command.Parameters.AddWithValue("id", job.UserAccountId);
            command.Parameters.AddWithValue("attempt", job.AttemptCount);
            if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!) return connection;
            await connection.DisposeAsync();
            return null;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private async Task UpdateAsync(KeycloakRevocationJob job, Instant? nextAttempt, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(nextAttempt is null
            ? "UPDATE identity.keycloak_revocation SET completed_at = clock_timestamp() WHERE user_account_id = @id AND attempt_count = @attempt AND completed_at IS NULL"
            : "UPDATE identity.keycloak_revocation SET next_attempt_at = @next WHERE user_account_id = @id AND attempt_count = @attempt AND completed_at IS NULL", connection);
        command.Parameters.AddWithValue("id", job.UserAccountId);
        command.Parameters.AddWithValue("attempt", job.AttemptCount);
        if (nextAttempt is Instant next)
        {
            command.Parameters.AddWithValue("next", next.UtcDateTimeOffset);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Add(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
