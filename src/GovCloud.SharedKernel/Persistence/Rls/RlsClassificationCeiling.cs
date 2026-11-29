namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Sanitizes the text stored in <see cref="RlsGucs.MaxClassification"/>.
/// Rank and the allowed vocabulary live in <see cref="GovCloud.SharedKernel.Classification.DataClassification"/>.
/// Unknown text is stored when it is a single safe line, and the read path treats it as a normal ceiling.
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
