using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging.Abstractions;

namespace GovCloud.Modules.Identity.Tests;

public sealed class ContractorInvitationServiceTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000e1");
    private static readonly Guid ContractId = Guid.Parse("019a0000-0000-7000-8000-0000000000e2");

    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public async Task Issue_with_past_contract_end_and_grace_zero_does_not_touch_store()
    {
        var mfa = new RecordingMfa();
        var store = new FakeStore();
        var service = CreateService(store, graceDays: 0, role: ContractorRole(), mfa: mfa);

        var result = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-سرویس",
                "پیمانکار",
                "kc-service-1",
                TraceId: "trace-1"),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.InvitationAlreadyExpiredCode, result.Error.Code);
        Assert.Equal(0, store.IssuedCount);
        Assert.Equal(0, mfa.Calls);
    }

    [Fact]
    public async Task Issue_applies_policy_grace_not_command_override()
    {
        var store = new FakeStore();
        var service = CreateService(store, graceDays: 3, role: ContractorRole());
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

        var result = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                contractEnds,
                "نامه-سرویس-۳",
                "پیمانکار",
                "kc-service-3",
                null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.GraceDaysApplied);
        Assert.Equal(
            Instant.FromUtc(new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc)),
            result.Value.ExpiresAt);
        Assert.Equal(1, store.IssuedCount);
        Assert.Equal(ContractorInvitationEventTypes.Issued, store.LastIssuedMessage!.Type);
        Assert.Contains(result.Value.PlaintextToken, store.LastIssuedMessage.Payload, StringComparison.Ordinal);
        OutboxMessageRules.ValidateType(ContractorInvitationEventTypes.Issued);
        OutboxMessageRules.ValidateType(ContractorInvitationEventTypes.Accepted);
        OutboxMessageRules.ValidateType(ContractorInvitationEventTypes.Rejected);
        OutboxMessageRules.ValidateType(ContractorInvitationEventTypes.Revoked);
    }

    [Fact]
    public async Task Accept_expired_records_reject_without_token_in_payload()
    {
        var store = new FakeStore();
        var role = ContractorRole();
        var service = CreateService(store, graceDays: 0, role);
        var contractEnds = Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        var issued = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                contractEnds,
                "نامه-انقضا",
                "پیمانکار",
                "kc-expired",
                null),
            CancellationToken.None);
        Assert.True(issued.IsSuccess);

        var expiredClock = new FixedClock(contractEnds);
        var expiredService = CreateService(store, graceDays: 0, role, expiredClock);
        var accepted = await expiredService.AcceptAsync(
            new AcceptContractorInvitation(issued.Value.PlaintextToken, "trace-exp"),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.InvitationExpiredCode, accepted.Error.Code);
        Assert.NotNull(store.LastAcceptanceDecision);
        Assert.Equal(AcceptanceDecisionKind.Reject, store.LastAcceptanceDecision!.Kind);
        Assert.Null(store.LastAcceptanceDecision.Account);
        Assert.Contains("\"reason\":\"expired\"", store.LastAcceptanceDecision.Message!.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("\"token\"", store.LastAcceptanceDecision.Message.Payload, StringComparison.Ordinal);
        Assert.Equal(ContractorInvitationEventTypes.Rejected, store.LastAcceptanceDecision.Message.Type);
    }

    [Fact]
    public async Task Accept_success_returns_single_contractor_scoped_account()
    {
        var store = new FakeStore();
        var service = CreateService(store, graceDays: 0, ContractorRole());
        var issued = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-قبول",
                "پیمانکار",
                "kc-accept",
                null),
            CancellationToken.None);

        var accepted = await service.AcceptAsync(
            new AcceptContractorInvitation(issued.Value.PlaintextToken, null),
            CancellationToken.None);

        Assert.True(accepted.IsSuccess);
        Assert.Equal(AcceptanceDecisionKind.Succeed, store.LastAcceptanceDecision!.Kind);
        var account = store.LastAcceptanceDecision.Account!;
        Assert.Equal(WellKnownRoleCodes.ContractorUser, Assert.Single(account.Assignments).RoleCode);
        Assert.True(account.CanAccessDetailedData(ScopeKind.Contract, ContractId));
        Assert.DoesNotContain("\"token\"", store.LastAcceptanceDecision.Message!.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Accept_malformed_or_unknown_token_skips_store()
    {
        var store = new FakeStore();
        var service = CreateService(store, graceDays: 0, ContractorRole());

        var malformed = await service.AcceptAsync(new AcceptContractorInvitation("not-a-token", null), CancellationToken.None);
        Assert.Equal(IdentityErrors.InvitationNotFoundCode, malformed.Error.Code);
        Assert.Equal(0, store.AcceptanceCalls);

        var unknown = await service.AcceptAsync(
            new AcceptContractorInvitation("AQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQEBAQE", null),
            CancellationToken.None);
        // Fake store returns not found when no pending invitation matches.
        Assert.Equal(IdentityErrors.InvitationNotFoundCode, unknown.Error.Code);
        Assert.Equal(1, store.AcceptanceCalls);
    }

    [Fact]
    public async Task Accept_without_contractor_role_skips_store()
    {
        var store = new FakeStore();
        var service = CreateService(store, graceDays: 0, role: null);

        var issuedDomain = ContractorInvitation.Issue(
            _clock,
            ActorId,
            ContractId,
            Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
            "نامه-نقش",
            "پیمانکار",
            "kc-role-missing",
            0).Value;

        var accepted = await service.AcceptAsync(
            new AcceptContractorInvitation(issuedDomain.PlaintextToken, null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.ContractorRoleMissingCode, accepted.Error.Code);
        Assert.Equal(0, store.AcceptanceCalls);
    }

    [Fact]
    public async Task Revoke_payload_has_no_token()
    {
        var store = new FakeStore();
        var service = CreateService(store, graceDays: 0, ContractorRole());
        var issued = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-ابطال",
                "پیمانکار",
                "kc-revoke",
                null),
            CancellationToken.None);

        var revoked = await service.RevokeAsync(
            new RevokeContractorInvitation(issued.Value.InvitationId, ActorId, "trace-rev"),
            CancellationToken.None);

        Assert.True(revoked.IsSuccess);
        Assert.Equal(ContractorInvitationEventTypes.Revoked, store.LastRevokedMessage!.Type);
        Assert.DoesNotContain("\"token\"", store.LastRevokedMessage.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Issue_mfa_failure_does_not_commit()
    {
        var mfa = new RecordingMfa { Failure = IdentityErrors.MfaMarkerUnavailable() };
        var store = new FakeStore(mfa);
        var service = CreateService(store, graceDays: 0, role: ContractorRole(), mfa: mfa);

        var result = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-عامل",
                "پیمانکار",
                "kc-mfa-fail",
                null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.MfaMarkerUnavailableCode, result.Error.Code);
        Assert.Equal(0, store.IssuedCount);
        Assert.Equal(1, mfa.Calls);
        Assert.Equal(AccountKind.Human, mfa.LastKind);
        Assert.True(mfa.LastRequired);
        Assert.Equal(-1, store.CallsAtIssueCommit);
    }

    [Fact]
    public async Task Issue_marks_mfa_required_before_commit()
    {
        var mfa = new RecordingMfa();
        var store = new FakeStore(mfa);
        var service = CreateService(store, graceDays: 0, role: ContractorRole(), mfa: mfa);

        var result = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-نشان",
                "پیمانکار",
                "kc-mfa-order",
                null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, store.CallsAtIssueCommit);
        Assert.True(mfa.LastRequired);
        Assert.Equal("kc-mfa-order", mfa.LastSubject);
    }

    [Fact]
    public async Task Accept_syncs_mfa_required_after_commit()
    {
        var mfa = new RecordingMfa();
        var store = new FakeStore(mfa);
        var service = CreateService(store, graceDays: 0, role: ContractorRole(), mfa: mfa);
        var issued = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-پذیرش-عامل",
                "پیمانکار",
                "kc-mfa-accept",
                null),
            CancellationToken.None);
        Assert.True(issued.IsSuccess);

        var accepted = await service.AcceptAsync(
            new AcceptContractorInvitation(issued.Value.PlaintextToken, null),
            CancellationToken.None);

        Assert.True(accepted.IsSuccess);
        var account = store.LastAcceptanceDecision!.Account!;
        Assert.True(account.RequiresMfa());
        Assert.Equal(1, store.CallsAtAcceptanceCommit);
        Assert.Equal(2, mfa.Calls);
        Assert.True(mfa.LastRequired);
        Assert.Equal(AccountKind.Human, mfa.LastKind);
        Assert.Equal("kc-mfa-accept", mfa.LastSubject);
    }

    [Fact]
    public async Task Accept_mfa_failure_returns_marker_failed_and_leaves_account()
    {
        var mfa = new RecordingMfa();
        var store = new FakeStore(mfa);
        var service = CreateService(store, graceDays: 0, role: ContractorRole(), mfa: mfa);
        var issued = await service.IssueAsync(
            new IssueContractorInvitation(
                ActorId,
                ContractId,
                Instant.FromUtc(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
                "نامه-پذیرش-شکست",
                "پیمانکار",
                "kc-mfa-accept-fail",
                null),
            CancellationToken.None);
        Assert.True(issued.IsSuccess);

        mfa.Failure = IdentityErrors.MfaUserAbsent();
        var accepted = await service.AcceptAsync(
            new AcceptContractorInvitation(issued.Value.PlaintextToken, null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.MfaMarkerFailedCode, accepted.Error.Code);
        Assert.Equal(AcceptanceDecisionKind.Succeed, store.LastAcceptanceDecision!.Kind);
        var account = store.LastAcceptanceDecision.Account;
        Assert.NotNull(account);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.True(account.RequiresMfa());
    }

    private ContractorInvitationService CreateService(
        FakeStore store,
        int graceDays,
        RoleDefinition? role,
        IClock? clock = null,
        RecordingMfa? mfa = null) =>
        new(
            clock ?? _clock,
            new FixedGracePolicy(graceDays),
            new FixedRoleQuery(role),
            store,
            mfa ?? new RecordingMfa(),
            NullLogger<ContractorInvitationService>.Instance);

    private RoleDefinition ContractorRole() =>
        RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.ContractorUser,
            "کاربر پیمانکار",
            requiresExplicitScope: true,
            [ScopeKind.Contract]).Value;

    private sealed class FixedGracePolicy(int days) : IContractorInvitationGracePolicy
    {
        public int PostContractGraceDays { get; } = days;
    }

    private sealed class FixedRoleQuery(RoleDefinition? role) : IRoleDefinitionByCodeQuery
    {
        public Task<RoleDefinition?> FindAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(role is not null && role.Code == code ? role : null);
    }

    private sealed class RecordingMfa : IMfaEnrollmentSync
    {
        public int Calls { get; private set; }

        public AccountKind LastKind { get; private set; }

        public string? LastSubject { get; private set; }

        public bool? LastRequired { get; private set; }

        public Error? Failure { get; set; }

        public Task<Result> ApplyAsync(
            AccountKind kind,
            string keycloakSubjectId,
            bool mfaRequired,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastKind = kind;
            LastSubject = keycloakSubjectId;
            LastRequired = mfaRequired;
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Failure is { } error ? Result.Failure(error) : Result.Success());
        }
    }

    private sealed class FakeStore : IContractorInvitationStore
    {
        private readonly RecordingMfa? _mfa;
        private readonly Dictionary<Guid, ContractorInvitation> _byId = new();
        private readonly Dictionary<string, ContractorInvitation> _byHash = new(StringComparer.Ordinal);

        public FakeStore(RecordingMfa? mfa = null) => _mfa = mfa;

        public int IssuedCount { get; private set; }

        public int CallsAtIssueCommit { get; private set; } = -1;

        public int CallsAtAcceptanceCommit { get; private set; } = -1;

        public int AcceptanceCalls { get; private set; }

        public OutboxMessage? LastIssuedMessage { get; private set; }

        public AcceptanceDecision? LastAcceptanceDecision { get; private set; }

        public OutboxMessage? LastRevokedMessage { get; private set; }

        public Task<Result> CommitIssuedAsync(
            ContractorInvitation invitation,
            OutboxMessage letter,
            CancellationToken cancellationToken)
        {
            CallsAtIssueCommit = _mfa?.Calls ?? -1;
            _byId[invitation.Id] = invitation;
            _byHash[Convert.ToHexString(invitation.TokenHash)] = invitation;
            LastIssuedMessage = letter;
            IssuedCount++;
            return Task.FromResult(Result.Success());
        }

        public Task<Result<AcceptedContractorInvitation>> CommitAcceptanceAsync(
            byte[] tokenHash,
            Func<ContractorInvitation, AcceptanceDecision> decide,
            CancellationToken cancellationToken)
        {
            CallsAtAcceptanceCommit = _mfa?.Calls ?? -1;
            AcceptanceCalls++;
            if (!_byHash.TryGetValue(Convert.ToHexString(tokenHash), out var invitation))
            {
                return Task.FromResult(Result.Failure<AcceptedContractorInvitation>(IdentityErrors.InvitationNotFound()));
            }

            var decision = decide(invitation);
            LastAcceptanceDecision = decision;
            return decision.Kind switch
            {
                AcceptanceDecisionKind.Succeed => Task.FromResult(
                    Result.Success(
                        new AcceptedContractorInvitation(
                            invitation.Id,
                            decision.Account!.Id,
                            invitation.ContractId,
                            invitation.KeycloakSubjectId))),
                _ => Task.FromResult(Result.Failure<AcceptedContractorInvitation>(decision.Error)),
            };
        }

        public Task<Result> CommitRevocationAsync(
            Guid invitationId,
            Func<ContractorInvitation, RevocationDecision> decide,
            CancellationToken cancellationToken)
        {
            if (!_byId.TryGetValue(invitationId, out var invitation))
            {
                return Task.FromResult(Result.Failure(IdentityErrors.InvitationNotFound()));
            }

            var decision = decide(invitation);
            if (!decision.Succeeded)
            {
                return Task.FromResult(Result.Failure(decision.Error));
            }

            LastRevokedMessage = decision.Message;
            return Task.FromResult(Result.Success());
        }
    }
}
