using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Local account mapped to a Keycloak subject. Business roles live here, not in token claims (USR-01).
/// </summary>
[EntityDescription("حساب کاربری محلی")]
public sealed class UserAccount : Entity
{
    private readonly List<RoleAssignment> _assignments = [];

    [ColumnDescription("شناسه موضوع Keycloak")]
    public string KeycloakSubjectId { get; private set; } = string.Empty;

    [ColumnDescription("نام نمایشی")]
    public string DisplayName { get; private set; } = string.Empty;

    [ColumnDescription("نوع حساب")]
    public AccountKind Kind { get; private set; }

    [ColumnDescription("وضعیت حساب")]
    public AccountStatus Status { get; private set; }

    /// <summary>Protected bootstrap capability. Scoped management APIs never accept or modify this flag.</summary>
    [ColumnDescription("مجوز حفاظت شده خواندن ممیزی سراسری؛ فقط راه اندازی مصوب")]
    public bool CanReadGlobalAudit { get; private set; }

    public IReadOnlyList<RoleAssignment> Assignments => _assignments;

    private UserAccount()
    {
    }

    private UserAccount(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        string keycloakSubjectId,
        string displayName,
        AccountKind kind)
        : base(id, businessCode, createdAt, createdBy)
    {
        KeycloakSubjectId = keycloakSubjectId;
        DisplayName = displayName;
        Kind = kind;
        Status = AccountStatus.Active;
    }

    public static Result<UserAccount> Register(
        IClock clock,
        Guid actorId,
        string businessCode,
        string keycloakSubjectId,
        string displayName,
        AccountKind kind = AccountKind.Human)
    {
        ArgumentNullException.ThrowIfNull(clock);

        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<UserAccount>(identity.Error);
        }

        if (string.IsNullOrWhiteSpace(keycloakSubjectId))
        {
            return Result.Failure<UserAccount>(CommonErrors.RequiredField(nameof(KeycloakSubjectId)));
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 200 || displayName.Any(char.IsControl))
        {
            return Result.Failure<UserAccount>(CommonErrors.RequiredField(nameof(DisplayName)));
        }

        if (businessCode.Trim().Length > 100 || businessCode.Any(char.IsControl) || !Enum.IsDefined(kind))
        {
            return Result.Failure<UserAccount>(CommonErrors.RequiredField(nameof(BusinessCode)));
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new UserAccount(
                id,
                businessCode.Trim(),
                createdAt,
                actorId,
                keycloakSubjectId.Trim(),
                displayName.Trim(),
                kind));
    }

    /// <summary>
    /// Marks the local account disabled. Session revoke and the security outbox event are applied by account deactivation.
    /// </summary>
    public Result Disable()
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        if (Status == AccountStatus.Disabled)
        {
            return Result.Failure(IdentityErrors.AccountDisabled());
        }

        Status = AccountStatus.Disabled;
        return Result.Success();
    }

    public Result UpdateDisplayName(string displayName)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 200 || displayName.Any(char.IsControl))
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(DisplayName)));
        }

        DisplayName = displayName.Trim();
        return Result.Success();
    }

    public Result Suspend()
    {
        if (IsDeleted || Status != AccountStatus.Active)
        {
            return Result.Failure(IdentityErrors.AccountDisabled());
        }

        Status = AccountStatus.Suspended;
        return Result.Success();
    }

    public Result Reactivate()
    {
        if (IsDeleted || Status is not (AccountStatus.Disabled or AccountStatus.Suspended))
        {
            return Result.Failure(IdentityErrors.AccountDisabled());
        }

        Status = AccountStatus.Active;
        return Result.Success();
    }

    public Result AssignRole(
        IClock clock,
        Guid actorId,
        RoleDefinition role,
        ScopeKind scopeKind,
        IEnumerable<Guid> scopeIds)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(scopeIds);

        if (IsDeleted || Status != AccountStatus.Active)
        {
            return Result.Failure(IdentityErrors.AccountDisabled());
        }

        if (Kind == AccountKind.Machine
            && !string.Equals(role.Code, WellKnownRoleCodes.MachineAccount, StringComparison.Ordinal))
        {
            return Result.Failure(IdentityErrors.MachineRoleRequired());
        }

        if (Kind == AccountKind.Human
            && string.Equals(role.Code, WellKnownRoleCodes.MachineAccount, StringComparison.Ordinal))
        {
            return Result.Failure(IdentityErrors.MachineRoleForbidden());
        }

        var assignment = RoleAssignment.Create(clock, actorId, Id, role, scopeKind, scopeIds);
        if (assignment.IsFailure)
        {
            return Result.Failure(assignment.Error);
        }

        if (Kind == AccountKind.Machine
            && assignment.Value.ScopeKind == ScopeKind.Subproject
            && assignment.Value.ScopeIds.Count > 1)
        {
            return Result.Failure(IdentityErrors.MachineSubprojectSpan());
        }

        if (_assignments.Any(existing => !existing.IsDeleted && existing.RoleDefinitionId == assignment.Value.RoleDefinitionId))
        {
            return Result.Failure(IdentityErrors.DuplicateRoleAssignment());
        }

        _assignments.Add(assignment.Value);
        return Result.Success();
    }

    public IReadOnlyList<Guid> ScopeIdsFor(string roleCode, ScopeKind scopeKind) =>
        _assignments
            .Where(a => a.RoleCode == roleCode && a.ScopeKind == scopeKind)
            .SelectMany(a => a.ScopeIds)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

    public bool CanAccessDetailedData(ScopeKind scopeKind, Guid scopeId) =>
        Status == AccountStatus.Active
        && !IsDeleted
        && _assignments.Any(a => a.CoversScope(scopeKind, scopeId));

    /// <summary>
    /// Interactive browser login is for humans only. Machine accounts use client credentials.
    /// </summary>
    public bool AllowsInteractiveLogin => Kind == AccountKind.Human;

    /// <summary>
    /// Inbox participation is stage 9. Machine accounts never join a human work queue.
    /// </summary>
    public bool CanParticipateInInbox() =>
        Kind == AccountKind.Human && Status == AccountStatus.Active && !IsDeleted;

    public bool RequiresMfa() =>
        MfaRequirement.AccountRequiresMfa(Kind, _assignments.Select(a => a.RoleCode));
}
