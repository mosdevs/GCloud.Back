using GovCloud.SharedKernel.Money;
using MoneyAmount = GovCloud.SharedKernel.Money.Money;

namespace GovCloud.SharedKernel.Tests.Money;

public sealed class MoneyTests
{
    [Fact]
    public void FromRials_stores_exact_decimal_amount()
    {
        var money = MoneyAmount.FromRials(1_234_567.89m);

        Assert.Equal(1_234_567.89m, money.AmountInRials);
        Assert.Equal(1_234_567.89m, money.ToDisplayAmount(MoneyDisplayUnit.Rial));
    }

    [Fact]
    public void Constructor_rejects_more_than_two_fractional_digits()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => MoneyAmount.FromRials(1.001m));

        Assert.Equal("amountInRials", ex.ParamName);
    }

    [Theory]
    [InlineData(1_500_000, 2, 1.50)]
    [InlineData(1_234_567.89, 2, 1.23)]
    [InlineData(1_235_000, 2, 1.24)]
    [InlineData(500_000, 2, 0.50)]
    [InlineData(1_500_000, 0, 2)]
    public void ToDisplayAmount_million_rial_uses_away_from_zero(
        decimal rials,
        int scale,
        decimal expectedMillions)
    {
        var money = MoneyAmount.FromRials(rials);

        var display = money.ToDisplayAmount(MoneyDisplayUnit.MillionRial, scale);

        Assert.Equal(expectedMillions, display);
    }

    [Fact]
    public void Half_rial_toward_million_rounds_away_from_zero()
    {
        // 1_500_000 / 1_000_000 = 1.5 → away-from-zero at 0 decimals → 2
        // 500_000 / 1_000_000 = 0.5 → away-from-zero at 0 decimals → 1
        Assert.Equal(2m, MoneyAmount.FromRials(1_500_000m).ToDisplayAmount(MoneyDisplayUnit.MillionRial, 0));
        Assert.Equal(1m, MoneyAmount.FromRials(500_000m).ToDisplayAmount(MoneyDisplayUnit.MillionRial, 0));
        Assert.Equal(-2m, MoneyAmount.FromRials(-1_500_000m).ToDisplayAmount(MoneyDisplayUnit.MillionRial, 0));
    }

    [Fact]
    public void Add_and_subtract_keep_rial_precision()
    {
        var left = MoneyAmount.FromRials(100.10m);
        var right = MoneyAmount.FromRials(0.10m);

        Assert.Equal(MoneyAmount.FromRials(100.20m), left.Add(right));
        Assert.Equal(MoneyAmount.FromRials(100.00m), left.Subtract(right));
    }

    [Fact]
    public void Money_public_surface_does_not_expose_binary_floating_point()
    {
        var moneyType = typeof(MoneyAmount);
        var forbidden = new[] { typeof(float), typeof(double), typeof(float?), typeof(double?) };

        foreach (var property in moneyType.GetProperties())
        {
            Assert.DoesNotContain(property.PropertyType, forbidden);
        }

        foreach (var field in moneyType.GetFields())
        {
            Assert.DoesNotContain(field.FieldType, forbidden);
        }
    }
}
