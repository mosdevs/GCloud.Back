using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class RaciRoleCatalogTests(PersistencePostgresFixture fixture)
{
    [Fact]
    public async Task Catalog_uses_local_live_business_roles_and_excludes_technical_and_deleted_roles()
    {
        await using var db = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(fixture.MigratorConnectionString).Options);
        var clock = new SystemClock();
        var actor = Guid.NewGuid();
        var live = RoleDefinition.Create(clock, actor, "raci_" + Guid.NewGuid().ToString("N"),
            "نقش مسئولیت", true, [ScopeKind.Subproject]).Value;
        var deleted = RoleDefinition.Create(clock, actor, "raci_" + Guid.NewGuid().ToString("N"),
            "نقش حذف‌شده", true, [ScopeKind.Subproject]).Value;
        Assert.True(deleted.SoftDelete(clock.UtcNow, actor).IsSuccess);
        db.RoleDefinitions.AddRange(live, deleted);
        await db.SaveChangesAsync();

        var codes = await new RaciRoleCatalog(db).GetKnownCodesAsync();

        Assert.Contains(live.Code, codes);
        Assert.Contains(WellKnownRoleCodes.Supervisor, codes);
        Assert.Contains(WellKnownRoleCodes.ProjectControlPlanning, codes);
        Assert.DoesNotContain(deleted.Code, codes);
        Assert.DoesNotContain(WellKnownRoleCodes.SystemAdministrator, codes);
        Assert.DoesNotContain(WellKnownRoleCodes.MachineAccount, codes);
        Assert.DoesNotContain(WellKnownRoleCodes.Auditor, codes);
    }
}
