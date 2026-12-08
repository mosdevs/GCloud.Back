using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;

namespace GovCloud.Modules.Identity.Application.Authorization;

public static class IdentityAdministration
{
    public static bool IsAdministrator(AuthorizationSubject? subject, Guid programId) =>
        programId != Guid.Empty && subject is { IsActive: true, Kind: AccountKindDto.Human, MfaSatisfied: true }
        && subject.Assignments.Any(a => a.RoleCode == WellKnownRoleCodes.SystemAdministrator
            && a.ScopeKind == ScopeKindDto.Program && a.ScopeIds.Contains(programId))
        && new AuthorizationDecisionService().Authorize(subject, AuthorizationAction.ManageAccounts,
            new AuthorizationResource(AuthorizationResourceType.UsersAndConfiguration, programId, ProgramId: programId)).IsAllowed;
}
