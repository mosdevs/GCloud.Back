using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class ExtraAccessPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0633-0000-7000-8000-0000000000aa");
    private static readonly Guid ProgramId = Guid.Parse("019a0633-0000-7000-8000-0000000000a1");
    private static readonly Guid SubprojectA = Guid.Parse("019a0633-0000-7000-8000-0000000000b1");
    private static readonly DateTimeOffset At = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Additional_grant_and_auditor_mission_round_trip_and_expiry_denies_the_next_decision()
    {
        await using (var empty = CreateContext())
        {
            // The collection shares a database; unrelated scenarios may already have grants.
            // This scenario must start without its own account and verify its own rows below.
            Assert.False(await empty.UserAccounts.AnyAsync(account => account.BusinessCode == "p063-auditor"));
        }

        var createdAt = Instant.FromUtc(At.UtcDateTime);
        var clock = new FixedClock(createdAt);
        var validFrom = Instant.FromUtc(At.UtcDateTime);
        var grantUntil = Instant.FromUtc(At.AddDays(5).UtcDateTime);
        var missionUntil = Instant.FromUtc(At.AddDays(20).UtcDateTime);

        Guid userId;
        await using (var write = CreateContext())
        {
            write.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
            var auditorRole = await write.RoleDefinitions.SingleAsync(role => role.BusinessCode == WellKnownRoleCodes.Auditor);
            var managerRole = await write.RoleDefinitions.SingleAsync(role => role.BusinessCode == WellKnownRoleCodes.SubprojectManager);
            var user = UserAccount.Register(clock, ActorId, "p063-auditor", "kc-p063-auditor", "ممیز آزمون").Value;
            Assert.True(user.AssignRole(clock, ActorId, auditorRole, ScopeKind.Program, [ProgramId]).IsSuccess);
            var grant = AdditionalAccessGrant.Create(
                clock,
                ActorId,
                user.Id,
                managerRole,
                ScopeKind.Subproject,
                [SubprojectA],
                validFrom,
                grantUntil,
                "بررسی موقت مبلغ").Value;
            var mission = AuditorMission.Create(clock, ActorId, user.Id, validFrom, missionUntil, "ممیزی دوره جاری").Value;
            write.UserAccounts.Add(user);
            write.AdditionalAccessGrants.Add(grant);
            write.AuditorMissions.Add(mission);
            await write.SaveChangesAsync();
            userId = user.Id;
        }

        await using var read = CreateContext();
        var loaded = await read.UserAccounts.Include(account => account.Assignments)
            .SingleAsync(account => account.Id == userId);
        var grants = await read.AdditionalAccessGrants.Where(grant => grant.UserAccountId == userId).ToListAsync();
        var missions = await read.AuditorMissions.Where(mission => mission.UserAccountId == userId).ToListAsync();
        Assert.Single(grants);
        Assert.Single(missions);
        var duringTime = Instant.FromUtc(At.AddDays(1).UtcDateTime);
        var subject = AuthorizationSubjectComposer.Compose(loaded, grants, missions, duringTime) with
        { PolicyGrants = AuthorizationMatrix.Grants.Select(g => g.ToPolicyGrant()).ToArray() };
        var costA = new AuthorizationResource(
            AuthorizationResourceType.CostPayment,
            Guid.NewGuid(),
            ProgramId,
            SubprojectA);

        var decisions = new AuthorizationDecisionService();
        Assert.True(subject.AuditorMissionActive);
        Assert.Equal(AuthorizationDecision.Allow, decisions.Authorize(subject, AuthorizationAction.View, costA));
        Assert.Equal(AuthorizationDecision.Allow, decisions.Authorize(subject, AuthorizationAction.ViewFinancialFields, costA));
        Assert.True(AuditorRlsSession.IsEffective(subject));

        var afterGrant = AuthorizationSubjectComposer.Compose(loaded, grants, missions, grantUntil) with
        { PolicyGrants = subject.PolicyGrants };
        Assert.Equal(AuthorizationDecision.Allow, decisions.Authorize(afterGrant, AuthorizationAction.View, costA));
        Assert.Equal(AuthorizationDecision.Denied, decisions.Authorize(afterGrant, AuthorizationAction.ViewFinancialFields, costA));
        Assert.True(AuditorRlsSession.IsEffective(afterGrant));

        var afterMission = AuthorizationSubjectComposer.Compose(loaded, grants, missions, missionUntil) with
        { PolicyGrants = subject.PolicyGrants };
        Assert.False(afterMission.AuditorMissionActive);
        Assert.Equal(AuthorizationDecision.Denied, decisions.Authorize(afterMission, AuthorizationAction.View, costA));
        Assert.False(AuditorRlsSession.IsEffective(afterMission));

        await using (var tracked = CreateContext())
        {
            tracked.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
            var stored = await tracked.AdditionalAccessGrants.SingleAsync(grant => grant.UserAccountId == userId);
            Assert.True(stored.SoftDelete(missionUntil, ActorId).IsSuccess);
            await tracked.SaveChangesAsync();
        }

        await using var afterDelete = CreateContext();
        Assert.Empty(await afterDelete.AdditionalAccessGrants.Where(grant => grant.UserAccountId == userId).ToListAsync());
        Assert.Single(await afterDelete.AuditorMissions.Where(mission => mission.UserAccountId == userId).ToListAsync());

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        var roleId = await read.RoleDefinitions
            .Where(role => role.BusinessCode == WellKnownRoleCodes.SubprojectManager)
            .Select(role => role.Id)
            .SingleAsync();
        await using var badReason = new NpgsqlCommand(
            """
            INSERT INTO identity.additional_access_grant (
                id, user_account_id, role_definition_id, role_code, requires_explicit_scope,
                scope_kind, scope_ids, starts_at, expires_at, reason, business_code, created_at, created_by)
            VALUES (
                @id, @user_id, @role_id, 'subproject_manager', true,
                'Subproject', @scopes, @from, @to, '   ', @code, @from, @actor)
            """,
            connection);
        badReason.Parameters.AddWithValue("id", Guid.Parse("019a0633-0000-7000-8000-0000000000e1"));
        badReason.Parameters.AddWithValue("user_id", userId);
        badReason.Parameters.AddWithValue("role_id", roleId);
        badReason.Parameters.AddWithValue("actor", ActorId);
        badReason.Parameters.AddWithValue("scopes", new[] { SubprojectA });
        badReason.Parameters.AddWithValue("from", At.UtcDateTime);
        badReason.Parameters.AddWithValue("to", At.AddDays(1).UtcDateTime);
        badReason.Parameters.AddWithValue("code", "access-blank-reason");
        var denied = await Assert.ThrowsAsync<PostgresException>(() => badReason.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, denied.SqlState);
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
