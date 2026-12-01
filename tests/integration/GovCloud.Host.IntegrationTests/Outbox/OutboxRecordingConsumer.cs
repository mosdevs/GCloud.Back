using System.Collections.Concurrent;
using GovCloud.SharedKernel.Messaging;

namespace GovCloud.Host.IntegrationTests.Outbox;

public sealed class OutboxRecordingSink
{
    private readonly ConcurrentQueue<OutboxMessage> _messages = new();
    private readonly ConcurrentDictionary<Guid, int> _deliveries = new();

    public ConcurrentDictionary<Guid, string> HeaderTraces { get; } = new();

    public IReadOnlyCollection<OutboxMessage> Messages => _messages.ToArray();

    public int DeliveryCount(Guid messageId) =>
        _deliveries.TryGetValue(messageId, out var count) ? count : 0;

    public void RecordDelivery(Guid messageId) =>
        _deliveries.AddOrUpdate(messageId, 1, static (_, count) => count + 1);

    public void Record(OutboxMessage message)
    {
        _messages.Enqueue(message);

    }

    public async Task<OutboxMessage> WaitForMessageAsync(Guid messageId, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var match = _messages.FirstOrDefault(message => message.MessageId == messageId);
            if (match is not null)
            {
                return match;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Timed out waiting for outbox message '{messageId}'.");
    }
}
