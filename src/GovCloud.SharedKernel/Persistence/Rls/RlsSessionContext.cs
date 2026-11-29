namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Caller values written with transaction-local <c>set_config</c> before project queries.
/// An empty <see cref="AllowedSubprojects"/> list is valid and fail-closed: project policies then match no rows.
/// </summary>
public sealed class RlsSessionContext
{
    public RlsSessionContext(
        Guid userId,
        IReadOnlyList<Guid> allowedSubprojects,
        string maxClassification,
        bool isAuditor = false)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id is required.", nameof(userId));
        }

        ArgumentNullException.ThrowIfNull(allowedSubprojects);
        UserId = userId;
        AllowedSubprojects = CopySubprojects(allowedSubprojects);
        MaxClassification = RlsClassificationCeiling.Normalize(maxClassification);
        IsAuditor = isAuditor;
    }

    public Guid UserId { get; }

    public IReadOnlyList<Guid> AllowedSubprojects { get; }

    public string MaxClassification { get; }

    /// <summary>From caller context. Omitted callers stay <c>false</c> until P063 applies a mission window.</summary>
    public bool IsAuditor { get; }

    public string UserIdSetting => UserId.ToString("D");

    public string AllowedSubprojectsSetting => RlsAllowedSubprojects.Format(AllowedSubprojects);

    public string IsAuditorSetting => IsAuditor ? "true" : "false";

    private static Guid[] CopySubprojects(IReadOnlyList<Guid> allowedSubprojects)
    {
        var copy = new Guid[allowedSubprojects.Count];
        for (var i = 0; i < allowedSubprojects.Count; i++)
        {
            var id = allowedSubprojects[i];
            if (id == Guid.Empty)
            {
                throw new ArgumentException("Subproject id is required.", nameof(allowedSubprojects));
            }

            copy[i] = id;
        }

        return copy;
    }
}
