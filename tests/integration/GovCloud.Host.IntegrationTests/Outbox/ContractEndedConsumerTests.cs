using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;

namespace GovCloud.Host.IntegrationTests.Outbox;

public sealed class RecordingContractEndedHandler : IContractEndedHandler
{
    public ConcurrentDictionary<Guid, int> Attempts { get; } = new();
    public ConcurrentDictionary<Guid, string?> Traces { get; } = new();
    public ConcurrentDictionary<Guid, byte> FailOnce { get; } = new();

    public Task<Result<ContractEndedEffect>> HandleAsync(ContractEnded message, string? traceId, CancellationToken cancellationToken)
    {
        Attempts.AddOrUpdate(message.ContractId, 1, (_, count) => count + 1);
        if (FailOnce.TryRemove(message.ContractId, out _)) throw new InvalidOperationException("Transient test failure.");
        Traces[message.ContractId] = traceId;
        return Task.FromResult(Result.Success(new ContractEndedEffect(0, 0, 0, 0)));
    }
}

[Collection(OutboxCollection.Name)]
public sealed class ContractEndedConsumerTests(OutboxFixture fixture)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Consumer_handles_contract_and_retries_transient_failure(bool failOnce)
    {
        var contractId = Guid.NewGuid();
        if (failOnce) fixture.ContractHandler.FailOnce[contractId] = 0;
        var message = OutboxMessage.Create("contract.ended", JsonSerializer.Serialize(new ContractEnded { ContractId = contractId }),
            "contract-trace", new FixedClock(Instant.FromUtc(DateTime.UtcNow)));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:RabbitMq"] = fixture.RabbitMqConnectionString,
        }).Build();
        // The consumer creates its durable binding asynchronously at host startup.
        await using var connection = await new ConnectionFactory { Uri = new Uri(fixture.RabbitMqConnectionString) }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();
        await WaitUntilAsync(async () =>
        {
            var info = await channel.QueueDeclarePassiveAsync(ContractEndedConsumer.Queue);
            return info.ConsumerCount > 0;
        });
        await using var transport = new RabbitMqOutboxTransport(configuration);
        await transport.PublishAsync(message, CancellationToken.None);
        await WaitUntilAsync(() => Task.FromResult(fixture.ContractHandler.Traces.ContainsKey(contractId)));
        Assert.Equal("contract-trace", fixture.ContractHandler.Traces[contractId]);
        Assert.Equal(failOnce ? 2 : 1, fixture.ContractHandler.Attempts[contractId]);
        await WaitUntilAsync(async () => (await channel.QueueDeclarePassiveAsync(ContractEndedConsumer.Queue)).MessageCount == 0);
    }

    [Fact]
    public async Task Malformed_payload_moves_to_durable_dead_letter_queue()
    {
        await using var connection = await new ConnectionFactory { Uri = new Uri(fixture.RabbitMqConnectionString) }.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true));
        await WaitUntilAsync(async () => (await channel.QueueDeclarePassiveAsync(ContractEndedConsumer.Queue)).ConsumerCount > 0);
        await channel.BasicPublishAsync(RabbitMqOutboxTransport.Exchange, "contract.ended", true,
            new BasicProperties { Persistent = true, Type = RabbitMqOutboxTransport.EnvelopeType }, Encoding.UTF8.GetBytes("not-json"));
        BasicGetResult? rejected = null;
        await WaitUntilAsync(async () =>
        {
            rejected = await channel.BasicGetAsync(ContractEndedConsumer.DeadLetterQueue, autoAck: false);
            return rejected is not null;
        });
        Assert.Equal("not-json", Encoding.UTF8.GetString(rejected!.Body.Span));
        await channel.BasicAckAsync(rejected.DeliveryTag, false);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!await condition()) await Task.Delay(100, timeout.Token);
    }
}
