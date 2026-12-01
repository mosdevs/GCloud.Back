using GovCloud.SharedKernel.Ids;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Persistence.IntegrationTests.Lab;

[EntityDescription("یادداشت آزمایشی")]
public sealed class LabNote : PublishedFact
{
    [ColumnDescription("متن یادداشت")]
    public string Body { get; private set; } = string.Empty;

    private LabNote()
    {
    }

    private LabNote(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Instant validFrom,
        string body)
        : base(id, businessCode, createdAt, createdBy, validFrom, validTo: null)
    {
        Body = body;
    }

    public static Result<LabNote> Draft(IClock clock, Guid actorId, string businessCode, string body, Instant validFrom)
    {
        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<LabNote>(identity.Error);
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure<LabNote>(CommonErrors.RequiredField(nameof(Body)));
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(new LabNote(id, businessCode, createdAt, actorId, validFrom, body));
    }

    public Result ReviseBody(string body)
    {
        var draft = EnsureDraft();
        if (draft.IsFailure)
        {
            return draft;
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(Body)));
        }

        Body = body;
        return Result.Success();
    }

    public static Result<LabNote> CreateCorrectionDraft(
        LabNote prior,
        IClock clock,
        Guid actorId,
        string businessCode,
        string body,
        Instant validFrom)
    {
        ArgumentNullException.ThrowIfNull(prior);
        if (!prior.IsPublished)
        {
            return Result.Failure<LabNote>(CommonErrors.CorrectionRequiresOpenPrior());
        }

        if (prior.RecordedTo is not null)
        {
            return Result.Failure<LabNote>(CommonErrors.CorrectionRequiresOpenPrior());
        }

        var draft = Draft(clock, actorId, businessCode, body, validFrom);
        if (draft.IsFailure)
        {
            return draft;
        }

        var link = draft.Value.LinkSupersedes(prior);
        if (link.IsFailure)
        {
            return Result.Failure<LabNote>(link.Error);
        }

        return draft;
    }
}
