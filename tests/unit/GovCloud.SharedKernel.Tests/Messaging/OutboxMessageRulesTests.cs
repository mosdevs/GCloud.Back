using GovCloud.SharedKernel.Messaging;

namespace GovCloud.SharedKernel.Tests.Messaging;

public sealed class OutboxMessageRulesTests
{
    [Theory]
    [InlineData("probe.saved")]
    [InlineData("identity.user.deactivated")]
    public void ValidateType_accepts_dotted_lowercase_tokens(string type)
    {
        OutboxMessageRules.ValidateType(type);
    }

    [Theory]
    [InlineData("Probe.Saved")]
    [InlineData("probe")]
    [InlineData("probe..saved")]
    [InlineData("")]
    public void ValidateType_rejects_invalid_values(string type)
    {
        Assert.ThrowsAny<ArgumentException>(() => OutboxMessageRules.ValidateType(type));
    }

    [Theory]
    [InlineData("outbox_probe")]
    [InlineData("identity")]
    public void ValidateAndQuoteSchema_accepts_safe_names(string schema)
    {
        Assert.Equal("\"" + schema + "\"", OutboxMessageRules.ValidateAndQuoteSchema(schema));
    }

    [Theory]
    [InlineData("public")]
    [InlineData("pg_catalog")]
    [InlineData("information_schema")]
    [InlineData("BadSchema")]
    [InlineData("has-dash")]
    public void ValidateAndQuoteSchema_rejects_unsafe_names(string schema)
    {
        Assert.ThrowsAny<ArgumentException>(() => OutboxMessageRules.ValidateAndQuoteSchema(schema));
    }

    [Fact]
    public void ValidatePayload_requires_json_object()
    {
        OutboxMessageRules.ValidatePayload("""{"ok":true}""");
        Assert.ThrowsAny<ArgumentException>(() => OutboxMessageRules.ValidatePayload("[1]"));
        Assert.ThrowsAny<ArgumentException>(() => OutboxMessageRules.ValidatePayload("not-json"));
    }
}
