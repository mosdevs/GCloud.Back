using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application;

public static class UserAccountMapper
{
    public static UserAccountView ToView(UserAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);

        return new UserAccountView(
            account.Id,
            account.BusinessCode,
            account.KeycloakSubjectId,
            account.DisplayName,
            account.Assignments.Select(ToAssignmentView).ToArray());
    }

    public static RoleAssignmentView ToAssignmentView(RoleAssignment assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);

        return new RoleAssignmentView(
            assignment.Id,
            assignment.RoleDefinitionId,
            assignment.RoleCode,
            assignment.RequiresExplicitScope,
            (ScopeKindDto)(int)assignment.ScopeKind,
            assignment.ScopeIds,
            assignment.GrantsDetailedDataAccess);
    }
}
