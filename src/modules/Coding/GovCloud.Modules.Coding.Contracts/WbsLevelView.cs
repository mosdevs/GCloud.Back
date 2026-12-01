namespace GovCloud.Modules.Coding.Contracts;

/// <summary>
/// Configurable WBS level returned across module boundaries (FR-STR-01).
/// </summary>
public sealed record WbsLevelView(
    Guid Id,
    string Code,
    string Title,
    IReadOnlyList<Guid> AllowedParentLevelIds,
    bool AcceptsActivities,
    bool IsSystemDefault,
    bool IsActive);
