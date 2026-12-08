using System.Data.Common;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.SharedKernel.Time;
using Npgsql;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class NpgsqlSingleSessionRevocation(string connectionString, IIdentityProviderAccounts provider, IAuditEventWriter audit, IClock clock)
{
    internal sealed record Job(Guid AccountId, string Subject, string SessionId, Guid RequestedBy, string? TraceId, int Attempt, Guid RequestId);

    internal static async Task EnqueueAsync(DbTransaction transaction, Guid accountId, string subject, string sessionId, Guid actor, string? traceId, CancellationToken ct)
    {
        await using var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO identity.single_session_revocation(user_account_id, subject, session_id, requested_by, trace_id)
            VALUES (@id,@subject,@session,@actor,@trace)
            ON CONFLICT(user_account_id, session_id) DO UPDATE
            SET completed_at = NULL, next_attempt_at = clock_timestamp(), requested_by = EXCLUDED.requested_by, trace_id = EXCLUDED.trace_id, request_id = gen_random_uuid(), attempt_count = 0
            """;
        Add(command, "id", accountId); Add(command, "subject", subject); Add(command, "session", sessionId); Add(command, "actor", actor); Add(command, "trace", (object?)traceId ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task ProcessDueAsync(CancellationToken ct)
    {
        foreach (var job in await ClaimAsync(ct))
        {
            try
            {
                var sessions = await provider.SessionsAsync(job.Subject, ct);
                var present = sessions.Any(s => s.Id == job.SessionId);
                if (present) await provider.RevokeSessionAsync(job.Subject, job.SessionId, ct);
                // A missing session is an idempotent completion, never a reason to revoke another session.
                await CompleteAsync(job, present ? "succeeded" : "already_absent", ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                var delay = TimeSpan.FromSeconds(Math.Min(900, 5 * Math.Pow(2, Math.Min(job.Attempt, 8))));
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(ct);
                await using var command = new NpgsqlCommand("UPDATE identity.single_session_revocation SET next_attempt_at = @next WHERE user_account_id = @id AND session_id = @session AND attempt_count = @attempt AND request_id = @request AND completed_at IS NULL", connection);
                BindJob(command, job); command.Parameters.AddWithValue("next", clock.UtcNow.UtcDateTimeOffset.Add(delay));
                await command.ExecuteNonQueryAsync(ct);
            }
        }
    }

    private async Task<IReadOnlyList<Job>> ClaimAsync(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            WITH due AS (
                SELECT user_account_id, session_id FROM identity.single_session_revocation
                WHERE completed_at IS NULL AND next_attempt_at <= @now AND attempt_count < 2147483647
                ORDER BY next_attempt_at LIMIT 20 FOR UPDATE SKIP LOCKED
            )
            UPDATE identity.single_session_revocation q SET attempt_count = q.attempt_count + 1, next_attempt_at = @lease
            FROM due WHERE q.user_account_id = due.user_account_id AND q.session_id = due.session_id
            RETURNING q.user_account_id, q.subject, q.session_id, q.requested_by, q.trace_id, q.attempt_count, q.request_id
            """, connection);
        command.Parameters.AddWithValue("now", clock.UtcNow.UtcDateTimeOffset);
        command.Parameters.AddWithValue("lease", clock.UtcNow.UtcDateTimeOffset.AddMinutes(5));
        await using var reader = await command.ExecuteReaderAsync(ct);
        var jobs = new List<Job>();
        while (await reader.ReadAsync(ct)) jobs.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetGuid(3), await reader.IsDBNullAsync(4, ct) ? null : reader.GetString(4), reader.GetInt32(5), reader.GetGuid(6)));
        return jobs;
    }

    private async Task CompleteAsync(Job job, string outcome, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var command = new NpgsqlCommand("UPDATE identity.single_session_revocation SET completed_at = @now WHERE user_account_id = @id AND session_id = @session AND attempt_count = @attempt AND request_id = @request AND completed_at IS NULL", connection, transaction);
        BindJob(command, job); command.Parameters.AddWithValue("now", clock.UtcNow.UtcDateTimeOffset);
        if (await command.ExecuteNonQueryAsync(ct) == 0) return;
        var result = await audit.AppendAsync(new AuditEventDraft(job.RequestedBy, LoginAudit.UnspecifiedRole, "auth.session.revoke", "identity.user_account", job.AccountId, null, "internal", null, job.TraceId, [AuditChangeField.Value("outcome", null, outcome)]), transaction, ct);
        if (result.IsFailure) throw new InvalidOperationException("Session revocation completion audit failed.");
        await transaction.CommitAsync(ct);
    }
    private static void BindJob(NpgsqlCommand command, Job job) { command.Parameters.AddWithValue("id", job.AccountId); command.Parameters.AddWithValue("session", job.SessionId); command.Parameters.AddWithValue("attempt", job.Attempt); command.Parameters.AddWithValue("request", job.RequestId); }
    private static void Add(DbCommand command, string name, object value) { var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value; command.Parameters.Add(parameter); }
}
