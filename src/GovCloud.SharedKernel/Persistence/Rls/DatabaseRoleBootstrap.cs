using System.Data.Common;

namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Creates <see cref="DatabaseRoles.Migrator"/> and <see cref="DatabaseRoles.App"/> on a superuser connection.
/// Compose init uses <c>deploy/compose/postgres/init/02-roles.sh</c> with the same attributes.
/// <c>CREATE ROLE</c> cannot run inside a transaction block; call this on an autocommit connection.
/// </summary>
public static class DatabaseRoleBootstrap
{
    public static async Task EnsureAsync(
        DbConnection connection,
        string migratorPassword,
        string appPassword,
        string databaseName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != System.Data.ConnectionState.Open)
        {
            throw new InvalidOperationException("Connection must be open.");
        }

        RequirePassword(migratorPassword, nameof(migratorPassword));
        RequirePassword(appPassword, nameof(appPassword));
        var database = PostgresIdentifier.Quote(PostgresIdentifier.Require(databaseName, nameof(databaseName)));

        await EnsureRoleAsync(
            connection,
            DatabaseRoles.Migrator,
            migratorPassword,
            bypassRls: true,
            cancellationToken);
        await EnsureRoleAsync(
            connection,
            DatabaseRoles.App,
            appPassword,
            bypassRls: false,
            cancellationToken);

        await PostgresCommand.ExecuteAsync(
            connection,
            $"GRANT CONNECT, CREATE ON DATABASE {database} TO {DatabaseRoles.Migrator};",
            cancellationToken);
        await PostgresCommand.ExecuteAsync(
            connection,
            $"GRANT CONNECT ON DATABASE {database} TO {DatabaseRoles.App};",
            cancellationToken);
        await PostgresCommand.ExecuteAsync(
            connection,
            $"GRANT USAGE, CREATE ON SCHEMA public TO {DatabaseRoles.Migrator};",
            cancellationToken);
    }

    private static async Task EnsureRoleAsync(
        DbConnection connection,
        string roleName,
        string password,
        bool bypassRls,
        CancellationToken cancellationToken)
    {
        PostgresIdentifier.Require(roleName, nameof(roleName));
        var attributes = bypassRls
            ? "LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT BYPASSRLS"
            : "LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT NOBYPASSRLS";

        var create = await PostgresCommand.ScalarTextAsync(
            connection,
            $"""
            SELECT CASE
                WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role_name) THEN NULL
                ELSE format('CREATE ROLE %I {attributes} PASSWORD %L', @role_name, @password)
            END
            """,
            cancellationToken,
            ("role_name", roleName),
            ("password", password));
        if (!string.IsNullOrWhiteSpace(create))
        {
            RequireRoleDdl(create);
            await PostgresCommand.ExecuteAsync(connection, create, cancellationToken);
        }

        var alter = await PostgresCommand.ScalarTextAsync(
            connection,
            $"""
            SELECT format('ALTER ROLE %I WITH {attributes} PASSWORD %L', @role_name, @password)
            """,
            cancellationToken,
            ("role_name", roleName),
            ("password", password))
            ?? throw new InvalidOperationException("PostgreSQL did not return role administration SQL.");
        RequireRoleDdl(alter);
        await PostgresCommand.ExecuteAsync(connection, alter, cancellationToken);
    }

    private static void RequirePassword(string password, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        foreach (var character in password)
        {
            if (char.IsControl(character))
            {
                throw new ArgumentException("Password must not contain control characters.", paramName);
            }
        }
    }

    private static void RequireRoleDdl(string sql)
    {
        var trimmed = sql.TrimStart();
        if (trimmed.StartsWith("CREATE ROLE ", StringComparison.Ordinal)
            || trimmed.StartsWith("ALTER ROLE ", StringComparison.Ordinal))
        {
            return;
        }

        throw new InvalidOperationException("Refusing to execute unexpected role administration SQL.");
    }
}
