using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CodingDbContext))]
[Migration("20261202043700_RequireWbsResponsibility")]
public sealed class RequireWbsResponsibility : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $check$
        BEGIN
            IF EXISTS (SELECT 1 FROM coding.wbs_node WHERE responsible_unit_id IS NULL) THEN
                RAISE EXCEPTION 'Map every existing WBS row to a reviewed OBS unit before requiring responsibility'
                    USING ERRCODE = '23502';
            END IF;
        END;
        $check$;
        ALTER TABLE coding.wbs_node ALTER COLUMN responsible_unit_id SET NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        "ALTER TABLE coding.wbs_node ALTER COLUMN responsible_unit_id DROP NOT NULL;");
}
