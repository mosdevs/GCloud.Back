namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Stable claim type names used after JWT validation. Business roles are never copied from enlargeable token claims.
/// </summary>
public static class GovCloudClaimTypes
{
    public const string Subject = "sub";
    public const string UserAccountId = "govcloud:user-account-id";
    public const string BusinessRole = "govcloud:business-role";
    public const string TokenRoleHint = "govcloud:token-role-hint";
}
