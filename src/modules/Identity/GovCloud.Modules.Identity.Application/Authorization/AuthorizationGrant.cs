using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// One cell of the P060 matrix: role × resource × action, plus whether the role's own scope must cover the row.
/// </summary>
public readonly record struct AuthorizationGrant(
    string RoleCode,
    AuthorizationResourceType ResourceType,
    AuthorizationAction Action,
    bool RequiresExplicitScope,
    bool RequiresOwnResult)
{
    public AuthorizationPolicyGrant ToPolicyGrant() => new(RoleCode, ResourceType, Action, RequiresExplicitScope, RequiresOwnResult);

    public string PermissionCode => Action switch
    {
        AuthorizationAction.View => WellKnownPermissionCodes.RecordView,
        AuthorizationAction.Register => WellKnownPermissionCodes.RecordRegister,
        AuthorizationAction.Approve => WellKnownPermissionCodes.WorkflowApprove,
        AuthorizationAction.Export => WellKnownPermissionCodes.RecordExport,
        AuthorizationAction.ManageAccounts => WellKnownPermissionCodes.AccountManage,
        AuthorizationAction.ViewFinancialFields => WellKnownPermissionCodes.RecordViewFinancial,
        AuthorizationAction.ExportConfidential => WellKnownPermissionCodes.RecordExportConfidential,
        _ => throw new InvalidOperationException($"Authorization action '{Action}' has no permission code."),
    };
}
