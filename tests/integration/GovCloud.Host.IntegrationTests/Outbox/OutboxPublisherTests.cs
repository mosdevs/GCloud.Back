using System.Net;
using System.Net.Http.Json;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Time;
using Npgsql;

namespace GovCloud.Host.IntegrationTests.Outbox;

[Collection(OutboxCollection.Name)]
public sealed class OutboxPublisherTests(OutboxFixture fixture)
{
    [Fact]
    public async Task Rollback_does_not_publish_outbox_or_probe_row()
    {
        var before = fixture.Sink.Messages.Count;
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2024, 3, 20, 12, 0, 0, DateTimeKind.Utc)));
        var message = OutboxMessage.Create("probe.saved", """{"ok":true}""", "rollback-trace", clock);

        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var insertProbe = connection.CreateCommand())
        {
            insertProbe.Transaction = transaction;
            insertProbe.CommandText =
                $"""INSERT INTO "{OutboxFixture.ProbeSchema}".probe_item (id) VALUES (@id)""";
            var id = insertProbe.CreateParameter();
            id.ParameterName = "id";
            id.Value = message.MessageId;
            insertProbe.Parameters.Add(id);
            await insertProbe.ExecuteNonQueryAsync();
        }

        await OutboxWriter.InsertAsync(transaction, OutboxFixture.ProbeSchema, message);
        await transaction.RollbackAsync();

        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.Equal(before, fixture.Sink.Messages.Count);

        await using var verify = new NpgsqlConnection(fixture.PostgresConnectionString);
        await verify.OpenAsync();
        await using var count = verify.CreateCommand();
        count.CommandText =
            $"""
             SELECT COUNT(*)
             FROM "{OutboxFixture.ProbeSchema}".outbox_message
             WHERE message_id = @id
             """;
        var parameter = count.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = message.MessageId;
        count.Parameters.Add(parameter);
        Assert.Equal(0L, await count.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Commit_publishes_message_with_request_trace_id()
    {
        using var client = fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/_test/outbox");
        request.Headers.TryAddWithoutValidation("traceparent", "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01");

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<OutboxProbeResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.TraceId));

        var consumed = await fixture.Sink.WaitForMessageAsync(body.MessageId, TimeSpan.FromSeconds(45));
        Assert.Equal(body.MessageId, consumed.MessageId);
        Assert.Equal(body.TraceId, consumed.TraceId);
        Assert.Equal(body.TraceId, fixture.Sink.HeaderTraces[body.MessageId]);
        Assert.Equal("probe.saved", consumed.Type);

        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"""
             SELECT published_at IS NOT NULL
             FROM "{OutboxFixture.ProbeSchema}".outbox_message
             WHERE message_id = @id
             """;
        var id = command.CreateParameter();
        id.ParameterName = "id";
        id.Value = body.MessageId;
        command.Parameters.Add(id);
        var published = Assert.IsType<bool>(await command.ExecuteScalarAsync());
        Assert.True(published);
    }

    [Fact]
    public async Task Duplicate_delivery_is_ignored_by_consumer_guard()
    {
        using var client = fixture.Factory.CreateClient();
        using var response = await client.PostAsync("/_test/outbox", null);
        var body = await response.Content.ReadFromJsonAsync<OutboxProbeResponse>();
        Assert.NotNull(body);
        await fixture.Sink.WaitForMessageAsync(body.MessageId, TimeSpan.FromSeconds(45));

        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync();
        await using var reset = connection.CreateCommand();
        reset.CommandText =
            $"""
             UPDATE "{OutboxFixture.ProbeSchema}".outbox_message
             SET published_at = NULL
             WHERE message_id = @id
             """;
        var id = reset.CreateParameter();
        id.ParameterName = "id";
        id.Value = body.MessageId;
        reset.Parameters.Add(id);
        await reset.ExecuteNonQueryAsync();

        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (fixture.Sink.DeliveryCount(body.MessageId) < 2 && DateTime.UtcNow < deadline)
            await Task.Delay(100);
        Assert.True(fixture.Sink.DeliveryCount(body.MessageId) >= 2);

        Assert.Equal(1, fixture.Sink.Messages.Count(message => message.MessageId == body.MessageId));
    }

    [Fact]
    public async Task Unroutable_message_is_not_marked_published()
    {
        var message = OutboxMessage.Create("unknown." + Guid.NewGuid().ToString("N"), "{}", "unroutable", new FixedClock(Instant.FromUtc(DateTime.UtcNow)));
        await using var connection = new NpgsqlConnection(fixture.PostgresConnectionString);
        await connection.OpenAsync();
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            await OutboxWriter.InsertAsync(transaction, OutboxFixture.ProbeSchema, message);
            await transaction.CommitAsync();
        }
        var deadline = DateTime.UtcNow.AddSeconds(30);
        var attempts = 0;
        while (attempts == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
            await using var command = new NpgsqlCommand($"SELECT attempt_count FROM {OutboxFixture.ProbeSchema}.outbox_message WHERE message_id = @id", connection);
            command.Parameters.AddWithValue("id", message.MessageId);
            attempts = (int)(await command.ExecuteScalarAsync())!;
        }
        Assert.True(attempts > 0);
        await using var verify = new NpgsqlCommand($"SELECT published_at IS NULL FROM {OutboxFixture.ProbeSchema}.outbox_message WHERE message_id = @id", connection);
        verify.Parameters.AddWithValue("id", message.MessageId);
        Assert.True((bool)(await verify.ExecuteScalarAsync())!);
    }
}
