using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Persistence.IntegrationTests.Lab;

/// <summary>
/// Project-scoped row used only to prove subproject row level security until a coding module exists.
/// </summary>
[EntityDescription("ردیف آزمایشی محدوده زیرپروژه")]
public sealed class LabProjectRow : Entity
{
    [ColumnDescription("شناسه زیرپروژه")]
    public Guid SubprojectId { get; private set; }

    [ColumnDescription("طبقه‌بندی")]
    public string ClassificationCode { get; private set; } = DataClassification.NormalCode;

    public DataClassification Classification =>
        DataClassification.TryParse(ClassificationCode, out var classification)
            ? classification
            : default;

    private LabProjectRow()
    {
    }

    private LabProjectRow(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid subprojectId,
        DataClassification classification)
        : base(id, businessCode, createdAt, createdBy)
    {
        SubprojectId = subprojectId;
        ClassificationCode = classification.Code;
    }

    public static Result<LabProjectRow> Create(IClock clock, Guid actorId, string businessCode, Guid subprojectId) =>
        Create(clock, actorId, businessCode, subprojectId, DataClassification.Normal);

    public static Result<LabProjectRow> Create(
        IClock clock,
        Guid actorId,
        string businessCode,
        Guid subprojectId,
        DataClassification classification)
    {
        if (subprojectId == Guid.Empty)
        {
            return Result.Failure<LabProjectRow>(CommonErrors.RequiredField(nameof(SubprojectId)));
        }

        if (!classification.IsDefined)
        {
            return Result.Failure<LabProjectRow>(CommonErrors.RequiredField(nameof(ClassificationCode)));
        }

        var identity = NewIdentity(clock, businessCode);
        if (identity.IsFailure)
        {
            return Result.Failure<LabProjectRow>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        return Result.Success(new LabProjectRow(id, businessCode, createdAt, actorId, subprojectId, classification));
    }
}
