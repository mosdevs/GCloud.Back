namespace GovCloud.Modules.Coding.Contracts;

/// <summary>
/// Stored candidate role mappings only. Workflow authorization, scope and separation of duties remain mandatory.
/// A missing matrix has no ID and requires the fixed BPMN role fallback.
/// </summary>
public sealed record RaciMatrixView(
    Guid? Id,
    Guid WbsNodeId,
    string DecisionType,
    IReadOnlyList<string> ResponsibleRoleCodes,
    IReadOnlyList<string> AccountableRoleCodes,
    IReadOnlyList<string> ConsultedRoleCodes,
    IReadOnlyList<string> InformedRoleCodes,
    bool RequiresAccountableFallback);
