using System.Text.RegularExpressions;

namespace GovCloud.Modules.Audit.Domain;

internal static partial class AuditTextRules
{
    public static bool IsToken(string value) => TokenPattern().IsMatch(value);

    public static bool IsFieldName(string value) => FieldNamePattern().IsMatch(value);

    public static bool IsTrace(string value) => TracePattern().IsMatch(value);

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    [GeneratedRegex("^[a-z][a-z0-9_.]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex FieldNamePattern();

    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex TracePattern();
}
