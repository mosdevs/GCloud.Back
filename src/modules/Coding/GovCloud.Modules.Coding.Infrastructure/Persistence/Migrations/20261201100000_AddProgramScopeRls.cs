using GovCloud.SharedKernel.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CodingDbContext))]
[Migration("20261201100000_AddProgramScopeRls")]
public sealed class AddProgramScopeRls : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION govcloud.allowed_program_ids()
            RETURNS uuid[] LANGUAGE sql STABLE PARALLEL SAFE
            AS $programs$
                SELECT CASE
                    WHEN COALESCE(btrim(current_setting('govcloud.allowed_programs', true)), '') IN ('', '{}')
                        THEN ARRAY[]::uuid[]
                    ELSE btrim(current_setting('govcloud.allowed_programs', true))::uuid[]
                END
            $programs$;
            REVOKE ALL ON FUNCTION govcloud.allowed_program_ids() FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION govcloud.allowed_program_ids() TO govcloud_migrator, govcloud_app;
            DROP POLICY subproject_isolation ON coding.wbs_node;
            CREATE POLICY subproject_isolation ON coding.wbs_node FOR ALL TO govcloud_app
                USING (subproject_id = ANY (govcloud.allowed_subproject_ids())
                    OR program_id = ANY (govcloud.allowed_program_ids()))
                WITH CHECK (subproject_id = ANY (govcloud.allowed_subproject_ids())
                    OR program_id = ANY (govcloud.allowed_program_ids()));
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(RlsProjectPolicySql.ForceSubprojectIsolation("coding", "wbs_node"));
        migrationBuilder.Sql("DROP FUNCTION govcloud.allowed_program_ids();");
    }
}
