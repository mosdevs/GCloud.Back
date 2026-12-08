using System.Data.Common;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

internal sealed class LocalAccountBySubjectQuery(
    IdentityDbContext dbContext,
    ILogger<LocalAccountBySubjectQuery> logger,
    IClock? clock = null) : ILocalAccountBySubjectQuery
{
    public async Task<LocalAccountLookup> FindAsync(string keycloakSubjectId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(keycloakSubjectId))
        {
            return LocalAccountLookup.Missing();
        }

        var subject = keycloakSubjectId.Trim();

        try
        {
            var account = await dbContext.UserAccounts
                .AsNoTracking()
                .IncludeDeleted()
                .Include(row => row.Assignments)
                .SingleOrDefaultAsync(
                    row => row.KeycloakSubjectId == subject,
                    cancellationToken);

            var lookup = LocalAccountLookupClassifier.Classify(account);
            if (lookup.Account is null || account is null)
            {
                return lookup;
            }

            var grants = await dbContext.AdditionalAccessGrants
                .Where(grant => grant.UserAccountId == account.Id)
                .ToListAsync(cancellationToken);
            var missions = await dbContext.AuditorMissions
                .Where(mission => mission.UserAccountId == account.Id)
                .ToListAsync(cancellationToken);
            var composedSubject = AuthorizationSubjectComposer.Compose(account, grants, missions, (clock ?? new SystemClock()).UtcNow);
            var roleIds = composedSubject.Assignments.Select(a => a.RoleDefinitionId).ToArray();
            var policies = await (from policy in dbContext.AuthorizationPolicies
                                  join role in dbContext.RoleDefinitions on policy.RoleDefinitionId equals role.Id
                                  where roleIds.Contains(role.Id) && role.IsActive
                                  select new GovCloud.Modules.Identity.Contracts.AuthorizationPolicyGrant(
                                      role.BusinessCode,
                                      (GovCloud.Modules.Identity.Contracts.AuthorizationResourceType)policy.ResourceType,
                                      (GovCloud.Modules.Identity.Contracts.AuthorizationAction)policy.Action,
                                      role.RequiresExplicitScope, policy.RequiresOwnResult, role.OwnerProgramId))
                .ToArrayAsync(cancellationToken);
            return LocalAccountLookup.Active(lookup.Account with
            {
                Roles = composedSubject.Assignments,
                AuditorMissionActive = composedSubject.AuditorMissionActive,
                PolicyGrants = policies,
                MfaRequired = MfaRequirement.AccountRequiresMfa(account.Kind, composedSubject.Assignments.Select(role => role.RoleCode))
                    || (account.Kind == AccountKind.Human && (account.CanReadGlobalAudit || composedSubject.Assignments.Any(a => a.RoleCode == WellKnownRoleCodes.SystemAdministrator)
                        || policies.Any(p => p.Action is GovCloud.Modules.Identity.Contracts.AuthorizationAction.Approve
                            or GovCloud.Modules.Identity.Contracts.AuthorizationAction.ManageAccounts
                            or GovCloud.Modules.Identity.Contracts.AuthorizationAction.Export
                            or GovCloud.Modules.Identity.Contracts.AuthorizationAction.ExportConfidential
                            or GovCloud.Modules.Identity.Contracts.AuthorizationAction.ViewFinancialFields))),
            });
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (InvalidOperationException exception)
        {
            // Duplicate KeycloakSubjectId violates the unique index contract; fail closed.
            logger.LogWarning(exception, "Local account lookup rejected because of an invalid store state.");
            return LocalAccountLookup.Unavailable();
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Local account lookup failed because the identity store is unavailable.");
            return LocalAccountLookup.Unavailable();
        }
    }
}
