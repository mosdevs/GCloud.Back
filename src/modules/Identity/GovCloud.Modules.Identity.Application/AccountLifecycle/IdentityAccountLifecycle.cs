using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Identity.Application;

public sealed record ProviderSession(string Id, long StartedMilliseconds, long LastAccessMilliseconds);

public interface IIdentityProviderAccounts
{
    bool IsAvailable { get; }
    Task<string> CreateDisabledAsync(string username, string email, CancellationToken cancellationToken);
    Task EnableAndRevokeAsync(string subject, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderSession>> SessionsAsync(string subject, CancellationToken cancellationToken);
    Task RevokeSessionAsync(string subject, string sessionId, CancellationToken cancellationToken);
    Task SendRecoveryAsync(string subject, CancellationToken cancellationToken);
}

/// <summary>Human admission checks the signed provider sid; no token value crosses this port.</summary>
public interface IIdentitySessionAdmission
{
    bool Enabled { get; }
    Task<bool> IsActiveAsync(string subject, string? sessionId, CancellationToken cancellationToken);
}

public interface IIdentityAccountStore
{
    Task BeginMutationAsync(Guid id, CancellationToken cancellationToken);
    Task<Result> QueueSessionRevocationAsync(UserAccount account, string sessionId, AuditEventDraft audit, CancellationToken cancellationToken);
    Task<UserAccount?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<RoleAssignmentView>> AdditionalAssignmentsAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<UserAccount>> ListCandidatesAsync(Guid actorId, int offset, int limit, CancellationToken cancellationToken);
    Task<Result> SaveAsync(UserAccount account, bool creating, bool revokeSessions, AuditEventDraft audit, CancellationToken cancellationToken);
}

public interface IIdentityAccountService
{
    Task<Result<IReadOnlyList<ManagedAccountView>>> ListAsync(AuthenticatedAccount actor, Guid programId, int offset, int limit, CancellationToken cancellationToken);
    Task<Result<ManagedAccountView>> GetAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, CancellationToken cancellationToken);
    Task<Result<ManagedAccountView>> CreateAsync(AuthenticatedAccount actor, Guid programId, CreateManagedAccount command, string? traceId, CancellationToken cancellationToken);
    Task<Result<ManagedAccountView>> UpdateAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, UpdateManagedAccount command, string? traceId, CancellationToken cancellationToken);
    Task<Result<ManagedAccountView>> ChangeStatusAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, ChangeManagedAccountStatus command, string? traceId, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<AccountSessionView>>> SessionsAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, CancellationToken cancellationToken);
    Task<Result> RevokeSessionAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, string handle, string? traceId, CancellationToken cancellationToken);
    Task<Result> RecoverAsync(AuthenticatedAccount actor, Guid programId, Guid accountId, string? traceId, CancellationToken cancellationToken);
}

public static class AccountLifecycleErrors
{
    public static Error Forbidden() => new("identity.account_forbidden", "اجازه مدیریت این حساب را ندارید.");
    public static Error Invalid() => new("identity.account_input_invalid", "مشخصات حساب معتبر نیست.");
    public static Error Conflict() => new("identity.account_revision_conflict", "حساب تغییر کرده است؛ اطلاعات تازه را دریافت کنید.");
    public static Error ProviderUnavailable() => new("identity.provider_unavailable", "خدمت هویت در دسترس نیست؛ عملیات کامل نشده است.");
    public static Error Duplicate() => new("identity.account_duplicate", "شناسه حساب یا نام ورود تکراری است.");
    public static Error SessionMissing() => new("identity.session_not_found", "نشست مورد نظر پیدا نشد.");
}
