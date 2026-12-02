using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Tests;

public sealed class WbsNodeTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0800-0000-7000-8000-0000000000c1");
    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 12, 1, 9, 30, 0, DateTimeKind.Utc)));

    [Fact]
    public void Valid_hierarchy_propagates_program_and_subproject_scopes()
    {
        var levels = WbsLevelCatalog.CreateDefaults(_clock, ActorId).Value
            .ToDictionary(level => level.BusinessCode, StringComparer.Ordinal);

        var program = WbsNode.Create(
            _clock,
            ActorId,
            "PRG-01",
            levels[WellKnownWbsLevelCodes.Program],
            parent: null,
            parentLevel: null,
            programId: Guid.Empty,
            subprojectId: Guid.Empty,
            "برنامه کلان ابر دولت",
            100m,
            1,
            DataClassification.Normal, Guid.NewGuid()).Value;

        var subproject = WbsNode.Create(
            _clock,
            ActorId,
            "SUB-01",
            levels[WellKnownWbsLevelCodes.Subproject],
            parent: program,
            parentLevel: levels[WellKnownWbsLevelCodes.Program],
            programId: program.ProgramId,
            subprojectId: Guid.Empty,
            "زیرپروژه اول",
            50m,
            1,
            DataClassification.Internal, Guid.NewGuid()).Value;

        Assert.Equal(program.Id, subproject.ProgramId);
        Assert.Equal(subproject.Id, subproject.SubprojectId);

        var workPackage = WbsNode.Create(
            _clock,
            ActorId,
            "WP-01",
            levels[WellKnownWbsLevelCodes.WorkPackage],
            parent: subproject,
            parentLevel: levels[WellKnownWbsLevelCodes.Subproject],
            programId: Guid.Empty,
            subprojectId: Guid.Empty,
            "بسته کاری اول",
            25m,
            1,
            DataClassification.Internal, Guid.NewGuid()).Value;

        Assert.Equal(program.Id, workPackage.ProgramId);
        Assert.Equal(subproject.Id, workPackage.SubprojectId);

        var activity = WbsNode.Create(
            _clock,
            ActorId,
            "ACT-01",
            levels[WellKnownWbsLevelCodes.Activity],
            parent: workPackage,
            parentLevel: levels[WellKnownWbsLevelCodes.WorkPackage],
            programId: program.Id,
            subprojectId: subproject.Id,
            "فعالیت اول",
            10m,
            1,
            DataClassification.Normal, Guid.NewGuid()).Value;

        Assert.Equal(workPackage.Id, activity.ParentId);
        Assert.Equal(subproject.Id, activity.SubprojectId);
    }

    [Fact]
    public void Incompatible_parent_level_and_scope_mismatch_are_rejected()
    {
        var levels = WbsLevelCatalog.CreateDefaults(_clock, ActorId).Value
            .ToDictionary(level => level.BusinessCode, StringComparer.Ordinal);

        var program = WbsNode.Create(
            _clock,
            ActorId,
            "PRG-01",
            levels[WellKnownWbsLevelCodes.Program],
            null,
            null,
            Guid.Empty,
            Guid.Empty,
            "برنامه",
            100m,
            1,
            DataClassification.Normal, Guid.NewGuid()).Value;

        var invalidActivity = WbsNode.Create(
            _clock,
            ActorId,
            "ACT-BAD",
            levels[WellKnownWbsLevelCodes.Activity],
            program,
            levels[WellKnownWbsLevelCodes.Program],
            program.Id,
            program.SubprojectId,
            "فعالیت نامعتبر",
            10m,
            1,
            DataClassification.Normal, Guid.NewGuid());

        Assert.True(invalidActivity.IsFailure);
        Assert.Equal(CodingErrors.ParentLevelInvalidCode, invalidActivity.Error.Code);

        var subproject = WbsNode.Create(
            _clock,
            ActorId,
            "SUB-01",
            levels[WellKnownWbsLevelCodes.Subproject],
            program,
            levels[WellKnownWbsLevelCodes.Program],
            program.Id,
            Guid.Empty,
            "زیرپروژه",
            50m,
            1,
            DataClassification.Normal, Guid.NewGuid()).Value;

        var mismatchedWp = WbsNode.Create(
            _clock,
            ActorId,
            "WP-BAD",
            levels[WellKnownWbsLevelCodes.WorkPackage],
            subproject,
            levels[WellKnownWbsLevelCodes.Subproject],
            program.Id,
            Guid.NewGuid(),
            "بسته با محدوده غلط",
            10m,
            1,
            DataClassification.Normal, Guid.NewGuid());

        Assert.True(mismatchedWp.IsFailure);
        Assert.Equal(CodingErrors.NodeScopeMismatchCode, mismatchedWp.Error.Code);
    }

    [Fact]
    public void Negative_weight_sort_order_and_update_after_soft_delete_fail()
    {
        var levels = WbsLevelCatalog.CreateDefaults(_clock, ActorId).Value
            .ToDictionary(level => level.BusinessCode, StringComparer.Ordinal);

        var badWeight = WbsNode.Create(
            _clock,
            ActorId,
            "PRG-BADW",
            levels[WellKnownWbsLevelCodes.Program],
            null,
            null,
            Guid.Empty,
            Guid.Empty,
            "برنامه",
            -1m,
            0,
            DataClassification.Normal, Guid.NewGuid());
        Assert.Equal(CodingErrors.NodeWeightInvalidCode, badWeight.Error.Code);

        var badSort = WbsNode.Create(
            _clock,
            ActorId,
            "PRG-BADS",
            levels[WellKnownWbsLevelCodes.Program],
            null,
            null,
            Guid.Empty,
            Guid.Empty,
            "برنامه",
            1m,
            -1,
            DataClassification.Normal, Guid.NewGuid());
        Assert.Equal(CodingErrors.NodeSortOrderInvalidCode, badSort.Error.Code);

        var node = WbsNode.Create(
            _clock,
            ActorId,
            "PRG-DEL",
            levels[WellKnownWbsLevelCodes.Program],
            null,
            null,
            Guid.Empty,
            Guid.Empty,
            "برنامه",
            1m,
            0,
            DataClassification.Normal, Guid.NewGuid()).Value;

        Assert.True(node.SoftDelete(_clock.UtcNow, ActorId).IsSuccess);
        var updateDeleted = node.UpdateDetails("جدید", 2m, 1, DataClassification.Normal, true, Guid.NewGuid());
        Assert.True(updateDeleted.IsFailure);
        Assert.Equal(CommonErrors.AlreadyDeletedCode, updateDeleted.Error.Code);
    }
}
