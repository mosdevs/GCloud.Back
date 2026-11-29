namespace GovCloud.SharedKernel.Persistence;

public interface IModuleMigrations
{
    string Schema { get; }

    IReadOnlyList<string> DependsOn { get; }

    /// <summary>
    /// Privileges applied to the runtime role after <see cref="ApplyMigrationsAsync"/>.
    /// Existing modules stay read-write. Append-only modules, such as audit, override this.
    /// </summary>
    RuntimeTablePrivileges RuntimePrivileges => RuntimeTablePrivileges.ReadWrite;

    Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default);
}