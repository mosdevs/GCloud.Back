namespace GovCloud.Architecture.Tests;

public sealed class MoneyPathTests
{
    [Fact]
    public void Money_paths_do_not_use_binary_floating_point()
    {
        var catalog = ProductionProjectCatalog.Load();
        var violations = MoneyPathRules.Violations(catalog);

        Assert.True(
            violations.Count == 0,
            "Money path float/double violations:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Cost_module_absence_is_not_a_violation()
    {
        var catalog = ProductionProjectCatalog.Load();
        var costProjects = catalog.Projects
            .Where(project => string.Equals(project.ModuleName, "Cost", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Empty(costProjects);
        Assert.Empty(MoneyPathRules.Violations(catalog));
    }
}
