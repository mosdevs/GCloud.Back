namespace GovCloud.SharedKernel.Persistence.Rls;

/// <summary>
/// Classification ceiling AND-ed with <see cref="RlsProjectPolicySql"/> subproject isolation.
/// Permissive policies are OR-ed, so this policy is RESTRICTIVE: the row must pass both.
/// A missing or unknown ceiling ranks as normal (1). An unknown row code ranks above confidential and stays hidden.
/// </summary>
public static class RlsClassificationPolicySql
{
    public const string InstallMaxClassificationRankFunction = """
        CREATE SCHEMA IF NOT EXISTS govcloud;

        REVOKE ALL ON SCHEMA govcloud FROM PUBLIC;
        GRANT USAGE ON SCHEMA govcloud TO govcloud_migrator;
        GRANT USAGE ON SCHEMA govcloud TO govcloud_app;

        CREATE OR REPLACE FUNCTION govcloud.max_classification_rank()
        RETURNS smallint
        LANGUAGE sql
        STABLE
        PARALLEL SAFE
        AS $rank$
            SELECT CASE
                WHEN btrim(COALESCE(current_setting('govcloud.max_classification', true), '')) = 'عادی' THEN 1::smallint
                WHEN btrim(COALESCE(current_setting('govcloud.max_classification', true), '')) = 'داخلی' THEN 2::smallint
                WHEN btrim(COALESCE(current_setting('govcloud.max_classification', true), '')) = 'محرمانه' THEN 3::smallint
                WHEN lower(btrim(COALESCE(current_setting('govcloud.max_classification', true), ''))) = 'normal' THEN 1::smallint
                WHEN lower(btrim(COALESCE(current_setting('govcloud.max_classification', true), ''))) = 'internal' THEN 2::smallint
                WHEN lower(btrim(COALESCE(current_setting('govcloud.max_classification', true), ''))) = 'confidential' THEN 3::smallint
                ELSE 1::smallint
            END
        $rank$;

        REVOKE ALL ON FUNCTION govcloud.max_classification_rank() FROM PUBLIC;
        GRANT EXECUTE ON FUNCTION govcloud.max_classification_rank() TO govcloud_migrator;
        GRANT EXECUTE ON FUNCTION govcloud.max_classification_rank() TO govcloud_app;
        """;

    public const string DropMaxClassificationRankFunction = """
        DROP FUNCTION IF EXISTS govcloud.max_classification_rank();
        """;

    public static string ForceClassificationCeiling(
        string schema,
        string table,
        string classificationColumn = "classification_code")
    {
        var schemaSql = Quote(schema, nameof(schema));
        var tableSql = Quote(table, nameof(table));
        var columnSql = Quote(classificationColumn, nameof(classificationColumn));
        return $"""
            ALTER TABLE {schemaSql}.{tableSql} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {schemaSql}.{tableSql} FORCE ROW LEVEL SECURITY;
            DROP POLICY IF EXISTS classification_ceiling ON {schemaSql}.{tableSql};
            CREATE POLICY classification_ceiling
                ON {schemaSql}.{tableSql}
                AS RESTRICTIVE
                FOR ALL
                TO govcloud_app
                USING (
                    CASE {columnSql}
                        WHEN 'normal' THEN 1
                        WHEN 'internal' THEN 2
                        WHEN 'confidential' THEN 3
                        ELSE 4
                    END <= govcloud.max_classification_rank())
                WITH CHECK (
                    CASE {columnSql}
                        WHEN 'normal' THEN 1
                        WHEN 'internal' THEN 2
                        WHEN 'confidential' THEN 3
                        ELSE 4
                    END <= govcloud.max_classification_rank());
            """;
    }

    public static string DropClassificationCeiling(string schema, string table)
    {
        var schemaSql = Quote(schema, nameof(schema));
        var tableSql = Quote(table, nameof(table));
        return $"DROP POLICY IF EXISTS classification_ceiling ON {schemaSql}.{tableSql};";
    }

    private static string Quote(string name, string paramName) =>
        PostgresIdentifier.Quote(PostgresIdentifier.Require(name, paramName));
}
