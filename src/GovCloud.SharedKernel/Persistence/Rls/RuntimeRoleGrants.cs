using System.Data.Common;

namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Grants DML on a module schema to <see cref="DatabaseRoles.App"/> without transferring ownership.
/// Call as <see cref="DatabaseRoles.Migrator"/> after that role has created the schema.
/// </summary>
public static class RuntimeRoleGrants
{
    public static async Task ApplyAsync(
        DbConnection connection,
        string schema,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != System.Data.ConnectionState.Open)
        {
            throw new InvalidOperationException("Connection must be open.");
        }

        var quotedSchema = PostgresIdentifier.Quote(PostgresIdentifier.Require(schema, nameof(schema)));
        var app = PostgresIdentifier.Quote(DatabaseRoles.App);
        await PostgresCommand.ExecuteAsync(
            connection,
            $"""
            GRANT USAGE ON SCHEMA {quotedSchema} TO {app};
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA {quotedSchema} TO {app};
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA {quotedSchema} TO {app};
            ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {app};
            ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT USAGE, SELECT ON SEQUENCES TO {app};
            """,
            cancellationToken);
    }
}
