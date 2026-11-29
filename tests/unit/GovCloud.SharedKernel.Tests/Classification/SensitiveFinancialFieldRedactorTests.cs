using GovCloud.SharedKernel.Classification;

namespace GovCloud.SharedKernel.Tests.Classification;

public sealed class SensitiveFinancialFieldRedactorTests
{
    [Fact]
    public void Redact_replaces_canonical_names_and_keeps_unrelated_keys()
    {
        var original = new List<KeyValuePair<string, object?>>
        {
            new("contract.amount", "CONTRACT-SECRET"),
            new("payment.amount", "PAYMENT-SECRET"),
            new("guarantee.amount", "GUARANTEE-SECRET"),
            new("title", "visible-title"),
            new("amount", "SAFE-AMOUNT"),
        };

        var redacted = SensitiveFinancialFieldRedactor.Redact(original);

        Assert.Equal("CONTRACT-SECRET", original[0].Value);
        Assert.DoesNotContain(redacted, pair => pair.Value as string == "CONTRACT-SECRET");
        Assert.DoesNotContain(redacted, pair => pair.Value as string == "PAYMENT-SECRET");
        Assert.DoesNotContain(redacted, pair => pair.Value as string == "GUARANTEE-SECRET");
        Assert.Equal(SensitiveFinancialFieldRedactor.RedactedValue, Value(redacted, "contract.amount"));
        Assert.Equal(SensitiveFinancialFieldRedactor.RedactedValue, Value(redacted, "PAYMENT.AMOUNT"));
        Assert.Equal("visible-title", Value(redacted, "title"));
        Assert.Equal("SAFE-AMOUNT", Value(redacted, "amount"));
    }

    [Fact]
    public void Redact_matches_compact_names_and_dotted_suffixes_only()
    {
        IReadOnlyDictionary<string, object?> state = new Dictionary<string, object?>
        {
            ["ContractAmount"] = "CAMEL-SECRET",
            ["paymentAmount"] = "PAY-SECRET",
            ["scope.guarantee.amount"] = "NESTED-SECRET",
            ["mycontract.amount"] = "KEEP-ME",
            ["notes"] = "یادداشت",
        };

        var redacted = SensitiveFinancialFieldRedactor.Redact(state);

        Assert.Equal(SensitiveFinancialFieldRedactor.RedactedValue, redacted["ContractAmount"]);
        Assert.Equal(SensitiveFinancialFieldRedactor.RedactedValue, redacted["paymentAmount"]);
        Assert.Equal(SensitiveFinancialFieldRedactor.RedactedValue, redacted["scope.guarantee.amount"]);
        Assert.Equal("KEEP-ME", redacted["mycontract.amount"]);
        Assert.Equal("یادداشت", redacted["notes"]);
        Assert.False(SensitiveFinancialFieldRedactor.IsSensitiveKey("amount"));
        Assert.True(SensitiveFinancialFieldRedactor.IsSensitiveKey("guarantee.amount"));
    }

    private static object? Value(IReadOnlyList<KeyValuePair<string, object?>> pairs, string key)
    {
        for (var index = 0; index < pairs.Count; index++)
        {
            if (string.Equals(pairs[index].Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return pairs[index].Value;
            }
        }

        return null;
    }
}
