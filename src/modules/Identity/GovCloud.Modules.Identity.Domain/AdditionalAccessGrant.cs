using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Temporary elevated role (ACC-06). Active only on the half-open window
/// <see cref="StartsAt"/> inclusive through <see cref="ExpiresAt"/> exclusive.
/// </summary>
[EntityDescription("دسترسی اضافه با انقضا")]
public sealed class AdditionalAccessGrant : Entity
{
    public const int MaxReasonLength = 500;

    private readonly List<Guid> _scopeIds = [];

    [ColumnDescription("ذی‌نفع دسترسی اضافه")]
    public Guid UserAccountId { get; private set; }

    [ColumnDescription("شناسه تعریف نقش ارتقایافته")]
    public Guid RoleDefinitionId { get; private set; }

    [ColumnDescription("کد پایدار نقش در زمان اعطا")]
    public string RoleCode { get; private set; } = string.Empty;

    [ColumnDescription("آیا نقش در زمان اعطا ستاره‌دار بوده است")]
    public bool RequiresExplicitScope { get; private set; }

    [ColumnDescription("نوع محدوده")]
    public ScopeKind ScopeKind { get; private set; }

    [ColumnDescription("شناسه‌های محدوده")]
    public IReadOnlyList<Guid> ScopeIds => _scopeIds;

    [ColumnDescription("شروع دسترسی اضافه")]
    public Instant StartsAt { get; private set; }

    [ColumnDescription("انقضای دسترسی اضافه")]
    public Instant ExpiresAt { get; private set; }

    [ColumnDescription("دلیل دسترسی اضافه")]
    public string Reason { get; private set; } = string.Empty;

    /// <summary>
    /// Same fail-closed rule as <see cref="RoleAssignment.GrantsDetailedDataAccess"/>.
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

    private AdditionalAccessGrant()
    {
    }

    private AdditionalAccessGrant(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid userAccountId,
        RoleDefinition role,
        ScopeKind scopeKind,
        IReadOnlyList<Guid> scopeIds,
        Instant startsAt,
        Instant expiresAt,
        string reason)
        : base(id, businessCode, createdAt, createdBy)
    {
        UserAccountId = userAccountId;
        RoleDefinitionId = role.Id;
        RoleCode = role.Code;
        RequiresExplicitScope = role.RequiresExplicitScope;
        ScopeKind = scopeKind;
        _scopeIds.AddRange(scopeIds);
        StartsAt = startsAt;
        ExpiresAt = expiresAt;
        Reason = reason;
    }

    /// <summary>
    /// True while the row is not deleted and <paramref name="now"/> is inside [StartsAt, ExpiresAt).
    /// </summary>
    public bool IsActiveAt(Instant now) =>
        !IsDeleted && StartsAt <= now && now < ExpiresAt;

    public static Result<AdditionalAccessGrant> Create(
        IClock clock,
        Guid actorId,
        Guid userAccountId,
        RoleDefinition role,
        ScopeKind scopeKind,
        IEnumerable<Guid> scopeIds,
        Instant startsAt,
        Instant expiresAt,
        string reason)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(role);
        ArgumentNullException.ThrowIfNull(scopeIds);

        if (actorId == Guid.Empty)
        {
            return Result.Failure<AdditionalAccessGrant>(CommonErrors.RequiredField(nameof(actorId)));
        }

        if (userAccountId == Guid.Empty)
        {
            return Result.Failure<AdditionalAccessGrant>(CommonErrors.RequiredField(nameof(userAccountId)));
        }

        if (expiresAt <= startsAt)
        {
            return Result.Failure<AdditionalAccessGrant>(CommonErrors.InvertedDateRange());
        }

        var reasonCheck = NormalizeReason(reason);
        if (reasonCheck.IsFailure)
        {
            return Result.Failure<AdditionalAccessGrant>(reasonCheck.Error);
        }

        var normalizedScopes = NormalizeScopes(scopeIds);
        var kindCheck = RoleAssignment.ValidateScopeKind(role, scopeKind, normalizedScopes);
        if (kindCheck.IsFailure)
        {
            return Result.Failure<AdditionalAccessGrant>(kindCheck.Error);
        }

        var scopeKey = normalizedScopes.Count == 0
            ? "none"
            : string.Join('-', normalizedScopes.Select(id => id.ToString("N")));
        var businessCode =
            $"access:{userAccountId:N}:{role.Code}:{scopeKind}:{scopeKey}:{startsAt.UtcDateTimeOffset:yyyyMMddHHmmss}:{expiresAt.UtcDateTimeOffset:yyyyMMddHHmmss}";
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<AdditionalAccessGrant>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new AdditionalAccessGrant(
                id,
                businessCode,
                createdAt,
                actorId,
                userAccountId,
                role,
                scopeKind,
                normalizedScopes,
                startsAt,
                expiresAt,
                reasonCheck.Value));
    }

    private static Result<string> NormalizeReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure<string>(CommonErrors.RequiredField(nameof(Reason)));
        }

        var trimmed = reason.Trim();
        if (trimmed.Length > MaxReasonLength || trimmed.Any(char.IsControl))
        {
            return Result.Failure<string>(IdentityErrors.AdditionalAccessReasonInvalid());
        }

        return Result.Success(trimmed);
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
