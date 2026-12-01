using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.SharedKernel.Persistence;

public abstract class PublishedFact : Entity
{
    [ColumnDescription("آغاز اعتبار کسب‌وکار")]
    public Instant ValidFrom { get; private set; }

    [ColumnDescription("پایان اعتبار کسب‌وکار")]
    public Instant? ValidTo { get; private set; }

    [ColumnDescription("زمان ثبت در سامانه")]
    public Instant? RecordedAt { get; private set; }

    [ColumnDescription("پایان بازه ثبت")]
    public Instant? RecordedTo { get; private set; }

    [ColumnDescription("شناسه ردیف جایگزین‌شده")]
    public Guid? SupersedesId { get; private set; }

    public bool IsPublished => RecordedAt is not null;

    protected PublishedFact()
    {
    }

    protected PublishedFact(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Instant validFrom,
        Instant? validTo)
        : base(id, businessCode, createdAt, createdBy)
    {
        ValidFrom = validFrom;
        ValidTo = validTo;
    }

    public Result SetValidity(Instant validFrom, Instant? validTo)
    {
        var draft = EnsureDraft();
        if (draft.IsFailure)
        {
            return draft;
        }

        if (validTo is not null && validTo <= validFrom)
        {
            return Result.Failure(CommonErrors.InvertedDateRange());
        }

        ValidFrom = validFrom;
        ValidTo = validTo;
        return Result.Success();
    }

    public override Result RenameBusinessCode(string newBusinessCode)
    {
        var draft = EnsureDraft();
        if (draft.IsFailure)
        {
            return draft;
        }

        return base.RenameBusinessCode(newBusinessCode);
    }

    /// <summary>
    /// First publish of a non-correction draft. Correction drafts must use
    /// <see cref="PublishAsCorrectionOf"/>.
    /// </summary>
    public Result Publish(Instant recordedAt)
    {
        if (IsPublished)
        {
            return Result.Failure(CommonErrors.PublishedFactImmutable());
        }

        if (SupersedesId is not null)
        {
            return Result.Failure(CommonErrors.CorrectionRequiresOpenPrior());
        }

        RecordedAt = recordedAt;
        return Result.Success();
    }

    public Result PublishAsCorrectionOf(PublishedFact prior, Instant recordedAt)
    {
        ArgumentNullException.ThrowIfNull(prior);

        if (IsPublished)
        {
            return Result.Failure(CommonErrors.PublishedFactImmutable());
        }

        if (!prior.IsPublished || prior.RecordedTo is not null)
        {
            return Result.Failure(CommonErrors.CorrectionRequiresOpenPrior());
        }

        if (prior.RecordedAt is null || recordedAt <= prior.RecordedAt.Value)
        {
            return Result.Failure(CommonErrors.InvertedDateRange());
        }

        if (SupersedesId is not null && SupersedesId != prior.Id)
        {
            return Result.Failure(CommonErrors.CorrectionRequiresOpenPrior());
        }

        var close = prior.CloseForCorrection(recordedAt);
        if (close.IsFailure)
        {
            return close;
        }

        SupersedesId = prior.Id;
        RecordedAt = recordedAt;
        return Result.Success();
    }

    protected Result CloseForCorrection(Instant recordedTo)
    {
        if (!IsPublished)
        {
            return Result.Failure(CommonErrors.PublishedFactImmutable());
        }

        if (RecordedTo is not null)
        {
            return Result.Failure(CommonErrors.PublishedFactImmutable());
        }

        if (RecordedAt is null || recordedTo <= RecordedAt.Value)
        {
            return Result.Failure(CommonErrors.InvertedDateRange());
        }

        RecordedTo = recordedTo;
        return Result.Success();
    }

    /// <summary>
    /// Links a draft row to the published prior it will supersede. Does not close the prior.
    /// </summary>
    protected Result LinkSupersedes(PublishedFact prior)
    {
        ArgumentNullException.ThrowIfNull(prior);

        var draft = EnsureDraft();
        if (draft.IsFailure)
        {
            return draft;
        }

        if (!prior.IsPublished || prior.RecordedTo is not null)
        {
            return Result.Failure(CommonErrors.CorrectionRequiresOpenPrior());
        }

        SupersedesId = prior.Id;
        return Result.Success();
    }

    public Result EnsureDraft()
    {
        if (IsPublished)
        {
            return Result.Failure(CommonErrors.PublishedFactImmutable());
        }

        return Result.Success();
    }
}
