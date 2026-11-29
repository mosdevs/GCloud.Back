namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// List and get-by-id filter for classified rows. A hidden row is absent, including when the caller knows the id.
/// This is the application filter. The lab table also applies a restrictive SQL policy for the same rule.
/// </summary>
public static class ClassifiedRecordAccess
{
    public static bool IsVisible(DataClassification row, DataClassification ceiling) => ceiling.Allows(row);

    public static IReadOnlyList<T> List<T>(
        IEnumerable<T> rows,
        DataClassification ceiling,
        Func<T, DataClassification> classification)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(classification);

        if (!ceiling.IsDefined)
        {
            return [];
        }

        var visible = new List<T>();
        foreach (var row in rows)
        {
            if (row is not null && ceiling.Allows(classification(row)))
            {
                visible.Add(row);
            }
        }

        return visible;
    }

    /// <summary>
    /// Returns the row only when the id matches and the ceiling allows it.
    /// A confidential id queried with a lower ceiling returns null, the same as a missing id.
    /// </summary>
    public static T? GetById<T>(
        IEnumerable<T> rows,
        Guid id,
        DataClassification ceiling,
        Func<T, Guid> idOf,
        Func<T, DataClassification> classification)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(idOf);
        ArgumentNullException.ThrowIfNull(classification);

        if (id == Guid.Empty || !ceiling.IsDefined)
        {
            return null;
        }

        foreach (var row in rows)
        {
            if (row is null || idOf(row) != id)
            {
                continue;
            }

            return ceiling.Allows(classification(row)) ? row : null;
        }

        return null;
    }
}
