using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

public sealed record AuthorizationRlsScopes(IReadOnlyList<Guid> Subprojects, IReadOnlyList<Guid> Programs)
{
    /// <summary>Only scopes with an effective stored policy grant become database settings. Contract IDs are never subproject IDs.</summary>
    public static AuthorizationRlsScopes ForProjectResource(AuthorizationSubject subject, IAuthorizationDecision decisions, AuthorizationResourceType resourceType)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(decisions);
        var subprojects = new HashSet<Guid>();
        var programs = new HashSet<Guid>();
        foreach (var assignment in subject.Assignments)
        {
            if (assignment.ScopeKind is not (ScopeKindDto.Program or ScopeKindDto.Subproject) || !assignment.GrantsDetailedDataAccess)
            {
                continue;
            }

            if (!RoleCatalog.Defaults.Any(role => role.Code == assignment.RoleCode)
                && subject.Assignments.Any(role => PolicyDelegation.IsSpecialRole(role.RoleCode)))
            {
                continue;
            }

            var singleAssignment = subject with { Assignments = [assignment] };
            foreach (var id in assignment.ScopeIds)
            {
                if (id == Guid.Empty)
                {
                    continue;
                }

                var resource = new AuthorizationResource(resourceType, Guid.Empty,
                    ProgramId: assignment.ScopeKind == ScopeKindDto.Program ? id
                        : subject.PolicyGrants?.FirstOrDefault(g => g.RoleCode == assignment.RoleCode)?.OwnerProgramId,
                    SubprojectId: assignment.ScopeKind == ScopeKindDto.Subproject ? id : null);
                if (!decisions.Authorize(singleAssignment, AuthorizationAction.View, resource).IsAllowed
                    && !decisions.Authorize(singleAssignment, AuthorizationAction.Register, resource).IsAllowed
                    && !decisions.Authorize(singleAssignment, AuthorizationAction.Approve, resource).IsAllowed)
                {
                    continue;
                }

                (assignment.ScopeKind == ScopeKindDto.Program ? programs : subprojects).Add(id);
            }
        }

        return new(subprojects.OrderBy(id => id).ToArray(), programs.OrderBy(id => id).ToArray());
    }
}
