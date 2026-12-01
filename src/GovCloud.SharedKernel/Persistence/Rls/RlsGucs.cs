namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Transaction-local custom settings applied with <c>set_config(name, value, true)</c>.
/// They end when the transaction commits or rolls back, so a pooled connection does not keep the previous caller.
/// </summary>
public static class RlsGucs
{
    /// <summary>Caller user id, UUID text (<c>D</c> format).</summary>
    public const string UserId = "govcloud.user_id";

    /// <summary>
    /// Allowed subproject ids. See <see cref="RlsAllowedSubprojects"/> for the text format.
    /// Empty or missing hides every project row.
    /// </summary>
    public const string AllowedSubprojects = "govcloud.allowed_subprojects";

    /// <summary>Explicit program ids for module policies that support program-scoped access.</summary>
    public const string AllowedPrograms = "govcloud.allowed_programs";

    /// <summary>
    /// Caller ceiling compared with the row classification (ACC-04).
    /// Stable codes are <c>normal</c>, <c>internal</c>, and <c>confidential</c>.
    /// Persian labels عادی، داخلی، and محرمانه are accepted. Missing or unknown text fails closed to normal.
    /// On <c>lab.lab_project_row</c> the restrictive policy ANDs this ceiling with subproject isolation.
    /// </summary>
    public const string MaxClassification = "govcloud.max_classification";

    /// <summary>
    /// Effective auditor flag. <c>true</c> or <c>false</c>. Default when omitted is <c>false</c>.
    /// This is the mission-window result, not "the caller has the auditor role".
    /// </summary>
    public const string IsAuditor = "govcloud.is_auditor";
}
