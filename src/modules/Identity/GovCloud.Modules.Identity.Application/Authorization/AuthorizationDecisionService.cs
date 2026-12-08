using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Classification;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// Pure decision engine. The source of truth is the request's trusted stored policy snapshot, not RolePermission rows
/// and not JWT role claims. A starred assignment with an empty scope list grants nothing.
/// P061 does not run here (no RLS / SET LOCAL). List and get classification filtering is
/// <see cref="ClassifiedRecordAccess"/>; amount omission is <see cref="FinancialFieldAccess"/>.
/// Export of a confidential resource is matched to <see cref="AuthorizationAction.ExportConfidential"/>
/// and does not follow <see cref="AuthorizationAction.Export"/>. Neither export action is in the base matrix.
/// Expiring extra access is applied only when <see cref="AuthorizationSubjectComposer"/> has already copied
/// the grants that are active at the decision time. An auditor assignment is skipped unless
/// <see cref="AuthorizationSubject.AuditorMissionActive"/> is true (half-open mission window).
/// Organization is not an attribute yet. Confidential view audit is
/// <see cref="ConfidentialViewAccess"/>, not this pure decision call.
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

        var confidentialExport = IsConfidentialExport(action, resource);
        var actionToMatch = confidentialExport ? AuthorizationAction.ExportConfidential : action;

        var assignments = subject.Assignments;
        if (assignments is null || assignments.Count == 0 || subject.PolicyGrants is null)
        {
            return confidentialExport
                ? AuthorizationDecision.ConfidentialExportDenied
                : AuthorizationDecision.Denied;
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

            if (string.Equals(assignment.RoleCode, WellKnownRoleCodes.Auditor, StringComparison.Ordinal)
                && !subject.AuditorMissionActive)
            {
                continue;
            }

            var matching = subject.PolicyGrants.Where(row => row.RoleCode == assignment.RoleCode
                && row.ResourceType == resource.Type && row.Action == actionToMatch).Take(2).ToArray();
            if (matching.Length != 1) continue;
            var grant = matching[0];
            if (!SpecialRoleAllows(subject, assignment.RoleCode, actionToMatch, resource.Type)
                || (!RoleCatalog.Defaults.Any(role => role.Code == assignment.RoleCode) && !grant.OwnerProgramId.HasValue)
                || (grant.OwnerProgramId.HasValue && grant.OwnerProgramId != resource.ProgramId)
                || (grant.OwnerProgramId.HasValue && IsSensitive(actionToMatch) && !subject.MfaSatisfied))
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

        return confidentialExport
            ? AuthorizationDecision.ConfidentialExportDenied
            : AuthorizationDecision.Denied;
    }

    private static bool IsConfidentialExport(AuthorizationAction action, AuthorizationResource resource)
    {
        if (action == AuthorizationAction.ExportConfidential)
        {
            return true;
        }

        if (action != AuthorizationAction.Export)
        {
            return false;
        }

        return DataClassification.TryParse(resource.ClassificationCode, out var classification)
            && classification == DataClassification.Confidential;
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
        AuthorizationPolicyGrant grant,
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

    private static bool IsSensitive(AuthorizationAction action) => action is AuthorizationAction.Approve
        or AuthorizationAction.ManageAccounts or AuthorizationAction.ViewFinancialFields
        or AuthorizationAction.Export or AuthorizationAction.ExportConfidential;

    private static bool SpecialRoleAllows(AuthorizationSubject subject, string role, AuthorizationAction action, AuthorizationResourceType type)
    {
        if (role == WellKnownRoleCodes.Auditor) return action == AuthorizationAction.View;
        if (role == WellKnownRoleCodes.SystemAdministrator) return type is AuthorizationResourceType.UsersAndConfiguration or AuthorizationResourceType.AuditLog;
        if (role == WellKnownRoleCodes.MachineAccount) return action is AuthorizationAction.View or AuthorizationAction.Register
            && type is not (AuthorizationResourceType.StrategicDashboard or AuthorizationResourceType.UsersAndConfiguration or AuthorizationResourceType.AuditLog or AuthorizationResourceType.ContractorEvaluation);

        // A custom role cannot be used as a second identity to escape a special account boundary.
        return RoleCatalog.Defaults.Any(r => r.Code == role)
            || !subject.Assignments.Any(a => a.RoleCode is WellKnownRoleCodes.SystemAdministrator or WellKnownRoleCodes.Auditor
                or WellKnownRoleCodes.MachineAccount or WellKnownRoleCodes.ContractorUser);
    }
}
