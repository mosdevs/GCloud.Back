using GovCloud.Modules.Audit.Application;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Audit.Infrastructure.Persistence;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class Usr03AccountDeactivationPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-00000000f054");

    [Fact]
    public async Task USR03_deactivate_keeps_assignment_and_writes_deactivated_outbox()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc)));
        var subject = Guid.NewGuid().ToString("D");
        var subprojectId = Guid.NewGuid();
        var businessCode = $"usr03-{Guid.NewGuid():N}";

        Guid userId;
        Guid assignmentId;
        await using (var write = CreateContext())
        {
            write.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
            var role = await write.RoleDefinitions.SingleAsync(
                definition => definition.BusinessCode == WellKnownRoleCodes.SubprojectManager);
            var user = UserAccount.Register(clock, ActorId, businessCode, subject, "کاربر USR-03").Value;
            Assert.True(user.AssignRole(clock, ActorId, role, ScopeKind.Subproject, [subprojectId]).IsSuccess);
            write.UserAccounts.Add(user);
            await write.SaveChangesAsync();
            userId = user.Id;
            assignmentId = Assert.Single(user.Assignments).Id;
        }

        var revoker = new RecordingRevoker();
        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock, revoker);
            var result = await service.DeactivateAsync(
                new DeactivateUserAccount(ActorId, userId, "پایان دسترسی", "trace-usr03"),
                CancellationToken.None);
            Assert.True(result.IsSuccess);
            Assert.Equal([subject], revoker.Subjects);
        }

        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock, revoker);
            var second = await service.DeactivateAsync(
                new DeactivateUserAccount(ActorId, userId, null, null),
                CancellationToken.None);
            Assert.Equal(IdentityErrors.AccountDisabledCode, second.Error.Code);
        }

        Assert.Single(revoker.Subjects);

        await using var read = CreateContext();
        var loaded = await read.UserAccounts
            .Include(account => account.Assignments)
            .SingleAsync(account => account.Id == userId);
        Assert.Equal(AccountStatus.Disabled, loaded.Status);
        Assert.Equal(subject, loaded.KeycloakSubjectId);
        Assert.Null(loaded.DeletedAt);
        Assert.Null(loaded.DeletedBy);
        var assignment = Assert.Single(loaded.Assignments);
        Assert.Equal(assignmentId, assignment.Id);
        Assert.Equal(WellKnownRoleCodes.SubprojectManager, assignment.RoleCode);
        Assert.Equal(ScopeKind.Subproject, assignment.ScopeKind);
        Assert.Equal([subprojectId], assignment.ScopeIds);
        Assert.Null(assignment.DeletedAt);
        Assert.False(loaded.CanAccessDetailedData(ScopeKind.Subproject, subprojectId));

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT ua.status,
                       ua.deleted_at,
                       (SELECT COUNT(*)
                        FROM identity.role_assignment ra
                        WHERE ra.user_account_id = ua.id
                          AND ra.deleted_at IS NULL)
                FROM identity.user_account ua
                WHERE ua.id = @id
                """;
            var id = command.CreateParameter();
            id.ParameterName = "id";
            id.Value = userId;
            command.Parameters.Add(id);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(nameof(AccountStatus.Disabled), reader.GetString(0));
            Assert.True(await reader.IsDBNullAsync(1));
            Assert.Equal(1, Convert.ToInt32(reader.GetValue(2)));
            Assert.False(await reader.ReadAsync());
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT type, payload::text, trace_id
                FROM identity.outbox_message
                WHERE type = 'identity.user.deactivated'
                  AND payload->>'userAccountId' = @userId
                """;
            var user = command.CreateParameter();
            user.ParameterName = "userId";
            user.Value = userId.ToString("D");
            command.Parameters.Add(user);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(AccountDeactivationEventTypes.Deactivated, reader.GetString(0));
            var payload = reader.GetString(1);
            var traceId = reader.GetString(2);
            Assert.False(await reader.ReadAsync());
            Assert.Contains(subject, payload, StringComparison.Ordinal);
            Assert.Contains(ActorId.ToString("D"), payload, StringComparison.Ordinal);
            Assert.DoesNotContain("clientSecret", payload, StringComparison.Ordinal);
            Assert.DoesNotContain("access_token", payload, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("trace-usr03", traceId);
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT action, entity_id, change_summary::text
                FROM audit.events
                WHERE action = @action
                  AND entity_id = @entityId
                """;
            command.Parameters.AddWithValue("action", AuditActions.AccessChange);
            command.Parameters.AddWithValue("entityId", userId);
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(AuditActions.AccessChange, reader.GetString(0));
            Assert.Equal(userId, reader.GetGuid(1));
            var summary = reader.GetString(2);
            Assert.Contains("status", summary, StringComparison.Ordinal);
            Assert.DoesNotContain("پایان دسترسی", summary, StringComparison.Ordinal);
            Assert.False(await reader.ReadAsync());
        }
    }

    private IAccountDeactivationService CreateService(
        IdentityDbContext context,
        IClock clock,
        RecordingRevoker revoker)
    {
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
        var writer = new AuditEventWriter(new NpgsqlAuditEventStore(fixture.AppConnectionString), clock);
        var store = new EfUserAccountDeactivationStore(
            context,
            new AuditOutcomeRecorder(writer),
            NullLogger<EfUserAccountDeactivationStore>.Instance);
        return new AccountDeactivationService(
            clock,
            store,
            revoker,
            NullLogger<AccountDeactivationService>.Instance);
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

    private sealed class RecordingRevoker : IKeycloakSessionRevoker
    {
        public List<string> Subjects { get; } = [];

        public Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
        {
            Subjects.Add(keycloakSubjectId);
            return Task.CompletedTask;
        }
    }
}
