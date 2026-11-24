using System.Text;

namespace GovCloud.SharedKernel.Text;

/// <summary>
/// Single pure Persian/Arabic character normalizer for EF value converters and search indexes (DB-05, DIN-11).
/// Display text stays as the user typed it; persist a parallel normalized column for search.
/// </summary>
public static class PersianTextNormalization
{
    public const char PersianYeh = '\u06CC'; // ی
    public const char ArabicYeh = '\u064A'; // ي
    public const char PersianKeheh = '\u06A9'; // ک
    public const char ArabicKaf = '\u0643'; // ك
    public const char Tatweel = '\u0640'; // ـ
    public const char ZeroWidthNonJoiner = '\u200C'; // نیم‌فاصله

    /// <summary>
    /// Normalizes letters, ZWNJ, tatweel, and digits. Null becomes empty string.
    /// </summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(value.Length);
        var lastWasZwnj = false;

        foreach (var ch in value)
        {
            if (ch == Tatweel)
            {
                continue;
            }

            if (ch == ZeroWidthNonJoiner)
            {
                if (buffer.Length == 0 || lastWasZwnj)
                {
                    continue;
                }

                buffer.Append(ZeroWidthNonJoiner);
                lastWasZwnj = true;
                continue;
            }

            lastWasZwnj = false;
            buffer.Append(MapCharacter(ch));
        }

        if (buffer.Length > 0 && buffer[^1] == ZeroWidthNonJoiner)
        {
            buffer.Length--;
        }

        return buffer.ToString();
    }

    /// <summary>
    /// Digit-only mapping for numeric fields: Persian and Arabic-Indic digits → ASCII Latin.
    /// Other characters are left unchanged (no letter/ZWNJ rules).
    /// </summary>
    public static string NormalizeDigits(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            buffer.Append(MapDigitOrSelf(ch));
        }

        return buffer.ToString();
    }

    private static char MapCharacter(char ch)
    {
        return ch switch
        {
            ArabicYeh => PersianYeh,
            ArabicKaf => PersianKeheh,
            _ => MapDigitOrSelf(ch),
        };
    }

    private static char MapDigitOrSelf(char ch)
    {
        // Arabic-Indic digits U+0660..U+0669
        if (ch is >= '\u0660' and <= '\u0669')
        {
            return (char)('0' + (ch - '\u0660'));
        }

        // Extended Arabic-Indic / Persian digits U+06F0..U+06F9
        if (ch is >= '\u06F0' and <= '\u06F9')
        {
            return (char)('0' + (ch - '\u06F0'));
        }

        return ch;
    }
}
