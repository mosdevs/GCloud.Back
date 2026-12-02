namespace GovCloud.Modules.Coding.Contracts;

/// <summary>
/// WBS node returned across module boundaries (P080).
/// </summary>
public sealed record WbsNodeView(
    Guid Id,
    string Code,
    Guid ProgramId,
    Guid SubprojectId,
    Guid? ParentId,
    Guid LevelId,
    string Title,
    decimal Weight,
    int SortOrder,
    string ClassificationCode,
    bool IsActive,
    Guid ResponsibleUnitId);
