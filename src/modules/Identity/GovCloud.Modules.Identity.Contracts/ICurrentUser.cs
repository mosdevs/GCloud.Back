namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Request-scoped principal enriched from the local Identity store, not from enlargeable JWT role claims.
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    AuthenticatedAccount? Account { get; }

    /// <summary>
    /// Optional token hints (stage 6 may use for system-admin path). Never treated as business roles.
    /// </summary>
    IReadOnlyList<string> TokenRoleHints { get; }
}
