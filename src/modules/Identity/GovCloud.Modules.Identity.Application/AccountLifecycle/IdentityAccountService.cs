using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Application.Authorization;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Application;

public sealed class IdentityAccountService(
    IIdentityAccountStore store,
    IIdentityProviderAccounts provider,
    IIdentityScopeOwnershipQuery scopes,
    IKeycloakSessionRevoker revoker,
    IAuditEventWriter audit,
    IClock clock) : IIdentityAccountService
{
    public async Task<Result<IReadOnlyList<ManagedAccountView>>> ListAsync(AuthenticatedAccount actor, Guid programId, int offset, int limit, CancellationToken cancellationToken)
    {
        if (!IsAdmin(actor, programId)) return Result.Failure<IReadOnlyList<ManagedAccountView>>(AccountLifecycleErrors.Forbidden());
        if (offset < 0 || limit is < 1 or > 100) return Result.Failure<IReadOnlyList<ManagedAccountView>>(AccountLifecycleErrors.Invalid());
        var result = new List<ManagedAccountView>();
        foreach (var account in await store.ListCandidatesAsync(actor.UserAccountId, offset, limit, cancellationToken))
        {
            if (await CanManageAsync(actor, programId, account, cancellationToken)) result.Add(View(account));
        }
        return Result.Success<IReadOnlyList<ManagedAccountView>>(result);
    }

    public async Task<Result<ManagedAccountView>> GetAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, CancellationToken cancellationToken)
    {
        if (!IsAdmin(actor, programId)) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Forbidden());
        var account = await FindManagedAsync(actor, programId, accountId, cancellationToken);
        return account is null ? Result.Failure<ManagedAccountView>(IdentityErrors.AccountNotFound()) : Result.Success(View(account));
    }

    public async Task<Result<ManagedAccountView>> CreateAsync(AuthenticatedAccount actor, Guid programId, CreateManagedAccount command, string? traceId, CancellationToken cancellationToken)
    {
        if (!IsAdmin(actor, programId)) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Forbidden());
        if (!ValidText(command.BusinessCode, 100) || !ValidText(command.DisplayName, 200)
            || !ValidText(command.Username, 100) || command.Username.Any(char.IsWhiteSpace)
            || !MailAddress.TryCreate(command.Email, out var email) || email.Address != command.Email || command.Email.Length > 254)
            return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Invalid());
        if (!provider.IsAvailable) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.ProviderUnavailable());
        string subject;
        try { subject = await provider.CreateDisabledAsync(command.Username.Trim(), command.Email, cancellationToken); }
        catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.ProviderUnavailable()); }
        var created = UserAccount.Register(clock, actor.UserAccountId, command.BusinessCode, subject, command.DisplayName);
        if (created.IsFailure) return Result.Failure<ManagedAccountView>(created.Error);
        var account = created.Value;
        _ = account.Disable();
        var saved = await store.SaveAsync(account, true, false, Draft(actor, account, "account.created", traceId, "status", null, "Disabled"), cancellationToken);
        if (saved.IsFailure) return Result.Failure<ManagedAccountView>(saved.Error);
        try { await provider.EnableAndRevokeAsync(subject, cancellationToken); }
        catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.ProviderUnavailable()); }
        _ = account.Reactivate();
        saved = await store.SaveAsync(account, false, false, Draft(actor, account, AuditActions.AccessChange, traceId, "status", "Disabled", "Active"), cancellationToken);
        return saved.IsFailure ? Result.Failure<ManagedAccountView>(saved.Error) : Result.Success(View(account));
    }

    public async Task<Result<ManagedAccountView>> UpdateAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, UpdateManagedAccount command, string? traceId, CancellationToken cancellationToken)
    {
        if (!IsAdmin(actor, programId)) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Forbidden());
        await store.BeginMutationAsync(accountId, cancellationToken);
        var account = await FindManagedAsync(actor, programId, accountId, cancellationToken);
        if (account is null) return Result.Failure<ManagedAccountView>(IdentityErrors.AccountNotFound());
        if (command.Revision != Revision(account)) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Conflict());
        var changed = account.UpdateDisplayName(command.DisplayName);
        if (changed.IsFailure) return Result.Failure<ManagedAccountView>(changed.Error);
        // Identity profile values are deliberately omitted from audit (only the field name is recorded).
        var saved = await store.SaveAsync(account, false, false, new AuditEventDraft(actor.UserAccountId, WellKnownRoleCodes.SystemAdministrator,
            AuditActions.Change, "identity.user_account", account.Id, null, "internal", null, traceId,
            [AuditChangeField.Confidential("display_name")]), cancellationToken);
        return saved.IsFailure ? Result.Failure<ManagedAccountView>(saved.Error) : Result.Success(View(account));
    }

    public async Task<Result<ManagedAccountView>> ChangeStatusAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, ChangeManagedAccountStatus command, string? traceId, CancellationToken cancellationToken)
    {
        if (!IsAdmin(actor, programId) || actor.UserAccountId == accountId) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Forbidden());
        await store.BeginMutationAsync(accountId, cancellationToken);
        var account = await FindManagedAsync(actor, programId, accountId, cancellationToken);
        if (account is null) return Result.Failure<ManagedAccountView>(IdentityErrors.AccountNotFound());
        if (command.Revision != Revision(account)) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Conflict());
        if (command.Status is not ("Active" or "Suspended" or "Disabled")) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Invalid());
        var previous = account.Status.ToString();
        if (previous == command.Status) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.Conflict());
        if (command.Status == "Active")
        {
            if (!provider.IsAvailable) return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.ProviderUnavailable());
            try { await provider.EnableAndRevokeAsync(account.KeycloakSubjectId, cancellationToken); }
            catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure<ManagedAccountView>(AccountLifecycleErrors.ProviderUnavailable()); }
        }
        var transition = command.Status switch { "Active" => account.Reactivate(), "Suspended" => account.Suspend(), _ => account.Disable() };
        if (transition.IsFailure) return Result.Failure<ManagedAccountView>(transition.Error);
        var mustRevoke = account.Status != AccountStatus.Active;
        var saved = await store.SaveAsync(account, false, mustRevoke, Draft(actor, account, AuditActions.AccessChange, traceId, "status", previous, command.Status), cancellationToken);
        if (saved.IsFailure) return Result.Failure<ManagedAccountView>(saved.Error);
        if (mustRevoke)
        {
            try { await revoker.RevokeAllSessionsAsync(account.KeycloakSubjectId, cancellationToken); }
            catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure<ManagedAccountView>(IdentityErrors.SessionRevocationPending()); }
            // The durable worker completes the job, including safe duplicate revocation after this attempt.
        }
        return Result.Success(View(account));
    }

    public async Task<Result<IReadOnlyList<AccountSessionView>>> SessionsAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, CancellationToken cancellationToken)
    {
        var account = await SessionOwnerAsync(actor, programId, accountId, cancellationToken);
        if (account is null) return Result.Failure<IReadOnlyList<AccountSessionView>>(IdentityErrors.AccountNotFound());
        if (!provider.IsAvailable) return Result.Failure<IReadOnlyList<AccountSessionView>>(AccountLifecycleErrors.ProviderUnavailable());
        try
        {
            var sessions = await provider.SessionsAsync(account.KeycloakSubjectId, cancellationToken);
            return Result.Success<IReadOnlyList<AccountSessionView>>(sessions.Select(s => new AccountSessionView(SessionHandle(account.KeycloakSubjectId, s.Id), s.StartedMilliseconds, s.LastAccessMilliseconds)).ToArray());
        }
        catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure<IReadOnlyList<AccountSessionView>>(AccountLifecycleErrors.ProviderUnavailable()); }
    }

    public async Task<Result> RevokeSessionAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, string handle, string? traceId, CancellationToken cancellationToken)
    {
        if (actor.UserAccountId != accountId && !IsAdmin(actor, programId)) return Result.Failure(AccountLifecycleErrors.Forbidden());
        await store.BeginMutationAsync(accountId, cancellationToken);
        var account = await SessionOwnerAsync(actor, programId, accountId, cancellationToken);
        if (account is null) return Result.Failure(IdentityErrors.AccountNotFound());
        if (handle is not { Length: 64 } || !handle.All(Uri.IsHexDigit)) return Result.Failure(AccountLifecycleErrors.SessionMissing());
        if (!provider.IsAvailable) return Result.Failure(AccountLifecycleErrors.ProviderUnavailable());
        try
        {
            var session = (await provider.SessionsAsync(account.KeycloakSubjectId, cancellationToken))
                .SingleOrDefault(s => string.Equals(SessionHandle(account.KeycloakSubjectId, s.Id), handle, StringComparison.Ordinal));
            if (session is null) return Result.Failure(AccountLifecycleErrors.SessionMissing());
            return await store.QueueSessionRevocationAsync(account, session.Id,
                Draft(actor, account, "auth.session.revoke.requested", traceId, "outcome", null, "pending"), cancellationToken);
        }
        catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure(AccountLifecycleErrors.ProviderUnavailable()); }
    }
    public async Task<Result> RecoverAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, string? traceId, CancellationToken cancellationToken)
    {
        if (!IsAdmin(actor, programId)) return Result.Failure(AccountLifecycleErrors.Forbidden());
        await store.BeginMutationAsync(accountId, cancellationToken);
        var account = await FindManagedAsync(actor, programId, accountId, cancellationToken);
        if (account is null) return Result.Failure(IdentityErrors.AccountNotFound());
        if (account.Status != AccountStatus.Active) return Result.Failure(IdentityErrors.AccountDisabled());
        if (!provider.IsAvailable) return Result.Failure(AccountLifecycleErrors.ProviderUnavailable());
        var initiated = await audit.AppendAsync(Draft(actor, account, "auth.recovery.initiated", traceId, "outcome", null, "requested"), cancellationToken);
        if (initiated.IsFailure) return Result.Failure(initiated.Error);
        try { await revoker.RevokeAllSessionsAsync(account.KeycloakSubjectId, cancellationToken); await provider.SendRecoveryAsync(account.KeycloakSubjectId, cancellationToken); }
        catch (Exception e) when (IsProviderFailure(e, cancellationToken)) { return Result.Failure(AccountLifecycleErrors.ProviderUnavailable()); }
        var recorded = await audit.AppendAsync(Draft(actor, account, "auth.recovery.requested", traceId, "outcome", null, "requested"), cancellationToken);
        return recorded.IsFailure ? Result.Failure(recorded.Error) : Result.Success();
    }

    private static bool IsAdmin(AuthenticatedAccount actor, Guid programId) => IdentityAdministration.IsAdministrator(AuthorizationSubject.FromAccount(actor), programId);
    private async Task<UserAccount?> FindManagedAsync(AuthenticatedAccount actor, Guid programId, Guid id, CancellationToken ct)
    {
        var account = await store.FindAsync(id, ct);
        return account is not null && !account.IsDeleted && await CanManageAsync(actor, programId, account, ct) ? account : null;
    }
    private async Task<bool> CanManageAsync(AuthenticatedAccount actor, Guid programId, UserAccount account, CancellationToken ct)
    {
        if (!IsAdmin(actor, programId)) return false;
        var assignments = account.Assignments.Where(a => !a.IsDeleted).Select(UserAccountMapper.ToAssignmentView)
            .Concat(await store.AdditionalAssignmentsAsync(account.Id, ct)).ToArray();
        if (assignments.Length == 0) return account.CreatedBy == actor.UserAccountId || account.Id == actor.UserAccountId;
        foreach (var assignment in assignments)
        {
            if (assignment.ScopeIds.Count == 0) return false;
            foreach (var id in assignment.ScopeIds)
                if (!await scopes.BelongsToProgramAsync(programId, assignment.ScopeKind, id, ct)) return false;
        }
        return true;
    }
    private async Task<UserAccount?> SessionOwnerAsync(AuthenticatedAccount actor, Guid programId, Guid id, CancellationToken ct)
    {
        if (actor.Kind != AccountKindDto.Human) return null;
        var account = await store.FindAsync(id, ct);
        if (account is null || account.IsDeleted || account.Kind != AccountKind.Human) return null;
        return actor.UserAccountId == id || await CanManageAsync(actor, programId, account, ct) ? account : null;
    }
    private static bool ValidText(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= max && !text.Any(char.IsControl);
    private static bool IsProviderFailure(Exception e, CancellationToken cancellationToken) => e is HttpRequestException or InvalidOperationException or IOException or TimeoutException || e is OperationCanceledException && !cancellationToken.IsCancellationRequested;
    public static string SessionHandle(string subject, string sessionId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(subject + ":" + sessionId)));
    public static string Revision(UserAccount account) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{account.Id:D}:{account.Status}:{account.DisplayName}")));
    private static ManagedAccountView View(UserAccount a) => new(a.Id, a.BusinessCode, a.DisplayName, a.Status.ToString(), Revision(a));
    private static AuditEventDraft Draft(AuthenticatedAccount actor, UserAccount account, string action, string? traceId, string field, string? before, string? after) =>
        new(actor.UserAccountId, actor.Roles.Any(r => r.RoleCode == WellKnownRoleCodes.SystemAdministrator)
            ? WellKnownRoleCodes.SystemAdministrator : LoginAudit.UnspecifiedRole,
            action, "identity.user_account", account.Id, null, "internal", null, traceId, [AuditChangeField.Value(field, before, after)]);
}
