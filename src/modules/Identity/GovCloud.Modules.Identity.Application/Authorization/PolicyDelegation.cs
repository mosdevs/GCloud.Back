using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

public static class PolicyDelegation
{
    public static bool IsSpecialRole(string role) => role is WellKnownRoleCodes.SystemAdministrator
        or WellKnownRoleCodes.MachineAccount or WellKnownRoleCodes.Auditor or WellKnownRoleCodes.ContractorUser;

    public static bool RulesAllowed(IReadOnlyList<PolicyRuleInput>? rules) => rules is { Count: > 0 and <= 70 }
        && rules.All(r => r is not null)
        && rules.Select(r => (r.ResourceType, r.Action)).Distinct().Count() == rules.Count
        && rules.All(rule => Enum.IsDefined(rule.ResourceType) && Enum.IsDefined(rule.Action)
            && rule.Action != AuthorizationAction.ManageAccounts
            && rule.ResourceType != AuthorizationResourceType.UsersAndConfiguration
            && ((rule.ResourceType == AuthorizationResourceType.AuditLog && rule.Action == AuthorizationAction.Export)
                || AuthorizationMatrix.Grants.Any(g => !IsSpecialRole(g.RoleCode)
                    && g.ResourceType == rule.ResourceType && g.Action == rule.Action && !g.RequiresOwnResult))
            && !rule.RequiresOwnResult);
}
