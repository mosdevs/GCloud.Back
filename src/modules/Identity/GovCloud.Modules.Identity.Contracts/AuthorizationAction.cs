namespace GovCloud.Modules.Identity.Contracts;

/// <summary>
/// Action asked of <see cref="IAuthorizationDecision"/>. Values match the stage-6 RBAC verbs
/// and the Identity permission codes (view, register, approve, export, manage users).
/// </summary>
public enum AuthorizationAction
{
    View = 1,
    Register = 2,
    Approve = 3,
    Export = 4,
    ManageAccounts = 5,
}
