namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Opaque classification ceiling stored in <see cref="RlsGucs.MaxClassification"/>.
/// P062 chooses the vocabulary and the filter. This piece only rejects values that cannot round-trip as a single GUC.
/// </summary>
public static class RlsClassificationCeiling
{
    public const int MaxLength = 64;

    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
        {
            throw new ArgumentException($"Classification ceiling must be at most {MaxLength} characters.", nameof(value));
        }

        foreach (var character in trimmed)
        {
            if (char.IsControl(character))
            {
                throw new ArgumentException("Classification ceiling must not contain control characters.", nameof(value));
            }
        }

        return trimmed;
    }
}
