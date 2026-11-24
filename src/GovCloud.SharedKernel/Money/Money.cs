namespace GovCloud.SharedKernel.Money;

/// <summary>
/// Exact monetary amount in Iranian rials. Persistence uses <c>numeric</c>; this type uses
/// <see cref="decimal"/> only — never <see cref="float"/> or <see cref="double"/> (FR-CST-06, ADR 0004).
/// </summary>
public readonly record struct Money : IComparable<Money>, IEquatable<Money>
{
    public const decimal RialsPerMillion = 1_000_000m;

    public const int RialScale = 2;

    public const int DefaultMillionRialDisplayScale = 2;

    public Money(decimal amountInRials)
    {
        if (GetScale(amountInRials) > RialScale)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amountInRials),
                amountInRials,
                $"Rial amounts allow at most {RialScale} fractional digits (numeric(24,2)).");
        }

        AmountInRials = amountInRials;
    }

    /// <summary>Canonical stored amount in rials.</summary>
    public decimal AmountInRials { get; }

    public static Money FromRials(decimal amountInRials) => new(amountInRials);

    public static Money Zero { get; } = new(0m);

    /// <summary>
    /// Converts to a display amount. Million-rial rounding follows ADR 0004
    /// (<see cref="MidpointRounding.AwayFromZero"/>).
    /// </summary>
    public decimal ToDisplayAmount(MoneyDisplayUnit unit, int decimalPlaces = DefaultMillionRialDisplayScale)
    {
        if (decimalPlaces < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(decimalPlaces), decimalPlaces, "Decimal places must be non-negative.");
        }

        return unit switch
        {
            MoneyDisplayUnit.Rial => AmountInRials,
            MoneyDisplayUnit.MillionRial => decimal.Round(
                AmountInRials / RialsPerMillion,
                decimalPlaces,
                MidpointRounding.AwayFromZero),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unknown money display unit."),
        };
    }

    public Money Add(Money other) => new(AmountInRials + other.AmountInRials);

    public Money Subtract(Money other) => new(AmountInRials - other.AmountInRials);

    public int CompareTo(Money other) => AmountInRials.CompareTo(other.AmountInRials);

    public bool Equals(Money other) => AmountInRials == other.AmountInRials;

    public override int GetHashCode() => AmountInRials.GetHashCode();

    public override string ToString() => AmountInRials.ToString("0.##") + " Rial";

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    private static byte GetScale(decimal value) =>
        (byte)((decimal.GetBits(value)[3] >> 16) & 0x7F);
}
