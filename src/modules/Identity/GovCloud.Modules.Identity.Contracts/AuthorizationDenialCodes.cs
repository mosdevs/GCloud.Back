namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Stable denial codes for <see cref="AuthorizationDecision"/>. Persian messages live on the decision values.
/// </summary>
public static class AuthorizationDenialCodes
{
    public const string SubjectMissing = "identity.authorization_subject_missing";

    public const string SubjectInactive = "identity.authorization_subject_inactive";

    public const string Denied = "identity.authorization_denied";

    public const string ConfidentialExportDenied = "identity.confidential_export_denied";
}
