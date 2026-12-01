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
        bool isAuditor = false,
        IReadOnlyList<Guid>? allowedPrograms = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id is required.", nameof(userId));
        }

        ArgumentNullException.ThrowIfNull(allowedSubprojects);
        UserId = userId;
        AllowedSubprojects = CopySubprojects(allowedSubprojects);
        AllowedPrograms = CopySubprojects(allowedPrograms ?? []);
        MaxClassification = RlsClassificationCeiling.Normalize(maxClassification);
        IsAuditor = isAuditor;
    }

    public Guid UserId { get; }

    public IReadOnlyList<Guid> AllowedSubprojects { get; }

    /// <summary>Explicit trusted program scopes; never inferred from an empty subproject list.</summary>
    public IReadOnlyList<Guid> AllowedPrograms { get; }

    public string MaxClassification { get; }

    /// <summary>
    /// Effective auditor status for this transaction. Set this from an active mission, not from role presence.
    /// Omitted callers stay <c>false</c>. <c>AuditorRlsSession.IsEffective</c> is the rule Host must use
    /// when the request pipeline starts applying <c>SET LOCAL</c>.
    /// </summary>
    public bool IsAuditor { get; }

    public string UserIdSetting => UserId.ToString("D");

    public string AllowedSubprojectsSetting => RlsAllowedSubprojects.Format(AllowedSubprojects);

    public string AllowedProgramsSetting => RlsAllowedSubprojects.Format(AllowedPrograms);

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
