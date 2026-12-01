using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// Effective value for <see cref="GovCloud.SharedKernel.Persistence.Rls.RlsGucs.IsAuditor"/>.
/// True only for an active human who has an auditor program assignment and
/// <see cref="AuthorizationSubject.AuditorMissionActive"/>. Role presence alone is false.
/// </summary>
/// <remarks>
/// The runtime Identity lookup composes the subject with <see cref="AuthorizationSubjectComposer"/>
/// and Host copies this effective flag into each Coding request's RLS session.
/// Do not copy the auditor role code onto the setting by itself.
/// </remarks>
public static class AuditorRlsSession
{
    public static bool IsEffective(AuthorizationSubject? subject)
    {
        if (subject is null
            || !subject.IsActive
            || !subject.AuditorMissionActive
            || subject.UserAccountId == Guid.Empty
            || subject.Kind != AccountKindDto.Human)
        {
            return false;
        }

        return HasAuditorProgramScope(subject);
    }

    private static bool HasAuditorProgramScope(AuthorizationSubject subject)
    {
        var assignments = subject.Assignments;
        if (assignments is null)
        {
            return false;
        }

        for (var index = 0; index < assignments.Count; index++)
        {
            var assignment = assignments[index];
            if (assignment is null
                || !string.Equals(assignment.RoleCode, WellKnownRoleCodes.Auditor, StringComparison.Ordinal)
                || assignment.ScopeKind != ScopeKindDto.Program
                || !assignment.GrantsDetailedDataAccess)
            {
                continue;
            }

            var scopeIds = assignment.ScopeIds;
            if (scopeIds is null || scopeIds.Count == 0)
            {
                continue;
            }

            for (var scopeIndex = 0; scopeIndex < scopeIds.Count; scopeIndex++)
            {
                if (scopeIds[scopeIndex] != Guid.Empty)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
