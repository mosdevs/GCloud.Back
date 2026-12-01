using GovCloud.SharedKernel.Persistence;

namespace GovCloud.SharedKernel.Tests.Persistence;

public sealed class ModuleMigrationPlanTests
{
    private sealed class StubMigration(string schema, params string[] dependsOn) : IModuleMigrations
    {
        public string Schema { get; } = schema;

        public IReadOnlyList<string> DependsOn { get; } = dependsOn;

        public Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default) =>
          Task.CompletedTask;
    }

    [Fact]
    public void Order_respects_dependencies_and_schema_tie_break()
    {
        var modules = new IModuleMigrations[]
        {
      new StubMigration("workflow", "coding"),
      new StubMigration("coding"),
      new StubMigration("identity"),
        };

        var ordered = ModuleMigrationPlan.Order(modules);

        Assert.Equal(["identity", "coding", "workflow"], ordered.Select(m => m.Schema));
    }

    [Fact]
    public void Order_throws_on_cycle()
    {
        var modules = new IModuleMigrations[]
        {
      new StubMigration("a", "b"),
      new StubMigration("b", "a"),
        };

        Assert.Throws<InvalidOperationException>(() => ModuleMigrationPlan.Order(modules));
    }
}
