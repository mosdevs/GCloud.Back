namespace GovCloud.SharedKernel.Persistence;

/// <summary>
/// Canonical schema migration order from plan.md (tie-break for independent modules).
/// </summary>
public static class SchemaOrder
{
    public static readonly IReadOnlyList<string> Canonical =
    [
        "identity",
        "access",
        "audit",
        "coding",
        "workflow",
        "documents",
        "intake",
        "schedule",
        "delivery",
        "progress",
        "cost",
        "contract",
        "governance",
        "correspondence",
        "reporting",
        "kpi",
        "notification",
        "ai",
    ];

    public static int IndexOf(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        for (var i = 0; i < Canonical.Count; i++)
        {
            if (string.Equals(Canonical[i], schema, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return Canonical.Count;
    }
}
