using GovCloud.Modules.Coding.Domain;
using GovCloud.Modules.Coding.Infrastructure.Persistence;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Results;
using GovCloud.SharedKernel.Text;
using GovCloud.SharedKernel.Time;

namespace GovCloud.Modules.Coding.Tests;

public sealed class WbsLevelDefinitionTests
{
    private static readonly Guid ActorId = Guid.Parse("019a0800-0000-7000-8000-0000000000b1");
    private readonly FixedClock _clock = new(Instant.FromUtc(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc)));

    [Fact]
    public void Catalog_creates_five_default_levels_with_expected_parent_rules()
    {
        var result = WbsLevelCatalog.CreateDefaults(_clock, ActorId);
        Assert.True(result.IsSuccess);

        var levels = result.Value.ToDictionary(level => level.BusinessCode, StringComparer.Ordinal);
        Assert.Equal(5, levels.Count);

        Assert.True(levels[WellKnownWbsLevelCodes.Program].AllowsRoot);
        Assert.False(levels[WellKnownWbsLevelCodes.Program].AcceptsActivities);

        Assert.Equal([WbsLevelCatalog.ProgramLevelId], levels[WellKnownWbsLevelCodes.Subproject].AllowedParentLevelIds);
        Assert.True(levels[WellKnownWbsLevelCodes.WorkPackage].AcceptsActivities);
        Assert.True(levels[WellKnownWbsLevelCodes.Deliverable].AcceptsActivities);
        Assert.True(levels[WellKnownWbsLevelCodes.Activity].CanHaveParent(levels[WellKnownWbsLevelCodes.WorkPackage]));
        Assert.True(levels[WellKnownWbsLevelCodes.Activity].CanHaveParent(levels[WellKnownWbsLevelCodes.Deliverable]));
        Assert.False(levels[WellKnownWbsLevelCodes.Activity].CanHaveParent(levels[WellKnownWbsLevelCodes.Program]));
    }

    [Fact]
    public void Custom_level_normalizes_persian_title_and_accepts_activities_when_configured()
    {
        var defaults = WbsLevelCatalog.CreateDefaults(_clock, ActorId).Value;
        var subproject = defaults.Single(level => level.BusinessCode == WellKnownWbsLevelCodes.Subproject);
        var activity = defaults.Single(level => level.BusinessCode == WellKnownWbsLevelCodes.Activity);

        var created = WbsLevelDefinition.Create(
            _clock,
            ActorId,
            "phase_custom",
            "فاز كاري يكم",
            [subproject.Id],
            acceptsActivities: true);

        Assert.True(created.IsSuccess);
        var phase = created.Value;
        Assert.Equal("فاز كاري يكم", phase.Title);
        Assert.Equal(PersianTextNormalization.Normalize("فاز كاري يكم"), phase.TitleNormalized);
        Assert.False(phase.IsSystemDefault);
        Assert.True(phase.CanHaveParent(subproject));
        Assert.True(activity.CanHaveParent(phase));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Phase")]
    [InlineData("1phase")]
    [InlineData("phase-one")]
    public void Invalid_level_code_is_rejected(string badCode)
    {
        var result = WbsLevelDefinition.Create(_clock, ActorId, badCode, "فاز", null, false);

        Assert.True(result.IsFailure);
        Assert.Equal(CodingErrors.LevelCodeInvalidCode, result.Error.Code);
    }

    [Fact]
    public void Empty_title_or_empty_parent_guid_is_rejected()
    {
        var emptyTitle = WbsLevelDefinition.Create(_clock, ActorId, "phase", "   ", null, false);
        Assert.True(emptyTitle.IsFailure);
        Assert.Equal(CommonErrors.RequiredFieldCode, emptyTitle.Error.Code);

        var emptyParent = WbsLevelDefinition.Create(_clock, ActorId, "phase", "فاز", [Guid.Empty], false);
        Assert.True(emptyParent.IsFailure);
        Assert.Equal(CodingErrors.ParentLevelInvalidCode, emptyParent.Error.Code);
    }

    [Fact]
    public void Coding_domain_assembly_has_persian_entity_and_column_descriptions()
    {
        var violations = EntityDescriptionRules.MissingPersianDescriptions(typeof(WbsNode).Assembly);
        Assert.Empty(violations);
    }

    [Fact]
    public void Coding_design_time_model_generates_persian_data_dictionary()
    {
        using var context = new CodingDbContextFactory().CreateDbContext([]);
        var markdown = DataDictionaryWriter.WriteMarkdown(context);

        Assert.Contains("## coding.wbs_level_definition", markdown, StringComparison.Ordinal);
        Assert.Contains("## coding.wbs_node", markdown, StringComparison.Ordinal);
        Assert.Contains("## coding.raci_matrix", markdown, StringComparison.Ordinal);
        Assert.Contains("کد نقش‌های مسئول اجرا", markdown, StringComparison.Ordinal);
        Assert.Contains("تعریف سطح ساختار شکست کار", markdown, StringComparison.Ordinal);
        Assert.Contains("گره ساختار شکست کار", markdown, StringComparison.Ordinal);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GovCloud.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "docs", "data-dictionary", "coding.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, markdown);
    }
}
