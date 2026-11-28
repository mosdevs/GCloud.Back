using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class ContractorInvitationPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000f1");
    private static readonly Guid ContractA = Guid.Parse("019a0000-0000-7000-8000-0000000000f2");
    private static readonly Guid ContractB = Guid.Parse("019a0000-0000-7000-8000-0000000000f3");

    [Fact]
    public async Task Migration_creates_invitation_bytea_hash_and_outbox_without_plaintext_token_column()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT data_type
                FROM information_schema.columns
                WHERE table_schema = 'identity'
                  AND table_name = 'contractor_invitation'
                  AND column_name = 'token_hash'
                """;
            Assert.Equal("bytea", await command.ExecuteScalarAsync());
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT COUNT(*)
                FROM information_schema.columns
                WHERE table_schema = 'identity'
                  AND table_name = 'contractor_invitation'
                  AND column_name = 'token'
                """;
            Assert.Equal(0, Convert.ToInt32(await command.ExecuteScalarAsync()));
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT COUNT(*)
                FROM information_schema.columns
                WHERE table_schema = 'identity'
                  AND table_name = 'outbox_message'
                  AND column_name IN ('message_id', 'occurred_at', 'type', 'payload', 'trace_id', 'published_at', 'attempt_count')
                """;
            Assert.Equal(7, Convert.ToInt32(await command.ExecuteScalarAsync()));
        }
    }

    [Fact]
    public async Task USR02_accept_at_expiry_writes_rejected_outbox_and_no_user_account()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);
        var issueClock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc)));
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        IssuedContractorInvitation issued;
        await using (var context = CreateContext())
        {
            var service = CreateService(context, issueClock);
            issued = (await service.IssueAsync(
                new IssueContractorInvitation(
                    ActorId,
                    ContractA,
                    contractEnds,
                    "نامه-انقضا-پایدار",
                    "پیمانکار انقضا",
                    "kc-invite-expired",
                    "trace-expired"),
                CancellationToken.None)).Value;
        }

        await using (var context = CreateContext())
        {
            var expiredClock = new FixedClock(contractEnds);
            var service = CreateService(context, expiredClock);
            var accepted = await service.AcceptAsync(
                new AcceptContractorInvitation(issued.PlaintextToken, "trace-accept-expired"),
                CancellationToken.None);

            Assert.Equal(IdentityErrors.InvitationExpiredCode, accepted.Error.Code);
        }

        await using var read = CreateContext();
        var invitation = await read.ContractorInvitations.SingleAsync(row => row.Id == issued.InvitationId);
        Assert.Equal(InvitationStatus.Pending, invitation.Status);
        Assert.Null(invitation.UserAccountId);
        Assert.Equal(0, await read.UserAccounts.CountAsync(row => row.KeycloakSubjectId == "kc-invite-expired"));

        await using var connection = new NpgsqlConnection(fixture.ConnectionString);
        await connection.OpenAsync();
        await using var outbox = connection.CreateCommand();
        outbox.CommandText =
            """
            SELECT type, payload::text
            FROM identity.outbox_message
            WHERE type = 'identity.contractor.invitation.rejected'
            ORDER BY occurred_at DESC
            LIMIT 1
            """;
        await using var reader = await outbox.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(ContractorInvitationEventTypes.Rejected, reader.GetString(0));
        var payload = reader.GetString(1);
        Assert.Contains("\"reason\"", payload, StringComparison.Ordinal);
        Assert.Contains("expired", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("\"token\"", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task USR02_accept_before_expiry_creates_login_and_second_accept_is_used()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc)));
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        IssuedContractorInvitation issued;
        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock);
            issued = (await service.IssueAsync(
                new IssueContractorInvitation(
                    ActorId,
                    ContractA,
                    contractEnds,
                    "نامه-قبول-پایدار",
                    "پیمانکار قبول",
                    "kc-invite-ok",
                    null),
                CancellationToken.None)).Value;
        }

        AcceptedContractorInvitation accepted;
        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock);
            accepted = (await service.AcceptAsync(
                new AcceptContractorInvitation(issued.PlaintextToken, null),
                CancellationToken.None)).Value;
        }

        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock);
            var second = await service.AcceptAsync(
                new AcceptContractorInvitation(issued.PlaintextToken, null),
                CancellationToken.None);
            Assert.Equal(IdentityErrors.InvitationAlreadyUsedCode, second.Error.Code);
        }

        await using var read = CreateContext();
        var invitation = await read.ContractorInvitations.SingleAsync(row => row.Id == issued.InvitationId);
        Assert.Equal(InvitationStatus.Accepted, invitation.Status);
        Assert.Equal(accepted.UserAccountId, invitation.UserAccountId);

        var user = await read.UserAccounts
            .Include(account => account.Assignments)
            .SingleAsync(account => account.Id == accepted.UserAccountId);
        Assert.Equal("kc-invite-ok", user.KeycloakSubjectId);
        var assignment = Assert.Single(user.Assignments);
        Assert.Equal(WellKnownRoleCodes.ContractorUser, assignment.RoleCode);
        Assert.Equal(ScopeKind.Contract, assignment.ScopeKind);
        Assert.Equal([ContractA], assignment.ScopeIds);
        Assert.Equal(1, await read.UserAccounts.CountAsync(row => row.KeycloakSubjectId == "kc-invite-ok"));
    }

    [Fact]
    public async Task Second_contract_for_same_subject_fails_closed_without_second_login()
    {
        await new IdentityModuleMigrations().ApplyMigrationsAsync(fixture.ConnectionString);
        var clock = new FixedClock(Instant.FromUtc(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc)));
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        IssuedContractorInvitation first;
        IssuedContractorInvitation second;
        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock);
            first = (await service.IssueAsync(
                new IssueContractorInvitation(
                    ActorId,
                    ContractA,
                    contractEnds,
                    "نامه-الف",
                    "پیمانکار مشترک",
                    "kc-shared-subject",
                    null),
                CancellationToken.None)).Value;
            second = (await service.IssueAsync(
                new IssueContractorInvitation(
                    ActorId,
                    ContractB,
                    contractEnds,
                    "نامه-ب",
                    "پیمانکار مشترک",
                    "kc-shared-subject",
                    null),
                CancellationToken.None)).Value;
        }

        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock);
            Assert.True((await service.AcceptAsync(
                new AcceptContractorInvitation(first.PlaintextToken, null),
                CancellationToken.None)).IsSuccess);
        }

        await using (var context = CreateContext())
        {
            var service = CreateService(context, clock);
            var conflict = await service.AcceptAsync(
                new AcceptContractorInvitation(second.PlaintextToken, null),
                CancellationToken.None);
            Assert.Equal(IdentityErrors.DuplicateKeycloakSubjectCode, conflict.Error.Code);
        }

        await using var read = CreateContext();
        Assert.Equal(1, await read.UserAccounts.CountAsync(row => row.KeycloakSubjectId == "kc-shared-subject"));
        var pending = await read.ContractorInvitations.SingleAsync(row => row.Id == second.InvitationId);
        Assert.Equal(InvitationStatus.Pending, pending.Status);
        Assert.Null(pending.UserAccountId);
    }

    private static IContractorInvitationService CreateService(IdentityDbContext context, IClock clock)
    {
        context.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
        var store = new EfContractorInvitationStore(context, NullLogger<EfContractorInvitationStore>.Instance);
        return new ContractorInvitationService(
            clock,
            new FixedGracePolicy(0),
            new RoleDefinitionByCodeQuery(context),
            store,
            new SucceedingMfaEnrollment(),
            NullLogger<ContractorInvitationService>.Instance);
    }

    private sealed class SucceedingMfaEnrollment : IMfaEnrollmentSync
    {
        public Task<Result> ApplyAsync(
            AccountKind kind,
            string keycloakSubjectId,
            bool mfaRequired,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(keycloakSubjectId);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Result.Success());
        }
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

    private sealed class FixedGracePolicy(int days) : IContractorInvitationGracePolicy
    {
        public int PostContractGraceDays { get; } = days;
    }
}
