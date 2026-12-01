using GovCloud.SharedKernel.Persistence.Rls;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class RlsSessionTests
{
    private static readonly Guid UserId = Guid.Parse("019a0610-0000-7000-8000-0000000000aa");
    private static readonly Guid SubprojectA = Guid.Parse("019a0610-0000-7000-8000-0000000000a1");
    private static readonly Guid SubprojectB = Guid.Parse("019a0610-0000-7000-8000-0000000000b2");

    [Fact]
    public void Allowed_subprojects_round_trip_as_uuid_array_literal()
    {
        var literal = RlsAllowedSubprojects.Format([SubprojectA, SubprojectB, SubprojectA]);

        Assert.Equal(
            "{019a0610-0000-7000-8000-0000000000a1,019a0610-0000-7000-8000-0000000000b2}",
            literal);
        Assert.True(RlsAllowedSubprojects.TryParse(literal, out var parsed));
        Assert.Equal([SubprojectA, SubprojectB], parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{}")]
    public void Missing_allowed_list_parses_as_no_subprojects(string? literal)
    {
        Assert.True(RlsAllowedSubprojects.TryParse(literal, out var parsed));
        Assert.Empty(parsed);
        Assert.Equal(string.Empty, RlsAllowedSubprojects.Format([]));
    }

    [Theory]
    [InlineData("{not-a-guid}")]
    [InlineData("019a0610-0000-7000-8000-0000000000a1")]
    [InlineData("{019a0610-0000-7000-8000-0000000000a1,}")]
    [InlineData("'; DROP TABLE lab.lab_project_row; --")]
    public void Malformed_allowed_list_is_rejected(string literal)
    {
        Assert.False(RlsAllowedSubprojects.TryParse(literal, out var parsed));
        Assert.Empty(parsed);
    }

    [Fact]
    public void Session_defaults_auditor_off_and_copies_subprojects()
    {
        var input = new List<Guid> { SubprojectA };
        var session = new RlsSessionContext(UserId, input, "  داخلی  ");
        input.Clear();

        Assert.Equal([SubprojectA], session.AllowedSubprojects);
        Assert.Equal("داخلی", session.MaxClassification);
        Assert.False(session.IsAuditor);
        Assert.Equal("false", session.IsAuditorSetting);
        Assert.Equal(UserId.ToString("D"), session.UserIdSetting);
        Assert.Equal("{019a0610-0000-7000-8000-0000000000a1}", session.AllowedSubprojectsSetting);
    }

    [Fact]
    public void Empty_user_or_subproject_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => new RlsSessionContext(Guid.Empty, [], "internal"));
        Assert.Throws<ArgumentException>(() => new RlsSessionContext(UserId, [Guid.Empty], "internal"));
        Assert.Throws<ArgumentException>(() => RlsAllowedSubprojects.Format([Guid.Empty]));
    }

    [Fact]
    public void Program_scopes_are_separate_explicit_copied_and_fail_closed_by_default()
    {
        var programs = new List<Guid> { SubprojectA };
        var session = new RlsSessionContext(UserId, [], "normal", allowedPrograms: programs);
        programs.Clear();
        Assert.Empty(session.AllowedSubprojects);
        Assert.Equal([SubprojectA], session.AllowedPrograms);
        Assert.Equal("{019a0610-0000-7000-8000-0000000000a1}", session.AllowedProgramsSetting);
        Assert.Empty(new RlsSessionContext(UserId, [], "normal").AllowedPrograms);
        Assert.Throws<ArgumentException>(() => new RlsSessionContext(UserId, [], "normal", allowedPrograms: [Guid.Empty]));
    }

    [Fact]
    public void Classification_ceiling_rejects_control_characters_and_overlong_text()
    {
        Assert.Equal("محرمانه", RlsClassificationCeiling.Normalize(" محرمانه "));
        Assert.Equal(string.Empty, RlsClassificationCeiling.Normalize("   "));
        Assert.Throws<ArgumentNullException>(() => RlsClassificationCeiling.Normalize(null!));
        Assert.Throws<ArgumentException>(() => RlsClassificationCeiling.Normalize(new string('a', RlsClassificationCeiling.MaxLength + 1)));
        Assert.Throws<ArgumentException>(() => RlsClassificationCeiling.Normalize("internal\nsecret"));
    }

    [Fact]
    public void Project_policy_sql_targets_app_role_and_rejects_unsafe_identifiers()
    {
        var sql = RlsProjectPolicySql.ForceSubprojectIsolation("lab", "lab_project_row");

        Assert.Contains("ENABLE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
        Assert.Contains("FORCE ROW LEVEL SECURITY", sql, StringComparison.Ordinal);
        Assert.Contains("TO govcloud_app", sql, StringComparison.Ordinal);
        Assert.Contains("\"subproject_id\" = ANY (govcloud.allowed_subproject_ids())", sql, StringComparison.Ordinal);
        Assert.Contains("WITH CHECK", sql, StringComparison.Ordinal);
        Assert.Contains("ARRAY[]::uuid[]", RlsProjectPolicySql.InstallAllowedSubprojectsFunction, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => RlsProjectPolicySql.ForceSubprojectIsolation("lab;drop", "lab_project_row"));
        Assert.Throws<ArgumentException>(() => RlsProjectPolicySql.GrantTableDml("lab", "lab_project_row;drop"));
    }
}
