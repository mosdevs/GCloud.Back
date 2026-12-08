using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Seed catalog for permission definitions and the P055 workflow.approve role link (plan stage 5).
/// The legacy link preserves the historical approver/MFA baseline; it is not the runtime policy.
/// Decisions consume stored role/resource/action policies loaded for each request, and do not read these rows.
/// </summary>
public static class PermissionCatalog
{
    public static IReadOnlyList<(string Code, string DisplayName)> Definitions { get; } =
    [
        (WellKnownPermissionCodes.WorkflowApprove, "تأیید گردش کار"),
        (WellKnownPermissionCodes.RecordView, "مشاهده"),
        (WellKnownPermissionCodes.RecordRegister, "ثبت"),
        (WellKnownPermissionCodes.RecordExport, "خروجی"),
        (WellKnownPermissionCodes.RecordViewFinancial, "مشاهده فیلد مالی"),
        (WellKnownPermissionCodes.RecordExportConfidential, "خروجی محرمانه"),
        (WellKnownPermissionCodes.AccountManage, "مدیریت کاربران"),
    ];

    /// <summary>
    /// Role codes that receive <see cref="WellKnownPermissionCodes.WorkflowApprove"/> in P055.
    /// Tied to <see cref="MfaRequirement.ApproverRoleCodes"/> so the list is not duplicated.
    /// </summary>
    public static IReadOnlyList<string> WorkflowApproveRoleCodes => MfaRequirement.ApproverRoleCodes;

    public static Result<IReadOnlyList<PermissionDefinition>> CreateDefinitions(IClock clock, Guid actorId)
    {
        ArgumentNullException.ThrowIfNull(clock);

        var permissions = new List<PermissionDefinition>(Definitions.Count);
        foreach (var (code, displayName) in Definitions)
        {
            var created = PermissionDefinition.Create(clock, actorId, code, displayName);
            if (created.IsFailure)
            {
                return Result.Failure<IReadOnlyList<PermissionDefinition>>(created.Error);
            }

            permissions.Add(created.Value);
        }

        return Result.Success<IReadOnlyList<PermissionDefinition>>(permissions);
    }

    public static Result<IReadOnlyList<RolePermission>> CreateWorkflowApproveGrants(
        IClock clock,
        Guid actorId,
        IReadOnlyDictionary<string, RoleDefinition> rolesByCode,
        PermissionDefinition workflowApprove)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(rolesByCode);
        ArgumentNullException.ThrowIfNull(workflowApprove);

        if (!string.Equals(
                workflowApprove.Code,
                WellKnownPermissionCodes.WorkflowApprove,
                StringComparison.Ordinal))
        {
            return Result.Failure<IReadOnlyList<RolePermission>>(IdentityErrors.PermissionCodeInvalid());
        }

        var grants = new List<RolePermission>(WorkflowApproveRoleCodes.Count);
        foreach (var roleCode in WorkflowApproveRoleCodes)
        {
            if (!rolesByCode.TryGetValue(roleCode, out var role))
            {
                throw new InvalidOperationException(
                    $"Permission seed requires role '{roleCode}' to exist before workflow.approve grants.");
            }

            var grant = RolePermission.Create(clock, actorId, role, workflowApprove);
            if (grant.IsFailure)
            {
                return Result.Failure<IReadOnlyList<RolePermission>>(grant.Error);
            }

            grants.Add(grant.Value);
        }

        return Result.Success<IReadOnlyList<RolePermission>>(grants);
    }
}
