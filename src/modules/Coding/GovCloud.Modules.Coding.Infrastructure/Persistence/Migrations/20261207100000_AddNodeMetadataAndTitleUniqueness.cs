using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CodingDbContext))]
[Migration("20261207100000_AddNodeMetadataAndTitleUniqueness")]
public sealed class AddNodeMetadataAndTitleUniqueness : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Hold the write lock through preflight and constraint creation. Never repair user data implicitly.
        migrationBuilder.Sql("""
            LOCK TABLE coding.wbs_node IN SHARE ROW EXCLUSIVE MODE;
            DO $preflight$
            BEGIN
                IF EXISTS (SELECT 1 FROM coding.wbs_node WHERE deleted_at IS NULL
                    GROUP BY parent_id, title_normalized HAVING count(*) > 1) THEN
                    RAISE EXCEPTION 'coding.node_duplicate_title: resolve sibling title conflicts before migration'
                        USING ERRCODE = '23505';
                END IF;
            END
            $preflight$;
            """);

        foreach (var (name, length, comment) in new[]
        {
            ("description", 4000, "شرح جزء"),
            ("objective", 4000, "هدف جزء"),
            ("scope_description", 4000, "محدوده جزء"),
            ("project_type", 100, "نوع اعلامی پروژه یا جزء"),
            ("execution_status", 100, "وضعیت اجرای اعلامی"),
        })
        {
            migrationBuilder.AddColumn<string>(name, "wbs_node", schema: "coding",
                type: $"character varying({length})", maxLength: length, nullable: true, comment: comment);
        }

        migrationBuilder.Sql("""
            CREATE UNIQUE INDEX ux_wbs_node_parent_title
                ON coding.wbs_node (parent_id, title_normalized) NULLS NOT DISTINCT
                WHERE deleted_at IS NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("ux_wbs_node_parent_title", "wbs_node", "coding");
        foreach (var name in new[] { "description", "objective", "scope_description", "project_type", "execution_status" })
        {
            migrationBuilder.DropColumn(name, "wbs_node", "coding");
        }
    }
}
