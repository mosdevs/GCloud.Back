using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

/// <summary>Versioned, transactional migration seed. Never restores an administrator's revoked policy.</summary>
public static class IdentityPolicySeeder
{
    public static async Task EnsureDefaultsAsync(IdentityDbContext db, IClock clock, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(901408201)", cancellationToken);
        var seeded = await db.Database.SqlQueryRaw<int>("SELECT version AS \"Value\" FROM identity.authorization_policy_seed WHERE version = 1")
            .AnyAsync(cancellationToken);
        if (seeded) return;

        var roles = await db.RoleDefinitions.ToDictionaryAsync(r => r.BusinessCode, cancellationToken);
        foreach (var grant in AuthorizationMatrix.Grants)
        {
            var rule = AuthorizationPolicyRule.Create(clock, IdentityRoleSeeder.SeedActorId,
                roles[grant.RoleCode].Id, (int)grant.ResourceType, (int)grant.Action, grant.RequiresOwnResult);
            if (rule.IsFailure) throw new InvalidOperationException(rule.Error.Code);
            db.AuthorizationPolicies.Add(rule.Value);
        }

        // Explicit technical export is separate from view; confidential export remains ungranted.
        db.AuthorizationPolicies.Add(AuthorizationPolicyRule.Create(clock, IdentityRoleSeeder.SeedActorId,
            roles[WellKnownRoleCodes.SystemAdministrator].Id,
            (int)AuthorizationResourceType.AuditLog, (int)AuthorizationAction.Export).Value);
        await db.SaveChangesAsync(cancellationToken);
        await db.Database.ExecuteSqlRawAsync("INSERT INTO identity.authorization_policy_seed(version) VALUES (1)", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
