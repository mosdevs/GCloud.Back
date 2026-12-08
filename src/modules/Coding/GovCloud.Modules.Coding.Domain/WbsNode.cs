using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Text;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Domain;

/// <summary>
/// Work Breakdown Structure tree node (FR-STR-01, DB-03, DB-05, ACC-04).
/// Internal Id stays immutable; meaningful BusinessCode changes are added in P083/P084.
/// </summary>
[EntityDescription("گره ساختار شکست کار")]
public sealed class WbsNode : Entity
{
    public const int MaxTitleLength = 250;
    public const int MaxCodeLength = 100;
    public const int MaxDescriptionLength = 4000;
    public const int MaxLabelLength = 100;

    [ColumnDescription("شرح جزء")]
    public string? Description { get; private set; }

    [ColumnDescription("هدف جزء")]
    public string? Objective { get; private set; }

    [ColumnDescription("محدوده جزء")]
    public string? ScopeDescription { get; private set; }

    [ColumnDescription("نوع اعلامی پروژه یا جزء")]
    public string? ProjectType { get; private set; }

    [ColumnDescription("وضعیت اجرای اعلامی")]
    public string? ExecutionStatus { get; private set; }

    [ColumnDescription("شناسه برنامه کلان")]
    public Guid ProgramId { get; private set; }

    [ColumnDescription("شناسه زیرپروژه")]
    public Guid SubprojectId { get; private set; }

    [ColumnDescription("شناسه گره والد")]
    public Guid? ParentId { get; private set; }

    [ColumnDescription("شناسه سطح ساختار شکست")]
    public Guid LevelId { get; private set; }

    [ColumnDescription("شناسه واحد مسئول سازمانی")]
    public Guid ResponsibleUnitId { get; private set; }

    [ColumnDescription("عنوان گره")]
    public string Title { get; private set; } = string.Empty;

    [ColumnDescription("عنوان نرمال‌شده گره")]
    public string TitleNormalized { get; private set; } = string.Empty;

    [ColumnDescription("وزن گره")]
    public decimal Weight { get; private set; }

    [ColumnDescription("ترتیب نمایش")]
    public int SortOrder { get; private set; }

    [ColumnDescription("سطح طبقه‌بندی")]
    public string ClassificationCode { get; private set; } = DataClassification.NormalCode;

    [ColumnDescription("وضعیت فعال")]
    public bool IsActive { get; private set; }

    public DataClassification Classification =>
        DataClassification.TryParse(ClassificationCode, out var classification)
            ? classification
            : default;

    private WbsNode()
    {
    }

    private WbsNode(
        Guid id,
        string businessCode,
        Instant createdAt,
        Guid createdBy,
        Guid programId,
        Guid subprojectId,
        Guid? parentId,
        Guid levelId,
        string title,
        string titleNormalized,
        decimal weight,
        int sortOrder,
        DataClassification classification,
        Guid responsibleUnitId)
        : base(id, businessCode, createdAt, createdBy)
    {
        ProgramId = programId;
        SubprojectId = subprojectId;
        ParentId = parentId;
        LevelId = levelId;
        ResponsibleUnitId = responsibleUnitId;
        Title = title;
        TitleNormalized = titleNormalized;
        Weight = weight;
        SortOrder = sortOrder;
        ClassificationCode = classification.Code;
        IsActive = true;
    }

    public static Result<WbsNode> Create(
        IClock clock,
        Guid actorId,
        string businessCode,
        WbsLevelDefinition level,
        WbsNode? parent,
        WbsLevelDefinition? parentLevel,
        Guid programId,
        Guid subprojectId,
        string title,
        decimal weight,
        int sortOrder,
        DataClassification classification,
        Guid responsibleUnitId,
        string? description = null,
        string? objective = null,
        string? scopeDescription = null,
        string? projectType = null,
        string? executionStatus = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(level);

        if (responsibleUnitId == Guid.Empty)
        {
            return Result.Failure<WbsNode>(CodingErrors.ResponsibleUnitRequired());
        }

        if (actorId == Guid.Empty)
        {
            return Result.Failure<WbsNode>(CommonErrors.RequiredField(nameof(CreatedBy)));
        }

        if (level.IsDeleted || !level.IsActive)
        {
            return Result.Failure<WbsNode>(CodingErrors.LevelInactive());
        }

        if (parent is not null)
        {
            if (parent.IsDeleted || !parent.IsActive)
            {
                return Result.Failure<WbsNode>(CodingErrors.ParentNodeNotFound());
            }

            if (parentLevel is null || parentLevel.Id != parent.LevelId)
            {
                return Result.Failure<WbsNode>(CodingErrors.ParentLevelInvalid());
            }
        }
        else if (parentLevel is not null)
        {
            return Result.Failure<WbsNode>(CodingErrors.ParentLevelInvalid());
        }

        if (!level.CanHaveParent(parentLevel))
        {
            return Result.Failure<WbsNode>(CodingErrors.ParentLevelInvalid());
        }

        var trimmedCode = businessCode?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedCode) || trimmedCode.Length > MaxCodeLength)
        {
            return Result.Failure<WbsNode>(CommonErrors.RequiredField(nameof(BusinessCode)));
        }

        var trimmedTitle = title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedTitle) || trimmedTitle.Length > MaxTitleLength)
        {
            return Result.Failure<WbsNode>(CommonErrors.RequiredField(nameof(Title)));
        }

        if (weight < 0m)
        {
            return Result.Failure<WbsNode>(CodingErrors.NodeWeightInvalid());
        }

        if (sortOrder < 0)
        {
            return Result.Failure<WbsNode>(CodingErrors.NodeSortOrderInvalid());
        }

        if (!classification.IsDefined)
        {
            return Result.Failure<WbsNode>(CodingErrors.NodeClassificationInvalid());
        }

        var metadata = ValidateMetadata(description, objective, scopeDescription, projectType, executionStatus);
        if (metadata.IsFailure)
        {
            return Result.Failure<WbsNode>(metadata.Error);
        }

        var identity = NewIdentity(clock, trimmedCode);
        if (identity.IsFailure)
        {
            return Result.Failure<WbsNode>(identity.Error);
        }

        var (id, createdAt) = identity.Value;
        var resolvedScopes = ResolveScopes(id, level, parent, programId, subprojectId);
        if (resolvedScopes.IsFailure)
        {
            return Result.Failure<WbsNode>(resolvedScopes.Error);
        }

        var (resolvedProgramId, resolvedSubprojectId) = resolvedScopes.Value;
        return Result.Success(
            new WbsNode(
                id,
                trimmedCode,
                createdAt,
                actorId,
                resolvedProgramId,
                resolvedSubprojectId,
                parent?.Id,
                level.Id,
                trimmedTitle,
                PersianTextNormalization.Normalize(trimmedTitle),
                weight,
                sortOrder,
                classification,
                responsibleUnitId)
            {
                Description = Clean(description),
                Objective = Clean(objective),
                ScopeDescription = Clean(scopeDescription),
                ProjectType = Clean(projectType),
                ExecutionStatus = Clean(executionStatus),
            });
    }

    public Result UpdateDetails(
        string title,
        decimal weight,
        int sortOrder,
        DataClassification classification,
        bool isActive,
        Guid responsibleUnitId,
        string? description = null,
        string? objective = null,
        string? scopeDescription = null,
        string? projectType = null,
        string? executionStatus = null)
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        if (responsibleUnitId == Guid.Empty)
        {
            return Result.Failure(CodingErrors.ResponsibleUnitRequired());
        }

        var trimmedTitle = title?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedTitle) || trimmedTitle.Length > MaxTitleLength)
        {
            return Result.Failure(CommonErrors.RequiredField(nameof(Title)));
        }

        if (weight < 0m)
        {
            return Result.Failure(CodingErrors.NodeWeightInvalid());
        }

        if (sortOrder < 0)
        {
            return Result.Failure(CodingErrors.NodeSortOrderInvalid());
        }

        if (!classification.IsDefined)
        {
            return Result.Failure(CodingErrors.NodeClassificationInvalid());
        }

        var metadata = ValidateMetadata(description, objective, scopeDescription, projectType, executionStatus);
        if (metadata.IsFailure)
        {
            return metadata;
        }

        Description = Clean(description);
        Objective = Clean(objective);
        ScopeDescription = Clean(scopeDescription);
        ProjectType = Clean(projectType);
        ExecutionStatus = Clean(executionStatus);
        Title = trimmedTitle;
        TitleNormalized = PersianTextNormalization.Normalize(trimmedTitle);
        Weight = weight;
        SortOrder = sortOrder;
        ClassificationCode = classification.Code;
        IsActive = isActive;
        ResponsibleUnitId = responsibleUnitId;
        return Result.Success();
    }

    public Result Deactivate()
    {
        if (IsDeleted)
        {
            return Result.Failure(CommonErrors.AlreadyDeleted());
        }

        IsActive = false;
        return Result.Success();
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : PersianTextNormalization.Normalize(value.Trim());

    private static Result ValidateMetadata(params string?[] values)
    {
        for (var index = 0; index < values.Length; index++)
        {
            var value = values[index];
            var maxLength = index < 3 ? MaxDescriptionLength : MaxLabelLength;
            if (value is not null && (value.Length > maxLength || value.Any(char.IsControl)))
            {
                return Result.Failure(CodingErrors.NodeMetadataInvalid());
            }
        }

        return Result.Success();
    }

    private static Result<(Guid ProgramId, Guid SubprojectId)> ResolveScopes(
        Guid nodeId,
        WbsLevelDefinition level,
        WbsNode? parent,
        Guid requestedProgramId,
        Guid requestedSubprojectId)
    {
        if (parent is null)
        {
            var resolvedProgramId = requestedProgramId == Guid.Empty ? nodeId : requestedProgramId;
            var resolvedSubprojectId = requestedSubprojectId == Guid.Empty ? resolvedProgramId : requestedSubprojectId;
            return Result.Success((resolvedProgramId, resolvedSubprojectId));
        }

        if (requestedProgramId != Guid.Empty && requestedProgramId != parent.ProgramId)
        {
            return Result.Failure<(Guid, Guid)>(CodingErrors.NodeScopeMismatch());
        }

        var isSubprojectLevel = string.Equals(
            level.BusinessCode,
            WellKnownWbsLevelCodes.Subproject,
            StringComparison.Ordinal);

        if (isSubprojectLevel)
        {
            var resolvedSubproject = requestedSubprojectId == Guid.Empty ? nodeId : requestedSubprojectId;
            return Result.Success((parent.ProgramId, resolvedSubproject));
        }

        if (requestedSubprojectId != Guid.Empty && requestedSubprojectId != parent.SubprojectId)
        {
            return Result.Failure<(Guid, Guid)>(CodingErrors.NodeScopeMismatch());
        }

        return Result.Success((parent.ProgramId, parent.SubprojectId));
    }
}
