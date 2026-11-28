using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Tests;

public sealed class ContractEndedHandlerTests
{
    private static readonly Guid ContractA = Guid.Parse("019a0000-0000-7000-8000-0000000000c1");
    private static readonly Guid ContractB = Guid.Parse("019a0000-0000-7000-8000-0000000000c2");
    private static readonly Guid PendingId = Guid.Parse("019a0000-0000-7000-8000-0000000000c3");
    private static readonly Guid AcceptedAccountId = Guid.Parse("019a0000-0000-7000-8000-0000000000c4");
    private static readonly Guid OtherAccountId = Guid.Parse("019a0000-0000-7000-8000-0000000000c5");

    [Fact]
    public async Task Empty_contract_id_is_rejected_without_side_effects()
    {
        var query = new FakeQuery();
        var invitations = new FakeInvitations();
        var deactivation = new FakeDeactivation();
        var handler = CreateHandler(query, invitations, deactivation);

        var result = await handler.HandleAsync(
            new ContractEnded { ContractId = Guid.Empty },
            "trace",
            CancellationToken.None);

        Assert.Equal(CommonErrors.RequiredFieldCode, result.Error.Code);
        Assert.Empty(invitations.Calls);
        Assert.Empty(deactivation.Calls);
    }

    [Fact]
    public async Task Pending_invite_is_revoked_with_system_actor_and_second_handle_is_idempotent()
    {
        var query = new FakeQuery
        {
            PendingByContract = { [ContractA] = [PendingId] },
        };
        var invitations = new FakeInvitations();
        var deactivation = new FakeDeactivation();
        var handler = CreateHandler(query, invitations, deactivation);

        var first = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, "t1", CancellationToken.None);
        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value.InvitationsRevoked);
        Assert.Equal(0, first.Value.InvitationsAlreadyClosed);
        var call = Assert.Single(invitations.Calls);
        Assert.Equal(PendingId, call.InvitationId);
        Assert.Equal(ContractEndedActors.System, call.ActorId);
        Assert.Equal("t1", call.TraceId);

        query.PendingByContract[ContractA] = [];
        invitations.AlreadyClosed.Add(PendingId);
        var second = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, "t2", CancellationToken.None);
        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Value.InvitationsRevoked);
        Assert.Equal(0, second.Value.InvitationsAlreadyClosed);
        Assert.Single(invitations.Calls);
    }

    [Fact]
    public async Task Accepted_account_is_deactivated_once_and_assignments_are_not_touched_by_handler()
    {
        var query = new FakeQuery
        {
            AccountsByContract = { [ContractA] = [AcceptedAccountId] },
        };
        var invitations = new FakeInvitations();
        var deactivation = new FakeDeactivation();
        var handler = CreateHandler(query, invitations, deactivation);

        var first = await handler.HandleAsync(
            new ContractEnded
            {
                ContractId = ContractA,
                ActorId = Guid.Empty,
                Reason = new string('x', 600),
            },
            "trace-acc",
            CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.Equal(1, first.Value.AccountsDeactivated);
        var call = Assert.Single(deactivation.Calls);
        Assert.Equal(AcceptedAccountId, call.UserAccountId);
        Assert.Equal(ContractEndedActors.System, call.ActorId);
        Assert.Equal(ContractEndedReasons.Text, call.Reason);
        Assert.Equal("trace-acc", call.TraceId);

        deactivation.AlreadyInactive.Add(AcceptedAccountId);
        var second = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, null, CancellationToken.None);
        Assert.True(second.IsSuccess);
        Assert.Equal(0, second.Value.AccountsDeactivated);
        Assert.Equal(1, second.Value.AccountsAlreadyInactive);
        Assert.Equal(2, deactivation.Calls.Count);
    }

    [Fact]
    public async Task Same_event_revokes_pending_and_deactivates_accepted_account()
    {
        var query = new FakeQuery
        {
            PendingByContract = { [ContractA] = [PendingId] },
            AccountsByContract = { [ContractA] = [AcceptedAccountId] },
        };
        var invitations = new FakeInvitations();
        var deactivation = new FakeDeactivation();
        var handler = CreateHandler(query, invitations, deactivation);

        var result = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.InvitationsRevoked);
        Assert.Equal(1, result.Value.AccountsDeactivated);
        Assert.Single(invitations.Calls);
        Assert.Single(deactivation.Calls);
    }

    [Fact]
    public async Task Empty_contract_and_other_contract_rows_are_untouched()
    {
        var query = new FakeQuery
        {
            PendingByContract =
            {
                [ContractA] = [],
                [ContractB] = [PendingId],
            },
            AccountsByContract =
            {
                [ContractA] = [],
                [ContractB] = [OtherAccountId],
            },
        };
        var invitations = new FakeInvitations();
        var deactivation = new FakeDeactivation();
        var handler = CreateHandler(query, invitations, deactivation);

        var result = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.InvitationsRevoked);
        Assert.Equal(0, result.Value.AccountsDeactivated);
        Assert.Empty(invitations.Calls);
        Assert.Empty(deactivation.Calls);
    }

    [Fact]
    public async Task Hard_revoke_failure_still_attempts_deactivation_and_returns_incomplete()
    {
        var query = new FakeQuery
        {
            PendingByContract = { [ContractA] = [PendingId] },
            AccountsByContract = { [ContractA] = [AcceptedAccountId] },
        };
        var invitations = new FakeInvitations { HardFailIds = { PendingId } };
        var deactivation = new FakeDeactivation();
        var logger = new CaptureLogger<ContractEndedHandler>();
        var handler = CreateHandler(query, invitations, deactivation, logger);

        var result = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, null, CancellationToken.None);

        Assert.Equal(IdentityErrors.ContractEndedIncompleteCode, result.Error.Code);
        Assert.Single(deactivation.Calls);
        Assert.Contains(logger.Entries, entry => entry.Message.Contains(PendingId.ToString("D"), StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Entries, entry => entry.Message.Contains(ContractEndedReasons.Text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Race_not_pending_maps_to_already_closed_and_stays_success()
    {
        var query = new FakeQuery
        {
            PendingByContract = { [ContractA] = [PendingId] },
        };
        var invitations = new FakeInvitations { AlreadyClosed = { PendingId } };
        var handler = CreateHandler(query, invitations, new FakeDeactivation());

        var result = await handler.HandleAsync(new ContractEnded { ContractId = ContractA }, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value.InvitationsRevoked);
        Assert.Equal(1, result.Value.InvitationsAlreadyClosed);
    }

    private static ContractEndedHandler CreateHandler(
        IContractEndedQuery query,
        IContractorInvitationService invitations,
        IAccountDeactivationService deactivation,
        ILogger<ContractEndedHandler>? logger = null) =>
        new(query, invitations, deactivation, logger ?? new CaptureLogger<ContractEndedHandler>());

    private sealed class FakeQuery : IContractEndedQuery
    {
        public Dictionary<Guid, List<Guid>> PendingByContract { get; } = [];

        public Dictionary<Guid, List<Guid>> AccountsByContract { get; } = [];

        public Task<IReadOnlyList<Guid>> ListPendingInvitationIdsAsync(Guid contractId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(
                PendingByContract.TryGetValue(contractId, out var ids) ? ids : []);

        public Task<IReadOnlyList<Guid>> ListContractorAccountIdsAsync(Guid contractId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Guid>>(
                AccountsByContract.TryGetValue(contractId, out var ids) ? ids : []);
    }

    private sealed class FakeInvitations : IContractorInvitationService
    {
        public List<RevokeContractorInvitation> Calls { get; } = [];

        public HashSet<Guid> AlreadyClosed { get; } = [];

        public HashSet<Guid> HardFailIds { get; } = [];

        public Task<Result<IssuedContractorInvitation>> IssueAsync(
            IssueContractorInvitation command,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<AcceptedContractorInvitation>> AcceptAsync(
            AcceptContractorInvitation command,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> RevokeAsync(RevokeContractorInvitation command, CancellationToken cancellationToken)
        {
            Calls.Add(command);
            if (HardFailIds.Contains(command.InvitationId))
            {
                return Task.FromResult(Result.Failure(IdentityErrors.InvitationFieldInvalid("test")));
            }

            if (AlreadyClosed.Contains(command.InvitationId))
            {
                return Task.FromResult(Result.Failure(IdentityErrors.InvitationNotPending()));
            }

            return Task.FromResult(Result.Success());
        }
    }

    private sealed class FakeDeactivation : IAccountDeactivationService
    {
        public List<DeactivateUserAccount> Calls { get; } = [];

        public HashSet<Guid> AlreadyInactive { get; } = [];

        public Task<Result> DeactivateAsync(DeactivateUserAccount command, CancellationToken cancellationToken)
        {
            Calls.Add(command);
            if (AlreadyInactive.Contains(command.UserAccountId))
            {
                return Task.FromResult(Result.Failure(IdentityErrors.AccountDisabled()));
            }

            return Task.FromResult(Result.Success());
        }
    }

    private sealed class CaptureLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
