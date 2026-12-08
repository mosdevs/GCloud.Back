namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Local principal for a decision. Assignments come from the Identity store.
/// This type has no token role claims; <see cref="ICurrentUser.TokenRoleHints"/> must not be copied here.
/// <see cref="IsActive"/> is false for a disabled or deleted account. <see cref="FromAccount"/> is only for an active account.
/// The runtime lookup resolves additional grants and the current mission from the local store.
/// Domain-only mappings remain permanent-role-only and default the mission to false.
/// </summary>
public sealed record AuthorizationSubject(
    Guid UserAccountId,
    AccountKindDto Kind,
    bool IsActive,
    IReadOnlyList<RoleAssignmentView> Assignments,
    bool AuditorMissionActive = false)
{
    public IReadOnlyList<AuthorizationPolicyGrant>? PolicyGrants { get; init; }
    public bool MfaSatisfied { get; init; }

    /// <summary>
    /// Uses the effective local assignments and mission resolved for this request.
    /// </summary>
    public static AuthorizationSubject FromAccount(AuthenticatedAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);

        return new AuthorizationSubject(
            account.UserAccountId,
            account.Kind,
            IsActive: true,
            account.Roles,
            AuditorMissionActive: account.AuditorMissionActive)
        {
            PolicyGrants = account.PolicyGrants,
            MfaSatisfied = account.MfaSatisfied,
        };
    }
}
