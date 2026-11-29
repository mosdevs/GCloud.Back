using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application.Authorization;

/// <summary>
/// Builds the principal used by <see cref="AuthorizationDecisionService"/>.
/// Permanent assignments stay. Only additional grants that are active at the decision time are copied.
/// Machine accounts never receive those grants.
/// </summary>
public static class AuthorizationSubjectComposer
{
    /// <summary>
    /// Merges <paramref name="account"/> with grants and missions that belong to that account.
    /// <see cref="AuthorizationSubject.AuditorMissionActive"/> is true only when the merged assignments
    /// include the auditor role and at least one mission for this user is active at <paramref name="decisionTime"/>.
    /// </summary>
    public static AuthorizationSubject Compose(
        UserAccount account,
        IEnumerable<AdditionalAccessGrant> grants,
        IEnumerable<AuditorMission> missions,
        Instant decisionTime)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(grants);
        ArgumentNullException.ThrowIfNull(missions);

        var authenticated = UserAccountMapper.ToAuthenticatedAccount(account);
        var merged = new List<RoleAssignmentView>(authenticated.Roles);

        // Machine accounts stay on their permanent assignment. An extra grant must not widen them.
        if (account.Kind != AccountKind.Machine)
        {
            foreach (var grant in grants)
            {
                if (grant is null || grant.UserAccountId != account.Id || !grant.IsActiveAt(decisionTime))
                {
                    continue;
                }

                merged.Add(UserAccountMapper.ToAssignmentView(grant));
            }
        }

        var hasAuditorRole = false;
        for (var index = 0; index < merged.Count; index++)
        {
            if (string.Equals(merged[index].RoleCode, WellKnownRoleCodes.Auditor, StringComparison.Ordinal))
            {
                hasAuditorRole = true;
                break;
            }
        }

        var missionActive = false;
        if (hasAuditorRole)
        {
            foreach (var mission in missions)
            {
                if (mission is not null
                    && mission.UserAccountId == account.Id
                    && mission.IsActiveAt(decisionTime))
                {
                    missionActive = true;
                    break;
                }
            }
        }

        return new AuthorizationSubject(
            authenticated.UserAccountId,
            authenticated.Kind,
            IsActive: true,
            merged.ToArray(),
            AuditorMissionActive: hasAuditorRole && missionActive);
    }
}
