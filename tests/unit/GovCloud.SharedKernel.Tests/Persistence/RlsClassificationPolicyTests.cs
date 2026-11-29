using GovCloud.SharedKernel.Persistence.Rls;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class RlsClassificationPolicyTests
{
    [Fact]
    public void Classification_policy_is_restrictive_and_keeps_the_subproject_policy()
    {
        var sql = RlsClassificationPolicySql.ForceClassificationCeiling("lab", "lab_project_row");
        var subproject = RlsProjectPolicySql.ForceSubprojectIsolation("lab", "lab_project_row");

        Assert.Contains("AS RESTRICTIVE", sql, StringComparison.Ordinal);
        Assert.Contains("CREATE POLICY classification_ceiling", sql, StringComparison.Ordinal);
        Assert.Contains("TO govcloud_app", sql, StringComparison.Ordinal);
        Assert.Contains("\"classification_code\"", sql, StringComparison.Ordinal);
        Assert.Contains("WHEN 'normal' THEN 1", sql, StringComparison.Ordinal);
        Assert.Contains("WHEN 'internal' THEN 2", sql, StringComparison.Ordinal);
        Assert.Contains("WHEN 'confidential' THEN 3", sql, StringComparison.Ordinal);
        Assert.Contains("ELSE 4", sql, StringComparison.Ordinal);
        Assert.Contains("govcloud.max_classification_rank()", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("subproject_isolation", sql, StringComparison.Ordinal);
        Assert.Contains("subproject_isolation", subproject, StringComparison.Ordinal);
        Assert.DoesNotContain("classification_ceiling", subproject, StringComparison.Ordinal);

        Assert.Contains("ELSE 1::smallint", RlsClassificationPolicySql.InstallMaxClassificationRankFunction, StringComparison.Ordinal);
        Assert.Contains("= 'محرمانه'", RlsClassificationPolicySql.InstallMaxClassificationRankFunction, StringComparison.Ordinal);
        Assert.Contains("= 'confidential'", RlsClassificationPolicySql.InstallMaxClassificationRankFunction, StringComparison.Ordinal);
        Assert.Contains("GRANT EXECUTE ON FUNCTION govcloud.max_classification_rank()", RlsClassificationPolicySql.InstallMaxClassificationRankFunction, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => RlsClassificationPolicySql.ForceClassificationCeiling("lab;drop", "lab_project_row"));
        Assert.Throws<ArgumentException>(() => RlsClassificationPolicySql.DropClassificationCeiling("lab", "lab_project_row;drop"));
    }
}
