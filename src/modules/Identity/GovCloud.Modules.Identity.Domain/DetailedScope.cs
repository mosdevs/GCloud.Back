namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Fail-closed intersection: empty target set never expands to the candidate universe (ACC-06).
/// </summary>
public static class DetailedScope
{
    public static IReadOnlyList<DetailRef> Visible(
        ScopeKind kind,
        IReadOnlyList<Guid> targetIds,
        IReadOnlyList<DetailRef> universe)
    {
        ArgumentNullException.ThrowIfNull(targetIds);
        ArgumentNullException.ThrowIfNull(universe);

        if (targetIds.Count == 0)
        {
            return [];
        }

        var allowed = targetIds.ToHashSet();
        return universe
            .Where(item => item.Kind == kind && allowed.Contains(item.TargetId))
            .ToArray();
    }
}
