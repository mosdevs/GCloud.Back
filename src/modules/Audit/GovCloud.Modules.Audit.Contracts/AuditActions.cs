namespace GovCloud.Modules.Audit.Contracts;

/// <summary>
/// Stable action tokens for mandatory stage-7 audit events (P071).
/// </summary>
public static class AuditActions
{
    public const string LoginSuccess = "auth.login.success";
    public const string LoginFailure = "auth.login.failure";
    public const string LogoutSuccess = "auth.logout.success";
    public const string LogoutFailure = "auth.logout.failure";
    public const string ConfidentialView = "record.view.confidential";
    public const string Change = "record.change";
    public const string Approve = "workflow.approve";
    public const string Return = "workflow.return";
    public const string Export = "record.export";
    public const string AccessChange = "access.change";
}
