using System.Text;
using System.Text.Json;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Host.IntegrationTests.Outbox;

public sealed class ContractEndedEnvelopeTests
{
    [Theory]
    [InlineData(null, "{}")]
    [InlineData("unsupported", "{}")]
    [InlineData("govcloud.outbox.v1", "not-json")]
    [InlineData("govcloud.outbox.v1", "{}")]
    public void Invalid_envelopes_are_rejected(string? type, string body) =>
        Assert.Throws<JsonException>(() => ContractEndedConsumer.Parse(type, Encoding.UTF8.GetBytes(body)));

    [Fact]
    public void Versioned_envelope_preserves_trace_and_payload()
    {
        var message = OutboxMessage.Create("contract.ended", JsonSerializer.Serialize(new { ContractId = Guid.NewGuid() }), "trace", new FixedClock(Instant.FromUtc(DateTime.UtcNow)));
        var parsed = ContractEndedConsumer.Parse(RabbitMqOutboxTransport.EnvelopeType, JsonSerializer.SerializeToUtf8Bytes(message));
        Assert.Equal(message, parsed);
    }
}
