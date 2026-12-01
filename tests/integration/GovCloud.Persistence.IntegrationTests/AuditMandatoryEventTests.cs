using System.Data;
using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Time;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class AuditMandatoryEventTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0710-0000-7000-8000-000000000001");
    private static readonly Guid EntityId = Guid.Parse("019a0710-0000-7000-8000-000000000002");

    [Theory]
    [InlineData(IsolationLevel.RepeatableRead)]
    [InlineData(IsolationLevel.Serializable)]
    public async Task Unsupported_caller_isolation_leaves_the_transaction_and_audit_store_untouched(IsolationLevel isolation)
    {
        await TruncateAsync();
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync(isolation);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Recorder().ApproveAsync(Draft("unsupported-isolation"), transaction));

        Assert.Contains("ReadCommitted", error.Message, StringComparison.Ordinal);
        await using var usable = new NpgsqlCommand("SELECT 1", connection, transaction);
        Assert.Equal(1, (int)(await usable.ExecuteScalarAsync() ?? -1));
        await transaction.CommitAsync();
        Assert.Empty(await LoadActionsAsync());
        Assert.Equal(0L, await CountQueueAsync());
    }

    [Fact]
    public async Task Approve_and_return_leave_rows_after_commit()
    {
        await TruncateAsync();
        var recorder = Recorder();
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var approve = await recorder.ApproveAsync(Draft("approve-trace"), transaction);
        var returned = await recorder.ReturnAsync(Draft("return-trace"), transaction);
        Assert.True(approve.IsSuccess, approve.IsFailure ? approve.Error.ToString() : string.Empty);
        Assert.True(returned.IsSuccess, returned.IsFailure ? returned.Error.ToString() : string.Empty);
        await transaction.CommitAsync();

        var actions = await LoadActionsAsync();
        Assert.Equal([AuditActions.Approve, AuditActions.Return], actions);
        Assert.Equal(2L, await CountQueueAsync());
    }

    [Fact]
    public async Task Enlisted_append_rolls_back_with_the_business_transaction()
    {
        await TruncateAsync();
        var recorder = Recorder();
        var eventId = Guid.Empty;
        await using (var connection = new NpgsqlConnection(fixture.AppConnectionString))
        {
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var receipt = await recorder.ApproveAsync(Draft("rollback-trace"), transaction);
            Assert.True(receipt.IsSuccess);
            eventId = receipt.Value.Id;
            await transaction.RollbackAsync();
        }

        await using var check = new NpgsqlConnection(fixture.AppConnectionString);
        await check.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM audit.events WHERE id = @id",
            check);
        command.Parameters.AddWithValue("id", eventId);
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync() ?? -1L));
        Assert.Equal(0L, await CountQueueForAsync(eventId));
    }

    private AuditOutcomeRecorder Recorder() =>
        new(
            new AuditEventWriter(
                new NpgsqlAuditEventStore(fixture.AppConnectionString),
                new FixedClock(Instant.FromUtc(new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc)))));

    private static AuditEventDraft Draft(string traceId) =>
        new(
            ActorId,
            "supervisor",
            "placeholder",
            "plan_progress",
            EntityId,
            Guid.Parse("019a0710-0000-7000-8000-000000000003"),
            DataClassification.Internal.Code,
            "198.51.100.10",
            traceId,
            []);

    private async Task TruncateAsync() => await fixture.ResetAuditChainAsync();

    private async Task<long> CountQueueAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM audit.siem_export_queue", connection);
        return (long)(await command.ExecuteScalarAsync() ?? -1L);
    }

    private async Task<long> CountQueueForAsync(Guid eventId)
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM audit.siem_export_queue WHERE event_id = @id",
            connection);
        command.Parameters.AddWithValue("id", eventId);
        return (long)(await command.ExecuteScalarAsync() ?? -1L);
    }

    private async Task<IReadOnlyList<string>> LoadActionsAsync()
    {
        await using var connection = new NpgsqlConnection(fixture.AppConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT action FROM audit.events ORDER BY chain_sequence",
            connection);
        await using var reader = await command.ExecuteReaderAsync();
        var actions = new List<string>();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString(0));
        }

        return actions;
    }
}
