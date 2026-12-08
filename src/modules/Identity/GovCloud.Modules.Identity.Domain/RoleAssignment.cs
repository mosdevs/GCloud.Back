using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// One role granted to a user with a scope kind and zero-or-more scope identifiers.
/// Empty scope ids on starred roles mean no detailed data (fail-closed), never "all data".
/// </summary>
[EntityDescription("تخصیص نقش به حساب کاربری")]
public sealed class RoleAssignment : Entity
{
    private readonly List<Guid> _scopeIds = [];

    [ColumnDescription("شناسه حساب کاربری")]
    public Guid UserAccountId { get; private set; }

    [ColumnDescription("شناسه تعریف نقش")]
    public Guid RoleDefinitionId { get; private set; }

    [ColumnDescription("کد پایدار نقش در زمان تخصیص")]
    public string RoleCode { get; private set; } = string.Empty;

    [ColumnDescription("آیا نقش در زمان تخصیص ستاره‌دار بوده است")]
    public bool RequiresExplicitScope { get; private set; }

    [ColumnDescription("نوع محدوده")]
    public ScopeKind ScopeKind { get; private set; }

    [ColumnDescription("نسخه خوش بینانه تخصیص محدوده")]
    public long Version { get; private set; } = 1;

    [ColumnDescription("شناسه‌های محدوده")]
    public IReadOnlyList<Guid> ScopeIds => _scopeIds;

    private RoleAssignment()
    {
    }

    private RoleAssignment(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid userAccountId,
        RoleDefinition role,
        ScopeKind scopeKind,
        IReadOnlyList<Guid> scopeIds)
        : base(id, businessCode, createdAt, createdBy)
    {
        UserAccountId = userAccountId;
        RoleDefinitionId = role.Id;
        RoleCode = role.Code;
        RequiresExplicitScope = role.RequiresExplicitScope;
        ScopeKind = scopeKind;
        _scopeIds.AddRange(scopeIds);
    }

    public static Result<RoleAssignment> Create(
        IClock clock,
        Guid actorId,
        Guid userAccountId,
        RoleDefinition role,
        ScopeKind scopeKind,
        IEnumerable<Guid> scopeIds)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(scopeIds);

        var normalizedScopes = NormalizeScopes(scopeIds);
        var kindCheck = ValidateScopeKind(role, scopeKind, normalizedScopes);
        if (kindCheck.IsFailure)
        {
            return Result.Failure<RoleAssignment>(kindCheck.Error);
        }

        var businessCode = $"{role.Code}:{scopeKind}:{string.Join(',', normalizedScopes.OrderBy(id => id))}";
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<RoleAssignment>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new RoleAssignment(id, businessCode, createdAt, actorId, userAccountId, role, scopeKind, normalizedScopes));
    }

    /// <summary>
    /// Whether this assignment alone unlocks detailed project/contract data for authorization (stage 6 consumes this).
    /// </summary>
    public bool GrantsDetailedDataAccess
    {
        get
        {
            if (RequiresExplicitScope)
            {
                return (ScopeKind is ScopeKind.Subproject or ScopeKind.Contract) && _scopeIds.Count > 0;
            }

            return ScopeKind == ScopeKind.Program && _scopeIds.Count > 0;
        }
    }

    public bool CoversScope(ScopeKind kind, Guid scopeId) =>
        GrantsDetailedDataAccess
        && ScopeKind == kind
        && _scopeIds.Contains(scopeId);

    public Result ChangeScopes(RoleDefinition role, ScopeKind kind, IEnumerable<Guid> scopeIds)
    {
        var normalized = NormalizeScopes(scopeIds);
        var validation = ValidateScopeKind(role, kind, normalized);
        if (validation.IsFailure) return validation;
        if (IsDeleted || role.Id != RoleDefinitionId) return Result.Failure(IdentityErrors.InvalidScopeKindForRole());
        ScopeKind = kind;
        _scopeIds.Clear();
        _scopeIds.AddRange(normalized);
        Version = checked(Version + 1);
        return Result.Success();
    }

    internal static Result ValidateScopeKind(
        RoleDefinition role,
        ScopeKind scopeKind,
        IReadOnlyList<Guid> scopeIds)
    {
        if (!role.Allows(scopeKind))
        {
            return Result.Failure(IdentityErrors.InvalidScopeKindForRole());
        }

        if (!role.RequiresExplicitScope && scopeIds.Count == 0)
        {
            return Result.Failure(IdentityErrors.ProgramScopeRequired());
        }

        return Result.Success();
    }

    private static IReadOnlyList<Guid> NormalizeScopes(IEnumerable<Guid> scopeIds)
    {
        return scopeIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();
    }
}
