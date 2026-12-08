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

    public static AuthenticatedAccount ToAuthenticatedAccount(UserAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (account.IsDeleted || account.Status != AccountStatus.Active)
        {
            throw new InvalidOperationException("Only active, non-deleted accounts can become AuthenticatedAccount.");
        }

        var roles = account.Assignments
            .Where(assignment => !assignment.IsDeleted)
            .Select(ToAssignmentView)
            .ToArray();

        return new AuthenticatedAccount(
            account.Id,
            account.KeycloakSubjectId,
            account.DisplayName,
            (AccountKindDto)(int)account.Kind,
            roles,
            MfaRequired: account.RequiresMfa())
        { CanReadGlobalAudit = account.CanReadGlobalAudit };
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
            assignment.GrantsDetailedDataAccess,
            assignment.Version);
    }

    public static RoleAssignmentView ToAssignmentView(AdditionalAccessGrant grant)
    {
        ArgumentNullException.ThrowIfNull(grant);

        return new RoleAssignmentView(
            grant.Id,
            grant.RoleDefinitionId,
            grant.RoleCode,
            grant.RequiresExplicitScope,
            (ScopeKindDto)(int)grant.ScopeKind,
            grant.ScopeIds,
            grant.GrantsDetailedDataAccess);
    }
}
