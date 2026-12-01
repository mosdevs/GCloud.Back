using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Domain;

/// <summary>
/// Five default WBS levels from plan.md stage 8 (FR-STR-01):
/// برنامه کلان، زیرپروژه، بسته کاری، تحویل‌دادنی، فعالیت.
/// </summary>
public static class WbsLevelCatalog
{
    public static readonly Guid ProgramLevelId = Guid.Parse("019a0800-0000-7000-8000-000000000001");
    public static readonly Guid SubprojectLevelId = Guid.Parse("019a0800-0000-7000-8000-000000000002");
    public static readonly Guid WorkPackageLevelId = Guid.Parse("019a0800-0000-7000-8000-000000000003");
    public static readonly Guid DeliverableLevelId = Guid.Parse("019a0800-0000-7000-8000-000000000004");
    public static readonly Guid ActivityLevelId = Guid.Parse("019a0800-0000-7000-8000-000000000005");

    public static IReadOnlyList<(Guid Id, string Code, string Title, IReadOnlyList<Guid> AllowedParents, bool AcceptsActivities)> Defaults { get; } =
    [
        (ProgramLevelId, WellKnownWbsLevelCodes.Program, "برنامه کلان", [], false),
        (SubprojectLevelId, WellKnownWbsLevelCodes.Subproject, "زیرپروژه", [ProgramLevelId], false),
        (WorkPackageLevelId, WellKnownWbsLevelCodes.WorkPackage, "بسته کاری", [SubprojectLevelId], true),
        (DeliverableLevelId, WellKnownWbsLevelCodes.Deliverable, "تحویل‌دادنی", [WorkPackageLevelId], true),
        (ActivityLevelId, WellKnownWbsLevelCodes.Activity, "فعالیت", [WorkPackageLevelId, DeliverableLevelId], false),
    ];

    public static Result<IReadOnlyList<WbsLevelDefinition>> CreateDefaults(IClock clock, Guid actorId)
    {
        ArgumentNullException.ThrowIfNull(clock);

        var levels = new List<WbsLevelDefinition>(Defaults.Count);
        foreach (var (id, code, title, allowedParents, acceptsActivities) in Defaults)
        {
            var created = WbsLevelDefinition.CreateSeeded(
                id,
                clock,
                actorId,
                code,
                title,
                allowedParents,
                acceptsActivities);
            if (created.IsFailure)
            {
                return Result.Failure<IReadOnlyList<WbsLevelDefinition>>(created.Error);
            }

            levels.Add(created.Value);
        }

        return Result.Success<IReadOnlyList<WbsLevelDefinition>>(levels);
    }
}
