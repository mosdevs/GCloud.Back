using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Text;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Domain;

[EntityDescription("واحد ساختار شکست سازمانی")]
public sealed class ObsUnit : Entity
{
    public const int MaxCodeLength = 100;
    public const int MaxTitleLength = 250;

    [ColumnDescription("شناسه واحد والد")]
    public Guid? ParentId { get; private set; }

    [ColumnDescription("عنوان واحد")]
    public string Title { get; private set; } = string.Empty;

    [ColumnDescription("عنوان نرمال‌شده واحد")]
    public string TitleNormalized { get; private set; } = string.Empty;

    [ColumnDescription("وضعیت فعال")]
    public bool IsActive { get; private set; }

    private ObsUnit() { }

    public static Result<ObsUnit> Create(IClock clock, Guid actorId, string code, string title, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(clock);
        if (actorId == Guid.Empty || parentId == Guid.Empty)
        {
            return Result.Failure<ObsUnit>(CodingErrors.ObsInvalid());
        }

        var cleanCode = code?.Trim() ?? string.Empty;
        var cleanTitle = title?.Trim() ?? string.Empty;
        if (cleanCode.Length is 0 or > MaxCodeLength || cleanTitle.Length is 0 or > MaxTitleLength)
        {
            return Result.Failure<ObsUnit>(CodingErrors.ObsInvalid());
        }

        var identity = NewIdentity(clock, cleanCode);
        if (identity.IsFailure)
        {
            return Result.Failure<ObsUnit>(identity.Error);
        }

        return Result.Success(new ObsUnit(identity.Value.Id, cleanCode, identity.Value.CreatedAt, actorId)
        {
            ParentId = parentId,
            Title = cleanTitle,
            TitleNormalized = PersianTextNormalization.Normalize(cleanTitle),
            IsActive = true,
        });
    }

    private ObsUnit(Guid id, string code, Instant createdAt, Guid actorId) : base(id, code, createdAt, actorId) { }

    public Result Update(string title, bool isActive)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        var cleanTitle = title?.Trim() ?? string.Empty;
        if (cleanTitle.Length is 0 or > MaxTitleLength)
        {
            return Result.Failure(CodingErrors.ObsInvalid());
        }

        Title = cleanTitle;
        TitleNormalized = PersianTextNormalization.Normalize(cleanTitle);
        IsActive = isActive;
        return Result.Success();
    }
}
