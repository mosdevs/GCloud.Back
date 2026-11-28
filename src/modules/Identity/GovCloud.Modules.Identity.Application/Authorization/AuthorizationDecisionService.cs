using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// Pure decision engine. The source of truth is <see cref="AuthorizationMatrix"/>, not RolePermission rows
/// and not JWT role claims. A starred assignment with an empty scope list grants nothing.
/// P061 does not run here (no RLS / SET LOCAL). P062 does not run here (no classification or financial redaction;
/// <see cref="AuthorizationAction.Export"/> stays denied). P063 does not run here (no expiring extra grant,
/// and the auditor mission window is not applied — an auditor with a program assignment may view).
/// Organization is not an attribute yet. This call is not an audit event (P071).
/// </summary>
public sealed class AuthorizationDecisionService : IAuthorizationDecision
{
    public AuthorizationDecision Authorize(
        AuthorizationSubject? subject,
        AuthorizationAction action,
        AuthorizationResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (subject is null || subject.UserAccountId == Guid.Empty)
        {
            return AuthorizationDecision.SubjectMissing;
        }

        if (!subject.IsActive)
        {
            return AuthorizationDecision.SubjectInactive;
        }

        if (!Enum.IsDefined(action) || !Enum.IsDefined(resource.Type) || !Enum.IsDefined(subject.Kind))
        {
            return AuthorizationDecision.Denied;
        }

        var assignments = subject.Assignments;
        if (assignments is null || assignments.Count == 0)
        {
            return AuthorizationDecision.Denied;
        }

        foreach (var assignment in assignments)
        {
            if (assignment is null || string.IsNullOrEmpty(assignment.RoleCode))
            {
                continue;
            }

            if (!RoleFitsAccount(subject.Kind, assignment.RoleCode))
            {
                continue;
            }

            if (!AuthorizationMatrix.TryGet(assignment.RoleCode, resource.Type, action, out var grant))
            {
                continue;
            }

            if (!ScopeAllows(assignment, grant, resource))
            {
                continue;
            }

            if (grant.RequiresOwnResult && !IsOwnResult(subject, resource))
            {
                continue;
            }

            return AuthorizationDecision.Allow;
        }

        return AuthorizationDecision.Denied;
    }

    private static bool RoleFitsAccount(AccountKindDto kind, string roleCode)
    {
        var machineRole = string.Equals(roleCode, WellKnownRoleCodes.MachineAccount, StringComparison.Ordinal);
        return kind switch
        {
            AccountKindDto.Human => !machineRole,
            AccountKindDto.Machine => machineRole,
            _ => false,
        };
    }

    private static bool ScopeAllows(
        RoleAssignmentView assignment,
        AuthorizationGrant grant,
        AuthorizationResource resource)
    {
        if (assignment.RequiresExplicitScope != grant.RequiresExplicitScope)
        {
            return false;
        }

        if (!assignment.GrantsDetailedDataAccess)
        {
            return false;
        }

        var scopeIds = assignment.ScopeIds;
        if (scopeIds is null || scopeIds.Count == 0)
        {
            return false;
        }

        if (grant.RequiresExplicitScope)
        {
            if (assignment.ScopeKind is not (ScopeKindDto.Subproject or ScopeKindDto.Contract))
            {
                return false;
            }
        }
        else if (assignment.ScopeKind != ScopeKindDto.Program)
        {
            return false;
        }

        var candidate = assignment.ScopeKind switch
        {
            ScopeKindDto.Program => resource.ProgramId,
            ScopeKindDto.Subproject => resource.SubprojectId,
            ScopeKindDto.Contract => resource.ContractId,
            _ => null,
        };

        if (candidate is not Guid scopeId || scopeId == Guid.Empty)
        {
            return false;
        }

        for (var index = 0; index < scopeIds.Count; index++)
        {
            if (scopeIds[index] == scopeId)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOwnResult(AuthorizationSubject subject, AuthorizationResource resource) =>
        resource.OwnerAccountId is Guid owner
        && owner != Guid.Empty
        && owner == subject.UserAccountId;
}
