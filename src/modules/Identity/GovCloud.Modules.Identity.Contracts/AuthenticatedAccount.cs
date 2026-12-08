namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Active local account resolved after JWT validation. Built only for non-deleted, Active rows.
/// </summary>
public sealed record AuthenticatedAccount(
    Guid UserAccountId,
    string KeycloakSubjectId,
    string DisplayName,
    AccountKindDto Kind,
    IReadOnlyList<RoleAssignmentView> Roles,
    bool MfaRequired = false,
    bool AuditorMissionActive = false)
{
    public IReadOnlyList<AuthorizationPolicyGrant>? PolicyGrants { get; init; }
    public bool MfaSatisfied { get; init; }
    public bool CanReadGlobalAudit { get; init; }
}
