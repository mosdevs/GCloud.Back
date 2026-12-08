using System.Data.Common;
using System.Net;
using System.Text.Json;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.Modules.Identity.Infrastructure;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Tests;

public sealed class IdentityAccountLifecycleTests
{
    private static readonly Guid ProgramId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly FixedClock Clock = new(Instant.FromUnixTimeMilliseconds(1_800_000_000_000));

    [Fact]
    public void Suspended_account_cannot_authenticate_or_receive_new_roles_and_reactivation_preserves_assignments()
    {
        var account = Account();
        var role = RoleCatalog.CreateDefaults(Clock, ActorId).Value.Single(r => r.Code == WellKnownRoleCodes.SystemAdministrator);
        Assert.True(account.AssignRole(Clock, ActorId, role, ScopeKind.Program, [ProgramId]).IsSuccess);
        var assignment = Assert.Single(account.Assignments);
        Assert.True(account.Suspend().IsSuccess);
        Assert.Equal(LocalAccountLookupStatus.Disabled, LocalAccountLookupClassifier.Classify(account).Status);
        Assert.False(account.AssignRole(Clock, ActorId, role, ScopeKind.Program, [ProgramId]).IsSuccess);
        Assert.False(account.Suspend().IsSuccess);
        Assert.True(account.Reactivate().IsSuccess);
        Assert.Same(assignment, Assert.Single(account.Assignments));
        Assert.False(account.Reactivate().IsSuccess);
        Assert.True(account.Disable().IsSuccess);
        Assert.False(account.Suspend().IsSuccess);
    }

    [Fact]
    public void Deleted_account_cannot_reactivate_or_edit_profile()
    {
        var account = Account();
        _ = account.Disable();
        _ = account.SoftDelete(Clock.UtcNow, ActorId);
        Assert.False(account.Reactivate().IsSuccess);
        Assert.False(account.UpdateDisplayName("نام تازه").IsSuccess);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(200, true)]
    [InlineData(201, false)]
    public void Display_name_length_has_enforced_boundaries(int length, bool valid) =>
        Assert.Equal(valid, Account().UpdateDisplayName(new string('ن', length)).IsSuccess);

    [Fact]
    public async Task Provider_failure_leaves_new_local_account_disabled_and_without_roles()
    {
        var store = new Store();
        var provider = new Provider { FailEnable = true };
        var service = Service(store, provider);
        var result = await service.CreateAsync(Admin(), ProgramId, new("new-account", "newuser", "newuser@example.test", "کاربر جدید"), null, default);
        Assert.Equal("identity.provider_unavailable", result.Error.Code);
        Assert.Equal(AccountStatus.Disabled, store.Account!.Status);
        Assert.Empty(store.Account.Assignments);
        Assert.Single(store.Audits);
    }

    [Fact]
    public async Task Nonadmin_cannot_create_and_provider_is_never_called()
    {
        var provider = new Provider();
        var result = await Service(new Store(), provider).CreateAsync(Admin() with { Roles = [] }, ProgramId, new("user", "username", "user@example.test", "نام"), null, default);
        Assert.Equal("identity.account_forbidden", result.Error.Code);
        Assert.Equal(0, provider.CreateCalls);
    }

    [Fact]
    public async Task Stale_revision_is_rejected_before_mutating_or_calling_provider()
    {
        var store = new Store { Account = Account() };
        var provider = new Provider();
        var result = await Service(store, provider).ChangeStatusAsync(Admin(), ProgramId, store.Account.Id, new("Suspended", "stale"), null, default);
        Assert.Equal("identity.account_revision_conflict", result.Error.Code);
        Assert.Equal(AccountStatus.Active, store.Account.Status);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public async Task Suspend_commits_local_status_and_durable_revocation_before_external_failure()
    {
        var store = new Store { Account = Account() };
        var service = Service(store, new Provider(), new Revoker { Fail = true });
        var result = await service.ChangeStatusAsync(Admin(), ProgramId, store.Account.Id,
            new("Suspended", IdentityAccountService.Revision(store.Account)), null, default);
        Assert.Equal(IdentityErrors.SessionRevocationPendingCode, result.Error.Code);
        Assert.Equal(AccountStatus.Suspended, store.Account.Status);
        Assert.True(store.RevokeQueued);
        Assert.Equal("Suspended", Assert.Single(store.Audits).Changes.Single().After);
    }

    [Fact]
    public async Task Sessions_are_owner_bound_opaque_and_cannot_revoke_another_handle()
    {
        var account = Account();
        var store = new Store { Account = account };
        var provider = new Provider { Sessions = [new("provider-session", 1, 2)] };
        var actor = Admin() with { UserAccountId = account.Id, Roles = [] };
        var service = Service(store, provider);
        var listed = await service.SessionsAsync(actor, Guid.Empty, account.Id, default);
        var session = Assert.Single(listed.Value);
        Assert.Equal(64, session.Handle.Length);
        Assert.DoesNotContain("provider-session", JsonSerializer.Serialize(session), StringComparison.Ordinal);
        var missing = await service.RevokeSessionAsync(actor, Guid.Empty, account.Id, new string('A', 64), null, default);
        Assert.Equal("identity.session_not_found", missing.Error.Code);
        Assert.Equal(0, provider.Revocations);
        Assert.True((await service.RevokeSessionAsync(actor, Guid.Empty, account.Id, session.Handle, null, default)).IsSuccess);
        Assert.Equal(0, provider.Revocations);
        Assert.True(store.RevokeQueued);
        var other = actor with { UserAccountId = Guid.NewGuid() };
        Assert.True((await service.SessionsAsync(other, Guid.Empty, account.Id, default)).IsFailure);
    }

    [Fact]
    public async Task Unavailable_provider_denies_sessions_and_recovery_never_revives_disabled_account()
    {
        var account = Account();
        var store = new Store { Account = account };
        var provider = new Provider { IsAvailable = false };
        var service = Service(store, provider);
        Assert.Equal("identity.provider_unavailable", (await service.SessionsAsync(Admin(), ProgramId, account.Id, default)).Error.Code);
        _ = account.Disable();
        Assert.Equal(IdentityErrors.AccountDisabledCode, (await service.RecoverAsync(Admin(), ProgramId, account.Id, null, default)).Error.Code);
        Assert.Equal(0, provider.RecoveryCalls);
    }

    [Fact]
    public async Task Other_program_additional_access_prevents_global_profile_or_status_management()
    {
        var account = Account();
        var store = new Store { Account = account, Extra = [new(Guid.NewGuid(), Guid.NewGuid(), "project-manager", false, ScopeKindDto.Program, [Guid.NewGuid()], true)] };
        var result = await Service(store, new Provider()).UpdateAsync(Admin(), ProgramId, account.Id, new("نام تازه", IdentityAccountService.Revision(account)), null, default);
        Assert.Equal(IdentityErrors.AccountNotFoundCode, result.Error.Code);
        Assert.Empty(store.Audits);
    }

    [Fact]
    public void Provider_session_parser_rejects_duplicates_wrong_time_and_secret_metadata()
    {
        var sessions = KeycloakAccountLifecycle.ParseSessions("[{\"id\":\"session-1\",\"start\":1,\"lastAccess\":2,\"accessToken\":\"private-value\"}]");
        Assert.DoesNotContain("private", JsonSerializer.Serialize(sessions), StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => KeycloakAccountLifecycle.ParseSessions("[{\"id\":\"session-1\",\"start\":2,\"lastAccess\":1}]"));
        Assert.Throws<InvalidOperationException>(() => KeycloakAccountLifecycle.ParseSessions("[{\"id\":\"a\",\"start\":1,\"lastAccess\":1},{\"id\":\"a\",\"start\":1,\"lastAccess\":1}]"));
        Assert.Throws<InvalidOperationException>(() => KeycloakAccountLifecycle.ParseSessions("[{\"id\":\"../secret\",\"start\":1,\"lastAccess\":1}]"));
    }

    private static UserAccount Account() => UserAccount.Register(Clock, ActorId, Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("D"), "کاربر آزمایشی").Value;
    private static AuthenticatedAccount Admin() => new(ActorId, Guid.NewGuid().ToString("D"), "مدیر", AccountKindDto.Human,
        [new(Guid.NewGuid(), Guid.NewGuid(), WellKnownRoleCodes.SystemAdministrator, false, ScopeKindDto.Program, [ProgramId], true)], true)
    { MfaSatisfied = true, PolicyGrants = [new(WellKnownRoleCodes.SystemAdministrator, AuthorizationResourceType.UsersAndConfiguration, AuthorizationAction.ManageAccounts, false, false)] };
    private static IdentityAccountService Service(Store store, Provider provider, Revoker? revoker = null) => new(store, provider, new Scopes(), revoker ?? new(), new Audit(), Clock);
    private sealed class Scopes : IIdentityScopeOwnershipQuery
    {
        public Task<bool> BelongsToProgramAsync(Guid program, ScopeKindDto kind, Guid id, CancellationToken cancellationToken = default) => Task.FromResult(kind == ScopeKindDto.Program && id == program);
    }
    private sealed class Store : IIdentityAccountStore
    {
        public UserAccount? Account { get; set; }
        public List<AuditEventDraft> Audits { get; } = [];
        public bool RevokeQueued { get; private set; }
        public IReadOnlyList<RoleAssignmentView> Extra { get; init; } = [];
        public Task BeginMutationAsync(Guid id, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<Result> QueueSessionRevocationAsync(UserAccount account, string sessionId, AuditEventDraft audit, CancellationToken cancellationToken) { RevokeQueued = true; Audits.Add(audit); return Task.FromResult(Result.Success()); }
        public Task<UserAccount?> FindAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Account?.Id == id ? Account : null);
        public Task<IReadOnlyList<RoleAssignmentView>> AdditionalAssignmentsAsync(Guid id, CancellationToken cancellationToken) => Task.FromResult(Extra);
        public Task<IReadOnlyList<UserAccount>> ListCandidatesAsync(Guid actorId, int offset, int limit, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<UserAccount>>(Account is null ? [] : [Account]);
        public Task<Result> SaveAsync(UserAccount account, bool creating, bool revokeSessions, AuditEventDraft audit, CancellationToken cancellationToken)
        { Account = account; Audits.Add(audit); RevokeQueued |= revokeSessions; return Task.FromResult(Result.Success()); }
    }
    private sealed class Provider : IIdentityProviderAccounts
    {
        public bool IsAvailable { get; set; } = true;
        public bool FailEnable { get; init; }
        public int CreateCalls { get; private set; }
        public int RecoveryCalls { get; private set; }
        public int Revocations { get; private set; }
        public IReadOnlyList<ProviderSession> Sessions { get; init; } = [];
        public Task<string> CreateDisabledAsync(string username, string email, CancellationToken cancellationToken) { CreateCalls++; return Task.FromResult(Guid.NewGuid().ToString("D")); }
        public Task EnableAndRevokeAsync(string subject, CancellationToken cancellationToken) => FailEnable ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
        public Task<IReadOnlyList<ProviderSession>> SessionsAsync(string subject, CancellationToken cancellationToken) => Task.FromResult(Sessions);
        public Task RevokeSessionAsync(string subject, string sessionId, CancellationToken cancellationToken) { Revocations++; return Task.CompletedTask; }
        public Task SendRecoveryAsync(string subject, CancellationToken cancellationToken) { RecoveryCalls++; return Task.CompletedTask; }
    }
    private sealed class Revoker : IKeycloakSessionRevoker
    {
        public bool Fail { get; init; }
        public Task RevokeAllSessionsAsync(string subject, CancellationToken cancellationToken) => Fail ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
    }
    private sealed class Audit : IAuditEventWriter
    {
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, CancellationToken cancellationToken = default) => Task.FromResult(Result.Success(new AuditEventReceipt(Guid.NewGuid(), Clock.UtcNow, 1, new string('0', 64), new string('0', 64))));
        public Task<Result<AuditEventReceipt>> AppendAsync(AuditEventDraft draft, DbTransaction transaction, CancellationToken cancellationToken = default) => AppendAsync(draft, cancellationToken);
    }
}
