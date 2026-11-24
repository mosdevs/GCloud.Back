using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class IdentityPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000bb");
    private static readonly Guid SubprojectA = Guid.Parse("019a0000-0000-7000-8000-0000000000b1");
    private static readonly Guid SubprojectB = Guid.Parse("019a0000-0000-7000-8000-0000000000b2");

    [Fact]
    public async Task Identity_migrator_seeds_roles_and_persists_usr01_scopes()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);

        await using (var seedContext = CreateContext())
        {
            var roleCount = await seedContext.RoleDefinitions.CountAsync();
            Assert.True(roleCount >= RoleCatalog.Defaults.Count);
        }

        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 24, 15, 0, 0, DateTimeKind.Utc)));

        await using (var write = CreateContext())
        {
            write.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;

            var manager = await write.RoleDefinitions.SingleAsync(r => r.BusinessCode == WellKnownRoleCodes.SubprojectManager);
            var expert = await write.RoleDefinitions.SingleAsync(r => r.BusinessCode == WellKnownRoleCodes.ProjectControlPlanning);

            var user = UserAccount.Register(
                clock,
                ActorId,
                "persist-dual",
                "kc-persist-dual",
                "کاربر دو زیرپروژه").Value;

            Assert.True(user.AssignRole(clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
            Assert.True(user.AssignRole(clock, ActorId, expert, ScopeKind.Subproject, [SubprojectB]).IsSuccess);

            write.UserAccounts.Add(user);
            await write.SaveChangesAsync();
        }

        await using var read = CreateContext();
        var loaded = await read.UserAccounts
            .Include(account => account.Assignments)
            .SingleAsync(account => account.KeycloakSubjectId == "kc-persist-dual");

        Assert.Equal(2, loaded.Assignments.Count);
        Assert.Equal([SubprojectA], loaded.ScopeIdsFor(WellKnownRoleCodes.SubprojectManager, ScopeKind.Subproject));
        Assert.Equal([SubprojectB], loaded.ScopeIdsFor(WellKnownRoleCodes.ProjectControlPlanning, ScopeKind.Subproject));
        Assert.True(loaded.CanAccessDetailedData(ScopeKind.Subproject, SubprojectA));
        Assert.False(loaded.CanAccessDetailedData(ScopeKind.Subproject, Guid.Parse("019a0000-0000-7000-8000-00000000dead")));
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
