namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// Three-level classification (ACC-04): عادی / داخلی / محرمانه.
/// <see cref="Code"/> is the stable value stored on a row and accepted in <c>govcloud.max_classification</c>.
/// Persian names are display text and are also accepted when reading a ceiling.
/// Rank order is normal (1), internal (2), confidential (3). The default value is undefined and is not visible.
/// </summary>
public readonly record struct DataClassification : IComparable<DataClassification>
{
    public const string NormalCode = "normal";

    public const string InternalCode = "internal";

    public const string ConfidentialCode = "confidential";

    public static DataClassification Normal { get; } = new(1, NormalCode, "عادی");

    public static DataClassification Internal { get; } = new(2, InternalCode, "داخلی");

    public static DataClassification Confidential { get; } = new(3, ConfidentialCode, "محرمانه");

    public static IReadOnlyList<DataClassification> All { get; } = [Normal, Internal, Confidential];

    public byte Rank { get; }

    public string Code { get; } = string.Empty;

    public string PersianName { get; } = string.Empty;

    public bool IsDefined => Rank is >= 1 and <= 3;

    private DataClassification(byte rank, string code, string persianName)
    {
        Rank = rank;
        Code = code;
        PersianName = persianName;
    }

    /// <summary>
    /// True when this ceiling is high enough for <paramref name="row"/>.
    /// An undefined ceiling or an undefined row is not visible.
    /// </summary>
    public bool Allows(DataClassification row) => IsDefined && row.IsDefined && Rank >= row.Rank;

    public int CompareTo(DataClassification other) => Rank.CompareTo(other.Rank);

    public static bool TryParse(string? value, out DataClassification classification)
    {
        classification = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var token = value.Trim();
        if (Matches(token, Normal))
        {
            classification = Normal;
            return true;
        }

        if (Matches(token, Internal))
        {
            classification = Internal;
            return true;
        }

        if (Matches(token, Confidential))
        {
            classification = Confidential;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Session ceiling. Missing, blank, or unknown text is <see cref="Normal"/> so the caller cannot see internal or confidential rows.
    /// </summary>
    public static DataClassification ForSessionCeiling(string? value) =>
        TryParse(value, out var parsed) ? parsed : Normal;

    private static bool Matches(string token, DataClassification level) =>
        token.Equals(level.Code, StringComparison.OrdinalIgnoreCase)
        || token.Equals(level.PersianName, StringComparison.Ordinal);
}
