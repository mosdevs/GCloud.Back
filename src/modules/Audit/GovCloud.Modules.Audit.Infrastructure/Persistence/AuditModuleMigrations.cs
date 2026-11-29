using System.Data;
using System.Data.Common;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.Rls;
using Npgsql;

namespace GovCloud.Modules.Audit.Infrastructure.Persistence;

public sealed class AuditModuleMigrations : IModuleMigrations
{
    public const string SiemQueueUpdateGrantSql =
        """
        REVOKE UPDATE, DELETE, TRUNCATE ON TABLE audit.events FROM "govcloud_app";
        GRANT UPDATE ON TABLE audit.siem_export_queue TO "govcloud_app";
        """;

    public string Schema => "audit";

    public IReadOnlyList<string> DependsOn { get; } = [];

    public RuntimeTablePrivileges RuntimePrivileges => RuntimeTablePrivileges.AppendOnly;

    public async Task ApplyMigrationsAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, AuditEventsScript.Text, cancellationToken);
        await ExecuteAsync(connection, AuditEventsScript.SiemExportText, cancellationToken);
    }

    public async Task ApplyRuntimePrivilegeOverridesAsync(
        DbConnection connection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (!string.Equals(DatabaseRoles.App, "govcloud_app", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("SIEM queue grant is pinned to govcloud_app.");
        }

        if (connection.State != ConnectionState.Open)
        {
            throw new InvalidOperationException("Connection must be open.");
        }

        if (connection is not NpgsqlConnection npgsql)
        {
            throw new InvalidOperationException("Audit privilege overrides require Npgsql.");
        }

        await using var command = new NpgsqlCommand(SiemQueueUpdateGrantSql, npgsql);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection)
        {
            CommandTimeout = 120,
        };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
