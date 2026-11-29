using System.Text.Json;
using GovCloud.SharedKernel.Classification;
using RialMoney = GovCloud.SharedKernel.Money.Money;

namespace GovCloud.SharedKernel.Tests.Classification;

public sealed class FinancialFieldProjectionTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Guid RecordId = Guid.Parse("019a0620-0000-7000-8000-0000000000f1");

    [Fact]
    public void Catalog_is_the_single_financial_field_list()
    {
        Assert.Equal(
            [
                SensitiveFinancialFields.ContractAmount,
                SensitiveFinancialFields.PaymentAmount,
                SensitiveFinancialFields.GuaranteeAmount,
            ],
            SensitiveFinancialFields.Names);
        Assert.Equal(SensitiveFinancialFields.Names.Count, SensitiveFinancialFields.Names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Without_permission_the_dto_omits_amount_fields_and_values()
    {
        var source = Sample();
        var payload = FinancialFieldProjection.WithoutAmounts(source);
        var json = JsonSerializer.Serialize(payload, Json);

        Assert.Equal(RecordId, payload.Id);
        Assert.Equal("normal", payload.ClassificationCode);
        Assert.DoesNotContain(typeof(FinancialRecordDto).GetProperties(), property => property.Name.Contains("Amount", StringComparison.Ordinal));
        AssertNoAmounts(json);
        Assert.Contains("\"title\":", json, StringComparison.Ordinal);
        Assert.Contains("\"classificationCode\":\"normal\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void With_permission_the_dto_carries_the_three_amounts()
    {
        var payload = FinancialFieldProjection.WithAmounts(Sample());
        var json = JsonSerializer.Serialize(payload, Json);

        Assert.Equal(111.11m, payload.ContractAmount);
        Assert.Equal(222.22m, payload.PaymentAmount);
        Assert.Equal(333.33m, payload.GuaranteeAmount);
        Assert.Contains("\"contractAmount\":111.11", json, StringComparison.Ordinal);
        Assert.Contains("\"paymentAmount\":222.22", json, StringComparison.Ordinal);
        Assert.Contains("\"guaranteeAmount\":333.33", json, StringComparison.Ordinal);
        foreach (var name in SensitiveFinancialFields.Names)
        {
            Assert.DoesNotContain(name, json, StringComparison.Ordinal);
        }
    }

    private static void AssertNoAmounts(string json)
    {
        Assert.DoesNotContain("contractAmount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("paymentAmount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("guaranteeAmount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("111.11", json, StringComparison.Ordinal);
        Assert.DoesNotContain("222.22", json, StringComparison.Ordinal);
        Assert.DoesNotContain("333.33", json, StringComparison.Ordinal);
        Assert.DoesNotContain("null", json, StringComparison.Ordinal);
        foreach (var name in SensitiveFinancialFields.Names)
        {
            Assert.DoesNotContain(name, json, StringComparison.Ordinal);
        }
    }

    private static FinancialRecordSource Sample() =>
        new(
            RecordId,
            "قرارداد نمونه",
            DataClassification.Normal,
            new FinancialAmounts(RialMoney.FromRials(111.11m), RialMoney.FromRials(222.22m), RialMoney.FromRials(333.33m)));
}
