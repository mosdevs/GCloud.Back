using System.Data.Common;

namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Grants runtime DML on a module schema to <see cref="DatabaseRoles.App"/> without transferring ownership.
/// Call as <see cref="DatabaseRoles.Migrator"/> after that role has created the schema.
/// </summary>
public static class RuntimeRoleGrants
{
    public static async Task ApplyAsync(
        DbConnection connection,
        string schema,
        RuntimeTablePrivileges privileges = RuntimeTablePrivileges.ReadWrite,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != System.Data.ConnectionState.Open)
        {
            throw new InvalidOperationException("Connection must be open.");
        }

        await PostgresCommand.ExecuteAsync(
            connection,
            BuildSql(schema, privileges),
            cancellationToken);
    }

    public static string BuildSql(string schema, RuntimeTablePrivileges privileges)
    {
        var quotedSchema = PostgresIdentifier.Quote(PostgresIdentifier.Require(schema, nameof(schema)));
        var app = PostgresIdentifier.Quote(DatabaseRoles.App);
        return privileges switch
        {
            RuntimeTablePrivileges.AppendOnly => $"""
                GRANT USAGE ON SCHEMA {quotedSchema} TO {app};
                REVOKE CREATE ON SCHEMA {quotedSchema} FROM {app};
                REVOKE ALL ON ALL TABLES IN SCHEMA {quotedSchema} FROM {app};
                GRANT SELECT, INSERT ON ALL TABLES IN SCHEMA {quotedSchema} TO {app};
                REVOKE ALL ON ALL SEQUENCES IN SCHEMA {quotedSchema} FROM {app};
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA {quotedSchema} TO {app};
                REVOKE ALL ON ALL FUNCTIONS IN SCHEMA {quotedSchema} FROM {app};
                GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA {quotedSchema} TO {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} REVOKE ALL ON TABLES FROM {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT SELECT, INSERT ON TABLES TO {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} REVOKE ALL ON SEQUENCES FROM {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT USAGE, SELECT ON SEQUENCES TO {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} REVOKE ALL ON FUNCTIONS FROM {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT EXECUTE ON FUNCTIONS TO {app};
                """,
            RuntimeTablePrivileges.ReadWrite => $"""
                GRANT USAGE ON SCHEMA {quotedSchema} TO {app};
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA {quotedSchema} TO {app};
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA {quotedSchema} TO {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {app};
                ALTER DEFAULT PRIVILEGES IN SCHEMA {quotedSchema} GRANT USAGE, SELECT ON SEQUENCES TO {app};
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(privileges), privileges, "Unknown runtime table privileges."),
        };
    }
}
