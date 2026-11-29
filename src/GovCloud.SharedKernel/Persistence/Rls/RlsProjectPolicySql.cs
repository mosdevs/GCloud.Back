namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Row level security for a project table keyed by subproject id.
/// The policy applies to <see cref="DatabaseRoles.App"/> only.
/// <see cref="DatabaseRoles.Migrator"/> is created with <c>BYPASSRLS</c> so deploy can still read and write.
/// Empty, missing, or <c>{}</c> allowed-subproject settings match no rows.
/// </summary>
public static class RlsProjectPolicySql
{
    public const string InstallAllowedSubprojectsFunction = """
        CREATE SCHEMA IF NOT EXISTS govcloud;

        REVOKE ALL ON SCHEMA govcloud FROM PUBLIC;
        GRANT USAGE ON SCHEMA govcloud TO govcloud_migrator;
        GRANT USAGE ON SCHEMA govcloud TO govcloud_app;

        CREATE OR REPLACE FUNCTION govcloud.allowed_subproject_ids()
        RETURNS uuid[]
        LANGUAGE sql
        STABLE
        PARALLEL SAFE
        AS $allowed$
            SELECT CASE
                WHEN COALESCE(btrim(current_setting('govcloud.allowed_subprojects', true)), '') IN ('', '{}')
                    THEN ARRAY[]::uuid[]
                ELSE btrim(current_setting('govcloud.allowed_subprojects', true))::uuid[]
            END
        $allowed$;

        REVOKE ALL ON FUNCTION govcloud.allowed_subproject_ids() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION govcloud.allowed_subproject_ids() TO govcloud_migrator;
        GRANT EXECUTE ON FUNCTION govcloud.allowed_subproject_ids() TO govcloud_app;
        """;

    public const string DropAllowedSubprojectsFunction = """
        DROP FUNCTION IF EXISTS govcloud.allowed_subproject_ids();
        DROP SCHEMA IF EXISTS govcloud;
        """;

    public static string ForceSubprojectIsolation(string schema, string table, string subprojectColumn = "subproject_id")
    {
        var schemaSql = Quote(schema, nameof(schema));
        var tableSql = Quote(table, nameof(table));
        var columnSql = Quote(subprojectColumn, nameof(subprojectColumn));
        return $"""
            ALTER TABLE {schemaSql}.{tableSql} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {schemaSql}.{tableSql} FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS subproject_isolation ON {schemaSql}.{tableSql};
            CREATE POLICY subproject_isolation
                ON {schemaSql}.{tableSql}
                FOR ALL
                TO govcloud_app
                USING ({columnSql} = ANY (govcloud.allowed_subproject_ids()))
                WITH CHECK ({columnSql} = ANY (govcloud.allowed_subproject_ids()));
            """;
    }

    public static string GrantTableDml(string schema, string table)
    {
        var schemaSql = Quote(schema, nameof(schema));
        var tableSql = Quote(table, nameof(table));
        return $"""
            GRANT USAGE ON SCHEMA {schemaSql} TO govcloud_app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON {schemaSql}.{tableSql} TO govcloud_app;
            """;
    }

    private static string Quote(string name, string paramName) =>
        PostgresIdentifier.Quote(PostgresIdentifier.Require(name, paramName));
}
