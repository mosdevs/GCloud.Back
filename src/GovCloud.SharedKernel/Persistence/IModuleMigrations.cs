namespace GovCloud.SharedKernel.Persistence;

public interface IModuleMigrations
{
    string Schema { get; }

    IReadOnlyList<string> DependsOn { get; }

    Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default);
}