using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class LocalAccountBySubjectQueryTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000ee");
    private static readonly Guid SubprojectA = Guid.Parse("019a0000-0000-7000-8000-0000000000e1");
    private static readonly Guid ProgramId = Guid.Parse("019a0000-0000-7000-8000-0000000000ff");

    [Fact]
    public async Task Runtime_lookup_composes_only_current_grants_and_missions_at_each_request()
    {
        var now = new SystemClock().UtcNow;
        var clock = new FixedClock(now);
        var ends = new Instant(now.UtcDateTimeOffset.AddMinutes(1));
        var subject = Guid.NewGuid().ToString("D");
        await using (var write = CreateContext())
        {
            var auditor = await write.RoleDefinitions.SingleAsync(role => role.BusinessCode == WellKnownRoleCodes.Auditor);
            var manager = await write.RoleDefinitions.SingleAsync(role => role.BusinessCode == WellKnownRoleCodes.SubprojectManager);
            var user = UserAccount.Register(clock, ActorId, "query-" + Guid.NewGuid().ToString("N"), subject, "دسترسی زمان‌دار").Value;
            Assert.True(user.AssignRole(clock, ActorId, auditor, ScopeKind.Program, [ProgramId]).IsSuccess);
            write.UserAccounts.Add(user);
            write.AdditionalAccessGrants.Add(AdditionalAccessGrant.Create(clock, ActorId, user.Id, manager, ScopeKind.Subproject, [SubprojectA], now, ends, "بررسی دوره‌ای").Value);
            write.AuditorMissions.Add(AuditorMission.Create(clock, ActorId, user.Id, now, ends, "مأموریت دوره‌ای").Value);
            await write.SaveChangesAsync();
        }

        await using var read = CreateContext();
        var inside = await new LocalAccountBySubjectQuery(read, NullLogger<LocalAccountBySubjectQuery>.Instance, clock).FindAsync(subject, CancellationToken.None);
        Assert.True(inside.Account!.AuditorMissionActive);
        Assert.True(inside.Account.MfaRequired);
        Assert.Equal(2, inside.Account.Roles.Count);
        Assert.True(AuthorizationSubject.FromAccount(inside.Account).AuditorMissionActive);

        var after = await new LocalAccountBySubjectQuery(read, NullLogger<LocalAccountBySubjectQuery>.Instance, new FixedClock(ends)).FindAsync(subject, CancellationToken.None);
        Assert.False(after.Account!.AuditorMissionActive);
        Assert.False(after.Account.MfaRequired);
        Assert.Equal(WellKnownRoleCodes.Auditor, Assert.Single(after.Account.Roles).RoleCode);
    }

    [Fact]
    public async Task FindAsync_returns_active_roles_and_rejects_disabled_soft_deleted_and_foreign_subjects()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);

        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 24, 17, 0, 0, DateTimeKind.Utc)));
        var activeSubject = $"kc-query-active-{Guid.NewGuid():N}";
        var disabledSubject = $"kc-query-disabled-{Guid.NewGuid():N}";
        var softDeletedSubject = $"kc-query-soft-{Guid.NewGuid():N}";
        var otherSubject = $"kc-query-other-{Guid.NewGuid():N}";

        await using (var write = CreateContext())
        {
            write.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;

            var manager = await write.RoleDefinitions.SingleAsync(r => r.BusinessCode == WellKnownRoleCodes.SubprojectManager);
            var auditor = await write.RoleDefinitions.SingleAsync(r => r.BusinessCode == WellKnownRoleCodes.Auditor);

            var active = UserAccount.Register(clock, ActorId, $"q-active-{Guid.NewGuid():N}"[..20], activeSubject, "فعال").Value;
            Assert.True(active.AssignRole(clock, ActorId, manager, ScopeKind.Subproject, [SubprojectA]).IsSuccess);
            Assert.True(active.AssignRole(clock, ActorId, auditor, ScopeKind.Program, [ProgramId]).IsSuccess);

            var disabled = UserAccount.Register(clock, ActorId, $"q-dis-{Guid.NewGuid():N}"[..16], disabledSubject, "غیرفعال").Value;
            Assert.True(disabled.Disable().IsSuccess);

            var softDeleted = UserAccount.Register(clock, ActorId, $"q-soft-{Guid.NewGuid():N}"[..17], softDeletedSubject, "حذف‌شده").Value;
            Assert.True(softDeleted.SoftDelete(clock.UtcNow, ActorId).IsSuccess);

            var other = UserAccount.Register(clock, ActorId, $"q-other-{Guid.NewGuid():N}"[..17], otherSubject, "دیگر").Value;
            Assert.True(other.AssignRole(clock, ActorId, auditor, ScopeKind.Program, [ProgramId]).IsSuccess);

            write.UserAccounts.AddRange(active, disabled, softDeleted, other);
            await write.SaveChangesAsync();

            var assignmentToDelete = active.Assignments.Single(a => a.RoleCode == WellKnownRoleCodes.SubprojectManager);
            Assert.True(assignmentToDelete.SoftDelete(clock.UtcNow, ActorId).IsSuccess);
            await write.SaveChangesAsync();
        }

        await using var read = CreateContext();
        var query = new LocalAccountBySubjectQuery(read, NullLogger<LocalAccountBySubjectQuery>.Instance);

        var activeLookup = await query.FindAsync(activeSubject, CancellationToken.None);
        Assert.Equal(LocalAccountLookupStatus.Active, activeLookup.Status);
        Assert.NotNull(activeLookup.Account);
        Assert.Equal([WellKnownRoleCodes.Auditor], activeLookup.Account.Roles.Select(r => r.RoleCode).ToArray());
        Assert.DoesNotContain(
            WellKnownRoleCodes.SubprojectManager,
            activeLookup.Account.Roles.Select(r => r.RoleCode));

        var missing = await query.FindAsync($"missing-{Guid.NewGuid():N}", CancellationToken.None);
        Assert.Equal(LocalAccountLookupStatus.Missing, missing.Status);

        var disabledLookup = await query.FindAsync(disabledSubject, CancellationToken.None);
        Assert.Equal(LocalAccountLookupStatus.Disabled, disabledLookup.Status);
        Assert.Null(disabledLookup.Account);

        var softLookup = await query.FindAsync(softDeletedSubject, CancellationToken.None);
        Assert.Equal(LocalAccountLookupStatus.Disabled, softLookup.Status);

        var otherLookup = await query.FindAsync(otherSubject, CancellationToken.None);
        Assert.Equal(LocalAccountLookupStatus.Active, otherLookup.Status);
        Assert.Equal([WellKnownRoleCodes.Auditor], otherLookup.Account!.Roles.Select(r => r.RoleCode).ToArray());
        Assert.DoesNotContain(activeSubject, otherLookup.Account.KeycloakSubjectId, StringComparison.Ordinal);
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
