using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

/// <summary>Bounded query over existing Coding data; filters compose before DB materialization.</summary>
public sealed record WbsNodeQuery(
    string? Search = null,
    string? ProjectType = null,
    string? ExecutionStatus = null,
    Guid? LevelId = null,
    Guid? ResponsibleUnitId = null,
    string SortBy = "order",
    bool Descending = false,
    int Offset = 0,
    int Limit = 100)
{
    public Result Validate() =>
        Search?.Length > WbsNode.MaxTitleLength
        || ProjectType?.Length > WbsNode.MaxLabelLength
        || ExecutionStatus?.Length > WbsNode.MaxLabelLength
        || (Search?.Any(char.IsControl) ?? false)
        || (ProjectType?.Any(char.IsControl) ?? false)
        || (ExecutionStatus?.Any(char.IsControl) ?? false)
        || LevelId == Guid.Empty || ResponsibleUnitId == Guid.Empty
        || SortBy is not ("order" or "title" or "code")
        || Offset is < 0 or > 100000 || Limit is < 1 or > 200
            ? Result.Failure(CodingErrors.NodeQueryInvalid())
            : Result.Success();
}
