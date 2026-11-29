using GovCloud.SharedKernel.Persistence;
using Npgsql;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

public sealed class AuditModuleMigrations : IModuleMigrations
{
    public string Schema => "audit";

    public IReadOnlyList<string> DependsOn { get; } = [];

    public RuntimeTablePrivileges RuntimePrivileges => RuntimeTablePrivileges.AppendOnly;

    public async Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(AuditEventsScript.Text, connection)
        {
            CommandTimeout = 120,
        };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
