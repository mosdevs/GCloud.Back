using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Identity.Domain;

/// <summary>
/// Configurable business role. <see cref="RequiresExplicitScope"/> mirrors matrix "star" roles (ACC-06).
/// </summary>
[EntityDescription("تعریف نقش کسب‌وکار")]
public sealed class RoleDefinition : Entity
{
    private readonly List<ScopeKind> _allowedScopeKinds = [];

    [ColumnDescription("کد پایدار نقش")]
    public string Code => BusinessCode;

    [ColumnDescription("نام نمایشی قابل پیکربندی")]
    public string DisplayName { get; private set; } = string.Empty;

    [ColumnDescription("آیا نقش ستاره‌دار ماتریس است و محدوده صریح می‌خواهد")]
    public bool RequiresExplicitScope { get; private set; }

    [ColumnDescription("گونه‌های محدوده مجاز")]
    public IReadOnlyList<ScopeKind> AllowedScopeKinds => _allowedScopeKinds;

    private RoleDefinition()
    {
    }

    private RoleDefinition(
        Guid id,
        string code,
        Instant createdAt,
        Guid createdBy,
        string displayName,
        bool requiresExplicitScope,
        IReadOnlyList<ScopeKind> allowedScopeKinds)
        : base(id, code, createdAt, createdBy)
    {
        DisplayName = displayName;
        RequiresExplicitScope = requiresExplicitScope;
        _allowedScopeKinds.AddRange(allowedScopeKinds);
    }

    public static Result<RoleDefinition> Create(
        IClock clock,
        Guid actorId,
        string code,
        string displayName,
        bool requiresExplicitScope,
        IReadOnlyList<ScopeKind> allowedScopeKinds)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(allowedScopeKinds);

        var identity = NewIdentity(clock, code);
        if (identity.IsFailure)
        {
            return Result.Failure<RoleDefinition>(identity.Error);
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return Result.Failure<RoleDefinition>(CommonErrors.RequiredField(nameof(DisplayName)));
        }

        var policy = ValidateScopePolicy(requiresExplicitScope, allowedScopeKinds);
        if (policy.IsFailure)
        {
            return Result.Failure<RoleDefinition>(policy.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(
            new RoleDefinition(
                id,
                code.Trim(),
                createdAt,
                actorId,
                displayName.Trim(),
                requiresExplicitScope,
                allowedScopeKinds.Distinct().OrderBy(kind => kind).ToArray()));
    }

    public Result RenameDisplay(string displayName)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(DisplayName)));
        }

        DisplayName = displayName.Trim();
        return Result.Success();
    }

    public bool Allows(ScopeKind scopeKind) => _allowedScopeKinds.Contains(scopeKind);

    internal static Result ValidateScopePolicy(bool requiresExplicitScope, IReadOnlyList<ScopeKind> allowedScopeKinds)
    {
        if (allowedScopeKinds.Count == 0)
        {
            return Result.Failure(IdentityErrors.ScopePolicyInvalid());
        }

        if (requiresExplicitScope)
        {
            if (allowedScopeKinds.Contains(ScopeKind.Program)
                || allowedScopeKinds.Any(kind => kind is not (ScopeKind.Subproject or ScopeKind.Contract)))
            {
                return Result.Failure(IdentityErrors.ScopePolicyInvalid());
            }

            return Result.Success();
        }

        if (allowedScopeKinds.Count != 1 || allowedScopeKinds[0] != ScopeKind.Program)
        {
            return Result.Failure(IdentityErrors.ScopePolicyInvalid());
        }

        return Result.Success();
    }
}
