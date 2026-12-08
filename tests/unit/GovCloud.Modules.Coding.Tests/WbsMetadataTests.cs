using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Classification;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Tests;

public sealed class WbsMetadataTests
{
    [Fact]
    public void Metadata_normalizes_source_labels_and_preserves_independent_activity_status()
    {
        var node = Create(" شرح ", "هدف", "محدوده", "زيرساخت", "در حال اجرا");
        Assert.Equal("شرح", node.Description);
        Assert.Equal("هدف", node.Objective);
        Assert.Equal("محدوده", node.ScopeDescription);
        Assert.Equal("زیرساخت", node.ProjectType);
        Assert.Equal("در حال اجرا", node.ExecutionStatus);
        Assert.True(node.Deactivate().IsSuccess);
        Assert.False(node.IsActive);
        Assert.Equal("در حال اجرا", node.ExecutionStatus);
    }

    [Fact]
    public void Legacy_metadata_is_nullable_and_whitespace_is_not_a_status()
    {
        var node = Create(" ", null, null, null, "  ");
        Assert.Null(node.Description);
        Assert.Null(node.Objective);
        Assert.Null(node.ScopeDescription);
        Assert.Null(node.ProjectType);
        Assert.Null(node.ExecutionStatus);
    }

    [Fact]
    public void Exact_metadata_limits_are_accepted_and_invalid_update_is_atomic()
    {
        var node = Create(new string('ش', 4000), new string('ه', 4000), new string('م', 4000), new string('ن', 100), new string('و', 100));
        var previousTitle = node.Title;
        var previousDescription = node.Description;
        var invalid = node.UpdateDetails("عنوان تازه", 5, 0, DataClassification.Normal, false,
            node.ResponsibleUnitId, description: "نباید ذخیره شود", executionStatus: new string('و', 101));
        Assert.True(invalid.IsFailure);
        Assert.Equal("coding.node_metadata_invalid", invalid.Error.Code);
        Assert.Equal(previousTitle, node.Title);
        Assert.Equal(previousDescription, node.Description);
        Assert.True(node.IsActive);
    }

    [Theory]
    [InlineData("bad\u0000value")]
    [InlineData("bad\nvalue")]
    public void Metadata_control_characters_are_rejected(string value)
    {
        var node = Create();
        var result = node.UpdateDetails(node.Title, 1, 0, DataClassification.Normal, true,
            node.ResponsibleUnitId, objective: value);
        Assert.True(result.IsFailure);
        Assert.Equal("coding.node_metadata_invalid", result.Error.Code);
        Assert.Null(node.Objective);
    }

    [Theory]
    [InlineData(-1, 100, "order")]
    [InlineData(100001, 100, "title")]
    [InlineData(0, 0, "code")]
    [InlineData(0, 201, "order")]
    [InlineData(0, 100, "title;DROP TABLE")]
    public void Query_rejects_invalid_bounds_and_unlisted_sort(int offset, int limit, string sort)
    {
        var result = new WbsNodeQuery(Offset: offset, Limit: limit, SortBy: sort).Validate();
        Assert.True(result.IsFailure);
        Assert.Equal("coding.node_query_invalid", result.Error.Code);
    }

    [Fact]
    public void Query_accepts_exact_bounds_and_rejects_invalid_filter_ids_or_controls()
    {
        Assert.True(new WbsNodeQuery(Offset: 100000, Limit: 200, Search: new string('ش', 250)).Validate().IsSuccess);
        Assert.True(new WbsNodeQuery(LevelId: Guid.Empty).Validate().IsFailure);
        Assert.True(new WbsNodeQuery(ResponsibleUnitId: Guid.Empty).Validate().IsFailure);
        Assert.True(new WbsNodeQuery(ProjectType: "x\0").Validate().IsFailure);
        Assert.True(new WbsNodeQuery(ExecutionStatus: new string('x', 101)).Validate().IsFailure);
        Assert.True(new WbsNodeQuery(Search: new string('x', 251)).Validate().IsFailure);
    }

    private static WbsNode Create(string? description = null, string? objective = null,
        string? scope = null, string? type = null, string? status = null)
    {
        var clock = new SystemClock();
        var actor = Guid.NewGuid();
        var level = WbsLevelCatalog.CreateDefaults(clock, actor).Value.Single(l => l.Id == WbsLevelCatalog.ProgramLevelId);
        return WbsNode.Create(clock, actor, "CV1-TEST", level, null, null, Guid.Empty, Guid.Empty,
            "عنوان", 1, 0, DataClassification.Normal, Guid.NewGuid(),
            description, objective, scope, type, status).Value;
    }
}
