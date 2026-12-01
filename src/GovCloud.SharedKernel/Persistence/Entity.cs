using GovCloud.SharedKernel.Ids;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Persistence;

public abstract class Entity
{
    [ColumnDescription("شناسه داخلی")]
    public Guid Id { get; private set; }

    [ColumnDescription("کد معنادار کسب‌وکار")]
    public string BusinessCode { get; private set; } = string.Empty;

    [ColumnDescription("زمان ایجاد")]
    public Instant CreatedAt { get; private set; }

    [ColumnDescription("ایجادکننده")]
    public Guid CreatedBy { get; private set; }

    [ColumnDescription("زمان حذف منطقی")]
    public Instant? DeletedAt { get; private set; }

    [ColumnDescription("حذف‌کننده")]
    public Guid? DeletedBy { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    protected Entity()
    {
    }

    protected Entity(Guid id, string businessCode, Instant createdAt, Guid createdBy)
    {
        Id = id;
        BusinessCode = businessCode;
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    protected static Result<(Guid Id, Instant CreatedAt)> NewIdentity(IClock clock, string businessCode)
    {
        if (string.IsNullOrWhiteSpace(businessCode))
        {
            return Result.Failure<(Guid, Instant)>(CommonErrors.RequiredField(nameof(BusinessCode)));
        }

        var createdAt = clock.UtcNow;
        return Result.Success((EntityId.New(createdAt), createdAt));
    }

    public virtual Result RenameBusinessCode(string newBusinessCode)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        if (string.IsNullOrWhiteSpace(newBusinessCode))
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(BusinessCode)));
        }

        BusinessCode = newBusinessCode;
        return Result.Success();
    }

    public Result SoftDelete(Instant deletedAt, Guid deletedBy)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
        return Result.Success();
    }
}
