namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Local principal for a decision. Assignments come from the Identity store.
/// This type has no token role claims; <see cref="ICurrentUser.TokenRoleHints"/> must not be copied here.
/// <see cref="IsActive"/> is false for a disabled or deleted account. <see cref="FromAccount"/> is only for an active account.
/// </summary>
public sealed record AuthorizationSubject(
    Guid UserAccountId,
    AccountKindDto Kind,
    bool IsActive,
    IReadOnlyList<RoleAssignmentView> Assignments)
{
    public static AuthorizationSubject FromAccount(AuthenticatedAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);

        return new AuthorizationSubject(
            account.UserAccountId,
            account.Kind,
            IsActive: true,
            account.Roles);
    }
}
