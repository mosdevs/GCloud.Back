namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Until BPMN stage 9 updates the list, MFA is required for pre-BPMN approver roles and external humans (SEC-01).
/// </summary>
public static class MfaRequirement
{
    public static IReadOnlyList<string> ApproverRoleCodes { get; } =
    [
        WellKnownRoleCodes.SubprojectManager,
        WellKnownRoleCodes.ProgramManager,
        WellKnownRoleCodes.Supervisor,
        WellKnownRoleCodes.ContractOwner,
        WellKnownRoleCodes.SteeringCommitteeMember,
    ];

    public static IReadOnlyList<string> ExternalRoleCodes { get; } =
    [
        WellKnownRoleCodes.ContractorUser,
        WellKnownRoleCodes.BeneficiaryRepresentative,
    ];

    public static bool RoleRequiresMfa(string roleCode)
    {
        if (string.IsNullOrWhiteSpace(roleCode))
        {
            return false;
        }

        return ApproverRoleCodes.Contains(roleCode, StringComparer.Ordinal)
            || ExternalRoleCodes.Contains(roleCode, StringComparer.Ordinal);
    }

    public static bool AccountRequiresMfa(AccountKind kind, IEnumerable<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);

        if (kind != AccountKind.Human)
        {
            return false;
        }

        return roleCodes.Any(RoleRequiresMfa);
    }
}
