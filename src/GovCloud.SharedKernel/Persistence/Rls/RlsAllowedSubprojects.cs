using System.Text;

namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Text form of <see cref="RlsGucs.AllowedSubprojects"/>.
/// PostgreSQL <c>uuid[]</c> input syntax, for example
/// <c>{019a0610-0000-7000-8000-0000000000a1,019a0610-0000-7000-8000-0000000000b2}</c>.
/// An empty list is an empty string, not <c>{}</c>.
/// Null, blank, and <c>{}</c> parse as no subprojects.
/// <c>govcloud.allowed_subproject_ids()</c> treats those the same way and returns no project rows.
/// </summary>
public static class RlsAllowedSubprojects
{
    public static string Format(IReadOnlyList<Guid> subprojectIds)
    {
        ArgumentNullException.ThrowIfNull(subprojectIds);
        if (subprojectIds.Count == 0)
        {
            return string.Empty;
        }

        var seen = new HashSet<Guid>();
        var builder = new StringBuilder();
        builder.Append('{');
        var written = 0;
        foreach (var id in subprojectIds)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("Subproject id is required.", nameof(subprojectIds));
            }

            if (!seen.Add(id))
            {
                continue;
            }

            if (written > 0)
            {
                builder.Append(',');
            }

            builder.Append(id.ToString("D"));
            written++;
        }

        builder.Append('}');
        return builder.ToString();
    }

    public static bool TryParse(string? literal, out IReadOnlyList<Guid> subprojectIds)
    {
        subprojectIds = [];
        if (string.IsNullOrWhiteSpace(literal))
        {
            return true;
        }

        var text = literal.Trim();
        if (text == "{}")
        {
            return true;
        }

        if (text.Length < 2 || text[0] != '{' || text[^1] != '}')
        {
            return false;
        }

        var body = text[1..^1];
        if (body.Length == 0)
        {
            return true;
        }

        var parts = body.Split(',');
        var ids = new List<Guid>(parts.Length);
        foreach (var part in parts)
        {
            if (!Guid.TryParse(part.Trim(), out var id) || id == Guid.Empty)
            {
                subprojectIds = [];
                return false;
            }

            ids.Add(id);
        }

        subprojectIds = ids;
        return true;
    }
}
