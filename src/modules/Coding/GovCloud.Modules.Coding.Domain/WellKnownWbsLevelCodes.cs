namespace GovCloud.Modules.Coding.Domain;

/// <summary>
/// Stable codes for the five default WBS levels from plan.md stage 8.
/// Custom levels added from data use their own codes without changing assemblies (FR-STR-01).
/// </summary>
public static class WellKnownWbsLevelCodes
{
    public const string Program = "program";
    public const string Subproject = "subproject";
    public const string WorkPackage = "work_package";
    public const string Deliverable = "deliverable";
    public const string Activity = "activity";
}
