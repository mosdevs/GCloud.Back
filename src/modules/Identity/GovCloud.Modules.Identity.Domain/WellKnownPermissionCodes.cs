namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Stable permission codes. Display names are data and may be renamed without changing code.
/// </summary>
public static class WellKnownPermissionCodes
{
    public const string WorkflowApprove = "workflow.approve";
    public const string RecordView = "record.view";
    public const string RecordRegister = "record.register";
    public const string RecordExport = "record.export";
    public const string RecordViewFinancial = "record.view_financial";
    public const string RecordExportConfidential = "record.export_confidential";
    public const string AccountManage = "account.manage";
}
