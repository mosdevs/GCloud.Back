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

    /// <summary>
    /// Classification ceiling for a later filter (P062). Stored now and not used as a row predicate yet.
    /// </summary>
    public const string MaxClassification = "govcloud.max_classification";

    /// <summary>Auditor flag from caller context. <c>true</c> or <c>false</c>. Default when omitted is <c>false</c> (P063 owns the mission window).</summary>
    public const string IsAuditor = "govcloud.is_auditor";
}
