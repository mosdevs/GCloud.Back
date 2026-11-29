using System.Text.RegularExpressions;

namespace GovCloud.SharedKernel.Persistence.Rls;

internal static partial class PostgresIdentifier
{
    public static string Require(string name, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!IdentifierPattern().IsMatch(name))
        {
            throw new ArgumentException(
                "PostgreSQL identifier must be a lowercase letter or underscore, then lowercase letters, digits, or underscores, at most 63 characters.",
                paramName);
        }

        return name;
    }

    public static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();
}
