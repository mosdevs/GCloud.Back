using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Text;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Domain;

/// <summary>
/// Data-driven WBS level definition (FR-STR-01).
/// Adding a level inserts a row here without changing assemblies or code.
/// </summary>
[EntityDescription("تعریف سطح ساختار شکست کار")]
public sealed class WbsLevelDefinition : Entity
{
    public const int MaxCodeLength = 64;
    public const int MaxTitleLength = 150;

    private readonly List<Guid> _allowedParentLevelIds = [];

    [ColumnDescription("نام سطح")]
    public string Title { get; private set; } = string.Empty;

    [ColumnDescription("نام نرمال‌شده سطح")]
    public string TitleNormalized { get; private set; } = string.Empty;

    [ColumnDescription("پذیرش فعالیت")]
    public bool AcceptsActivities { get; private set; }

    [ColumnDescription("سطح پیش‌فرض سامانه")]
    public bool IsSystemDefault { get; private set; }

    [ColumnDescription("فعال بودن سطح")]
    public bool IsActive { get; private set; }

    public IReadOnlyList<Guid> AllowedParentLevelIds => _allowedParentLevelIds;

    public bool AllowsRoot => _allowedParentLevelIds.Count == 0;

    public bool IsActivityLevel =>
        string.Equals(BusinessCode, WellKnownWbsLevelCodes.Activity, StringComparison.Ordinal);

    private WbsLevelDefinition()
    {
    }

    private WbsLevelDefinition(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        string title,
        string titleNormalized,
        IEnumerable<Guid> allowedParentLevelIds,
        bool acceptsActivities,
        bool isSystemDefault)
        : base(id, businessCode, createdAt, createdBy)
    {
        Title = title;
        TitleNormalized = titleNormalized;
        _allowedParentLevelIds.AddRange(allowedParentLevelIds);
        AcceptsActivities = acceptsActivities;
        IsSystemDefault = isSystemDefault;
        IsActive = true;
    }

    public static Result<WbsLevelDefinition> Create(
        IClock clock,
        Guid actorId,
        string code,
        string title,
        IEnumerable<Guid>? allowedParentLevelIds,
        bool acceptsActivities,
        bool isSystemDefault = false)
    {
        ArgumentNullException.ThrowIfNull(clock);

        var normalizedCode = NormalizeCode(code);
        if (normalizedCode is null)
        {
            return Result.Failure<WbsLevelDefinition>(CodingErrors.LevelCodeInvalid());
        }

        var identity = NewIdentity(clock, normalizedCode);
        if (identity.IsFailure)
        {
            return Result.Failure<WbsLevelDefinition>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return CreateWithId(
            id,
            createdAt,
            actorId,
            normalizedCode,
            title,
            allowedParentLevelIds,
            acceptsActivities,
            isSystemDefault);
    }

    internal static Result<WbsLevelDefinition> CreateSeeded(
        Guid id,
        IClock clock,
        Guid actorId,
        string code,
        string title,
        IEnumerable<Guid>? allowedParentLevelIds,
        bool acceptsActivities)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (id == Guid.Empty)
        {
            return Result.Failure<WbsLevelDefinition>(CommonErrors.RequiredField(nameof(Id)));
        }

        var normalizedCode = NormalizeCode(code);
        if (normalizedCode is null)
        {
            return Result.Failure<WbsLevelDefinition>(CodingErrors.LevelCodeInvalid());
        }

        return CreateWithId(
            id,
            clock.UtcNow,
            actorId,
            normalizedCode,
            title,
            allowedParentLevelIds,
            acceptsActivities,
            isSystemDefault: true);
    }

    public Result Update(
        string title,
        IEnumerable<Guid>? allowedParentLevelIds,
        bool acceptsActivities,
        bool isActive)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        var trimmedTitle = NormalizeTitle(title);
        if (trimmedTitle is null)
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(Title)));
        }

        var parents = CopyValidParentIds(allowedParentLevelIds);
        if (parents is null)
        {
            return Result.Failure(CodingErrors.ParentLevelInvalid());
        }

        Title = trimmedTitle;
        TitleNormalized = PersianTextNormalization.Normalize(trimmedTitle);
        _allowedParentLevelIds.Clear();
        _allowedParentLevelIds.AddRange(parents);
        AcceptsActivities = acceptsActivities;
        IsActive = isActive;
        return Result.Success();
    }

    public bool CanHaveParent(WbsLevelDefinition? parentLevel)
    {
        if (parentLevel is null)
        {
            return AllowsRoot;
        }

        if (_allowedParentLevelIds.Contains(parentLevel.Id))
        {
            return true;
        }

        // Custom data-defined levels that set AcceptsActivities = true accept activity children without code edits.
        return IsActivityLevel && parentLevel.AcceptsActivities;
    }

    private static Result<WbsLevelDefinition> CreateWithId(
        Guid id,
        Instant createdAt,
        Guid actorId,
        string normalizedCode,
        string title,
        IEnumerable<Guid>? allowedParentLevelIds,
        bool acceptsActivities,
        bool isSystemDefault)
    {
        if (actorId == Guid.Empty)
        {
            return Result.Failure<WbsLevelDefinition>(CommonErrors.RequiredField(nameof(CreatedBy)));
        }

        var trimmedTitle = NormalizeTitle(title);
        if (trimmedTitle is null)
        {
            return Result.Failure<WbsLevelDefinition>(CommonErrors.RequiredField(nameof(Title)));
        }

        var parents = CopyValidParentIds(allowedParentLevelIds);
        if (parents is null)
        {
            return Result.Failure<WbsLevelDefinition>(CodingErrors.ParentLevelInvalid());
        }

        return Result.Success(
            new WbsLevelDefinition(
                id,
                normalizedCode,
                createdAt,
                actorId,
                trimmedTitle,
                PersianTextNormalization.Normalize(trimmedTitle),
                parents,
                acceptsActivities,
                isSystemDefault));
    }

    private static string? NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var trimmed = code.Trim();
        if (trimmed.Length > MaxCodeLength)
        {
            return null;
        }

        if (trimmed[0] is < 'a' or > 'z')
        {
            return null;
        }

        for (var i = 1; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];
            if (ch is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
            {
                return null;
            }
        }

        return trimmed;
    }

    private static string? NormalizeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var trimmed = title.Trim();
        return trimmed.Length > MaxTitleLength ? null : trimmed;
    }

    private static List<Guid>? CopyValidParentIds(IEnumerable<Guid>? allowedParentLevelIds)
    {
        if (allowedParentLevelIds is null)
        {
            return [];
        }

        var list = new List<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var id in allowedParentLevelIds)
        {
            if (id == Guid.Empty)
            {
                return null;
            }

            if (seen.Add(id))
            {
                list.Add(id);
            }
        }

        list.Sort();
        return list;
    }
}
