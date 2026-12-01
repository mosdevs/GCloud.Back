using System.Text.Json;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Messaging;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;
using Microsoft.Extensions.Logging;

namespace GovCloud.Modules.Identity.Tests;

public sealed class Usr03AccountDeactivationTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0000-0000-7000-8000-0000000000a1");
    private static readonly Guid SubprojectId = Guid.Parse("019a0000-0000-7000-8000-0000000000a2");
    private static readonly DateTimeOffset ExpectedAt = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);

    private readonly FixedClock _clock = new(Instant.FromUtc(ExpectedAt.UtcDateTime));

    [Fact]
    public async Task Deactivate_disables_account_writes_outbox_then_revokes_subject()
    {
        var account = CreateAccount();
        var assignmentId = Assert.Single(account.Assignments).Id;
        var store = new FakeStore { Account = account };
        var revoker = new RecordingRevoker(store);
        var logger = new CaptureLogger<AccountDeactivationService>();
        var service = CreateService(store, revoker, logger);

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, account.Id, "  پایان همکاری  ", "trace-usr03"),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(AccountStatus.Disabled, account.Status);
        Assert.Null(account.DeletedAt);
        Assert.False(account.CanAccessDetailedData(ScopeKind.Subproject, SubprojectId));
        var assignment = Assert.Single(account.Assignments);
        Assert.Equal(assignmentId, assignment.Id);
        Assert.Equal(WellKnownRoleCodes.SubprojectManager, assignment.RoleCode);
        Assert.Equal([SubprojectId], assignment.ScopeIds);
        Assert.Null(assignment.DeletedAt);
        Assert.Equal(1, store.CommitCalls);
        Assert.NotNull(store.AccessChangeAudit);
        Assert.Equal(AuditActions.AccessChange, store.AccessChangeAudit.Action);
        Assert.Equal(account.Id, store.AccessChangeAudit.EntityId);
        Assert.True(revoker.CalledAfterCommit);
        Assert.Equal([account.KeycloakSubjectId], revoker.Subjects);
        Assert.Empty(logger.Entries);

        var message = store.Message;
        Assert.NotNull(message);
        Assert.Equal(AccountDeactivationEventTypes.Deactivated, message.Type);
        Assert.Equal("identity.user.deactivated", message.Type);
        Assert.Equal("trace-usr03", message.TraceId);
        OutboxMessageRules.ValidateType(message.Type);

        using var document = JsonDocument.Parse(message.Payload);
        var root = document.RootElement;
        Assert.Equal(account.Id, root.GetProperty("userAccountId").GetGuid());
        Assert.Equal(account.KeycloakSubjectId, root.GetProperty("keycloakSubjectId").GetString());
        Assert.Equal(ActorId, root.GetProperty("actorId").GetGuid());
        Assert.Equal(ExpectedAt, root.GetProperty("occurredAt").GetDateTimeOffset());
        Assert.Equal("پایان همکاری", root.GetProperty("reason").GetString());
        Assert.False(root.TryGetProperty("displayName", out _));
        Assert.False(root.TryGetProperty("token", out _));
        Assert.False(root.TryGetProperty("clientSecret", out _));
        Assert.False(root.TryGetProperty("accessToken", out _));
        Assert.DoesNotContain("کاربر غیرفعال", message.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deactivate_omits_reason_when_missing()
    {
        var account = CreateAccount();
        var store = new FakeStore { Account = account };
        var service = CreateService(store, new RecordingRevoker(store), new CaptureLogger<AccountDeactivationService>());

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, account.Id, "   ", null),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        using var document = JsonDocument.Parse(store.Message!.Payload);
        Assert.False(document.RootElement.TryGetProperty("reason", out _));
        Assert.Null(store.Message.TraceId);
    }

    [Fact]
    public async Task Revoke_failure_keeps_local_disable_and_outbox_and_reports_pending()
    {
        var account = CreateAccount();
        var store = new FakeStore { Account = account };
        var revoker = new RecordingRevoker(store) { Throw = true };
        var logger = new CaptureLogger<AccountDeactivationService>();
        var service = CreateService(store, revoker, logger);

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, account.Id, "دلیل محرمانه", null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.SessionRevocationPendingCode, result.Error.Code);
        Assert.Equal(AccountStatus.Disabled, account.Status);
        Assert.Equal(AccountDeactivationEventTypes.Deactivated, store.Message!.Type);
        using (var document = JsonDocument.Parse(store.Message.Payload))
        {
            Assert.Equal("دلیل محرمانه", document.RootElement.GetProperty("reason").GetString());
        }
        Assert.True(revoker.CalledAfterCommit);
        var warning = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(account.Id.ToString("D"), warning.Message, StringComparison.Ordinal);
        Assert.Contains("pending", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("دلیل محرمانه", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(account.KeycloakSubjectId, warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Already_disabled_does_not_write_outbox_or_revoke()
    {
        var account = CreateAccount();
        var assignmentId = Assert.Single(account.Assignments).Id;
        var store = new FakeStore { Account = account };
        var revoker = new RecordingRevoker(store);
        var service = CreateService(store, revoker, new CaptureLogger<AccountDeactivationService>());
        var command = new DeactivateUserAccount(ActorId, account.Id, null, null);

        Assert.True((await service.DeactivateAsync(command, CancellationToken.None)).IsSuccess);
        var second = await service.DeactivateAsync(command, CancellationToken.None);

        Assert.Equal(IdentityErrors.AccountDisabledCode, second.Error.Code);
        Assert.Equal("حساب کاربری غیرفعال است.", second.Error.Message);
        Assert.Equal(1, store.CommitCalls);
        Assert.Single(revoker.Subjects);
        Assert.Equal(assignmentId, Assert.Single(account.Assignments).Id);
        Assert.Null(account.DeletedAt);
    }

    [Fact]
    public async Task Missing_account_returns_not_found_without_revoke()
    {
        var store = new FakeStore();
        var revoker = new RecordingRevoker(store);
        var service = CreateService(store, revoker, new CaptureLogger<AccountDeactivationService>());

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, Guid.Parse("019a0000-0000-7000-8000-0000000000ee"), null, null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.AccountNotFoundCode, result.Error.Code);
        Assert.Equal("حساب کاربری پیدا نشد.", result.Error.Message);
        Assert.Equal(1, store.FindCalls);
        Assert.Equal(0, store.CommitCalls);
        Assert.Empty(revoker.Subjects);
    }

    [Fact]
    public async Task Overlong_reason_is_rejected_before_disable()
    {
        var account = CreateAccount();
        var store = new FakeStore { Account = account };
        var revoker = new RecordingRevoker(store);
        var service = CreateService(store, revoker, new CaptureLogger<AccountDeactivationService>());

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, account.Id, new string('ن', 501), null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.DeactivationReasonInvalidCode, result.Error.Code);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(0, store.FindCalls);
        Assert.Equal(0, store.CommitCalls);
        Assert.Empty(revoker.Subjects);
    }

    [Fact]
    public async Task Deleted_account_is_not_revoked_or_rewritten()
    {
        var account = CreateAccount();
        var assignmentId = Assert.Single(account.Assignments).Id;
        Assert.True(account.SoftDelete(_clock.UtcNow, ActorId).IsSuccess);
        var store = new FakeStore { Account = account };
        var revoker = new RecordingRevoker(store);
        var service = CreateService(store, revoker, new CaptureLogger<AccountDeactivationService>());

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, account.Id, null, null),
            CancellationToken.None);

        Assert.Equal(CommonErrors.AlreadyDeletedCode, result.Error.Code);
        Assert.Equal(AccountStatus.Active, account.Status);
        Assert.Equal(assignmentId, Assert.Single(account.Assignments).Id);
        Assert.Equal(0, store.CommitCalls);
        Assert.Empty(revoker.Subjects);
    }

    [Fact]
    public async Task Commit_failure_does_not_revoke()
    {
        var account = CreateAccount();
        var store = new FakeStore
        {
            Account = account,
            CommitError = IdentityErrors.AccountNotFound(),
        };
        var revoker = new RecordingRevoker(store);
        var service = CreateService(store, revoker, new CaptureLogger<AccountDeactivationService>());

        var result = await service.DeactivateAsync(
            new DeactivateUserAccount(ActorId, account.Id, null, null),
            CancellationToken.None);

        Assert.Equal(IdentityErrors.AccountNotFoundCode, result.Error.Code);
        Assert.Empty(revoker.Subjects);
        Assert.False(store.Committed);
    }

    private UserAccount CreateAccount()
    {
        var role = RoleDefinition.Create(
            _clock,
            ActorId,
            WellKnownRoleCodes.SubprojectManager,
            "مدیر زیرپروژه",
            requiresExplicitScope: true,
            [ScopeKind.Subproject]).Value;
        var account = UserAccount.Register(
            _clock,
            ActorId,
            "usr03-local",
            "019a0000-0000-7000-8000-0000000000d5",
            "کاربر غیرفعال").Value;
        Assert.True(account.AssignRole(_clock, ActorId, role, ScopeKind.Subproject, [SubprojectId]).IsSuccess);
        return account;
    }

    private AccountDeactivationService CreateService(
        FakeStore store,
        RecordingRevoker revoker,
        ILogger<AccountDeactivationService> logger) =>
        new(clock: _clock, store: store, sessionRevoker: revoker, logger: logger);

    private sealed class FakeStore : IUserAccountDeactivationStore
    {
        public Task CompleteSessionRevocationAsync(Guid userAccountId, CancellationToken cancellationToken) => Task.CompletedTask;

        public UserAccount? Account { get; set; }

        public Error? CommitError { get; set; }

        public int FindCalls { get; private set; }

        public int CommitCalls { get; private set; }

        public bool Committed { get; private set; }

        public OutboxMessage? Message { get; private set; }

        public Task<UserAccount?> FindTrackedAsync(Guid userAccountId, CancellationToken cancellationToken)
        {
            FindCalls++;
            if (Account is null || Account.Id != userAccountId)
            {
                return Task.FromResult<UserAccount?>(null);
            }

            return Task.FromResult<UserAccount?>(Account);
        }

        public AuditEventDraft? AccessChangeAudit { get; private set; }

        public Task<Result> CommitDisableAsync(
            UserAccount account,
            OutboxMessage message,
            AuditEventDraft accessChangeAudit,
            CancellationToken cancellationToken)
        {
            CommitCalls++;
            if (CommitError is { } error)
            {
                return Task.FromResult(Result.Failure(error));
            }

            Message = message;
            AccessChangeAudit = accessChangeAudit;
            Committed = true;
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class RecordingRevoker(FakeStore store) : IKeycloakSessionRevoker
    {
        public List<string> Subjects { get; } = [];

        public bool Throw { get; set; }

        public bool CalledAfterCommit { get; private set; }

        public Task RevokeAllSessionsAsync(string keycloakSubjectId, CancellationToken cancellationToken)
        {
            CalledAfterCommit = store.Committed;
            Subjects.Add(keycloakSubjectId);
            if (Throw)
            {
                throw new InvalidOperationException("keycloak-unavailable");
            }

            return Task.CompletedTask;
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
