using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

/// <summary>
/// Seeds permission definitions and the P055 <c>workflow.approve</c> grants.
/// System administrator is not in <see cref="PermissionCatalog.WorkflowApproveRoleCodes"/>.
/// </summary>
public static class IdentityPermissionSeeder
{
    public static async Task EnsureDefaultsAsync(
        IdentityDbContext context,
        IClock clock,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(clock);

        var existingPermissionCodes = await context.PermissionDefinitions
            .AsNoTracking()
            .Select(permission => permission.BusinessCode)
            .ToListAsync(cancellationToken);
        var existingPermissions = existingPermissionCodes.ToHashSet(StringComparer.Ordinal);

        var definitions = PermissionCatalog.CreateDefinitions(clock, IdentityRoleSeeder.SeedActorId);
        if (definitions.IsFailure)
        {
            throw new InvalidOperationException(definitions.Error.ToString());
        }

        PermissionDefinition? pendingWorkflowApprove = null;
        var added = false;
        foreach (var permission in definitions.Value)
        {
            if (existingPermissions.Contains(permission.Code))
            {
                continue;
            }

            context.PermissionDefinitions.Add(permission);
            added = true;
            if (string.Equals(permission.Code, WellKnownPermissionCodes.WorkflowApprove, StringComparison.Ordinal))
            {
                pendingWorkflowApprove = permission;
            }
        }

        var workflowApprove = pendingWorkflowApprove
            ?? await context.PermissionDefinitions.SingleAsync(
                permission => permission.BusinessCode == WellKnownPermissionCodes.WorkflowApprove,
                cancellationToken);

        var roleCodes = PermissionCatalog.WorkflowApproveRoleCodes.ToArray();
        var roles = await context.RoleDefinitions
            .Where(role => roleCodes.Contains(role.BusinessCode))
            .ToListAsync(cancellationToken);
        var rolesByCode = roles.ToDictionary(role => role.Code, StringComparer.Ordinal);

        var grants = PermissionCatalog.CreateWorkflowApproveGrants(
            clock,
            IdentityRoleSeeder.SeedActorId,
            rolesByCode,
            workflowApprove);
        if (grants.IsFailure)
        {
            throw new InvalidOperationException(grants.Error.ToString());
        }

        var existingGrantRoles = await context.RolePermissions
            .AsNoTracking()
            .Where(grant => grant.PermissionCode == WellKnownPermissionCodes.WorkflowApprove)
            .Select(grant => grant.RoleCode)
            .ToListAsync(cancellationToken);
        var existingGrants = existingGrantRoles.ToHashSet(StringComparer.Ordinal);

        foreach (var grant in grants.Value)
        {
            if (existingGrants.Contains(grant.RoleCode))
            {
                continue;
            }

            context.RolePermissions.Add(grant);
            added = true;
        }

        if (added)
        {
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}
