using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class IdentityPermissionPersistenceTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Seeder_grants_workflow_approve_to_five_approver_roles_and_not_system_administrator()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);

        await using var context = CreateContext();
        var approve = WellKnownPermissionCodes.WorkflowApprove;
        var grants = await context.RolePermissions
            .Where(grant => grant.PermissionCode == approve)
            .Select(grant => grant.RoleCode)
            .ToListAsync();

        Assert.Equal(MfaRequirement.ApproverRoleCodes.Count, grants.Count);
        Assert.Equal(5, grants.Count);
        Assert.Equal(
            MfaRequirement.ApproverRoleCodes.OrderBy(code => code, StringComparer.Ordinal),
            grants.OrderBy(code => code, StringComparer.Ordinal));
        Assert.DoesNotContain(WellKnownRoleCodes.SystemAdministrator, grants);

        var adminId = await context.RoleDefinitions
            .Where(role => role.BusinessCode == WellKnownRoleCodes.SystemAdministrator)
            .Select(role => role.Id)
            .SingleAsync();
        Assert.Equal(
            0,
            await context.RolePermissions.CountAsync(grant =>
                grant.RoleDefinitionId == adminId && grant.PermissionCode == approve));

        await IdentityPermissionSeeder.EnsureDefaultsAsync(context, new SystemClock());

        Assert.Equal(5, await context.RolePermissions.CountAsync(grant => grant.PermissionCode == approve));
        Assert.Equal(
            PermissionCatalog.Definitions.Count,
            await context.PermissionDefinitions.CountAsync());
        Assert.Equal(
            0,
            await context.RolePermissions.CountAsync(grant =>
                grant.RoleDefinitionId == adminId && grant.PermissionCode == approve));
    }

    private IdentityDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(
                fixture.ConnectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(IdentityModuleMigrations).Assembly.GetName().Name))
            .Options;
        return new IdentityDbContext(options);
    }
}
