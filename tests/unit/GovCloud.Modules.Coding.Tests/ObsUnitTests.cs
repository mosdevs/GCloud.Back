using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Tests;

public sealed class ObsUnitTests
{
    [Theory]
    [InlineData("", "عنوان")]
    [InlineData("CODE", " ")]
    public void Invalid_unit_input_is_rejected(string code, string title) =>
        Assert.True(ObsUnit.Create(new SystemClock(), Guid.NewGuid(), code, title, null).IsFailure);

    [Fact]
    public void Unit_normalizes_title_and_preserves_identity_and_parent()
    {
        var parent = Guid.NewGuid();
        var unit = ObsUnit.Create(new SystemClock(), Guid.NewGuid(), " A ", " واحد كاوش ", parent).Value;
        var id = unit.Id;
        Assert.Equal("A", unit.BusinessCode);
        Assert.Contains("کاوش", unit.TitleNormalized);
        Assert.True(unit.Update("واحد جدید", false).IsSuccess);
        Assert.Equal(id, unit.Id);
        Assert.Equal(parent, unit.ParentId);
        Assert.False(unit.IsActive);
        Assert.True(unit.Update(new string('x', 251), true).IsFailure);
        Assert.False(unit.IsActive);
        Assert.True(unit.SoftDelete(new SystemClock().UtcNow, Guid.NewGuid()).IsSuccess);
        Assert.True(unit.Update("عنوان", true).IsFailure);
    }

    [Fact]
    public void Wbs_requires_responsibility_on_create_and_update()
    {
        var clock = new SystemClock();
        var actor = Guid.NewGuid();
        var level = WbsLevelCatalog.CreateDefaults(clock, actor).Value.Single(unit => unit.BusinessCode == WellKnownWbsLevelCodes.Program);
        var missing = WbsNode.Create(clock, actor, "PROGRAM", level, null, null, Guid.NewGuid(), Guid.NewGuid(), "برنامه", 1, 0, DataClassification.Normal, Guid.Empty);
        Assert.Equal("coding.responsible_unit_required", missing.Error.Code);
        var unit = Guid.NewGuid();
        var node = WbsNode.Create(clock, actor, "PROGRAM", level, null, null, Guid.NewGuid(), Guid.NewGuid(), "برنامه", 1, 0, DataClassification.Normal, unit).Value;
        Assert.True(node.UpdateDetails("تغییر", 1, 0, DataClassification.Normal, true, Guid.Empty).IsFailure);
        Assert.Equal(unit, node.ResponsibleUnitId);
        Assert.Equal("برنامه", node.Title);
    }
}
