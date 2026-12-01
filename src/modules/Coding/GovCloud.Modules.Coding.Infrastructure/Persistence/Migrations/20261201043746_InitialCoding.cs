using System;
using System.Collections.Generic;
using GovCloud.SharedKernel.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCoding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "coding");

            migrationBuilder.CreateTable(
                name: "wbs_level_definition",
                schema: "coding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, comment: "نام سطح"),
                    title_normalized = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false, comment: "نام نرمال‌شده سطح"),
                    accepts_activities = table.Column<bool>(type: "boolean", nullable: false, comment: "پذیرش فعالیت"),
                    is_system_default = table.Column<bool>(type: "boolean", nullable: false, comment: "سطح پیش‌فرض سامانه"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "فعال بودن سطح"),
                    allowed_parent_level_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false, comment: "شناسه‌های سطوح والد مجاز"),
                    business_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wbs_level_definition", x => x.id);
                },
                comment: "تعریف سطح ساختار شکست کار");

            migrationBuilder.CreateTable(
                name: "wbs_node",
                schema: "coding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    program_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه برنامه کلان"),
                    subproject_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه زیرپروژه"),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "شناسه گره والد"),
                    level_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه سطح ساختار شکست"),
                    title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, comment: "عنوان گره"),
                    title_normalized = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, comment: "عنوان نرمال‌شده گره"),
                    weight = table.Column<decimal>(type: "numeric(9,4)", nullable: false, comment: "وزن گره"),
                    sort_order = table.Column<int>(type: "integer", nullable: false, comment: "ترتیب نمایش"),
                    classification_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "سطح طبقه‌بندی"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "وضعیت فعال"),
                    business_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wbs_node", x => x.id);
                    table.CheckConstraint("ck_wbs_node_classification_code", "classification_code IN ('normal', 'internal', 'confidential')");
                    table.CheckConstraint("ck_wbs_node_no_self_parent", "parent_id IS NULL OR parent_id <> id");
                    table.CheckConstraint("ck_wbs_node_sort_order", "sort_order >= 0");
                    table.CheckConstraint("ck_wbs_node_weight", "weight >= 0");
                    table.ForeignKey(
                        name: "FK_wbs_node_wbs_level_definition_level_id",
                        column: x => x.level_id,
                        principalSchema: "coding",
                        principalTable: "wbs_level_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_wbs_node_wbs_node_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "coding",
                        principalTable: "wbs_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "گره ساختار شکست کار");

            migrationBuilder.CreateIndex(
                name: "ux_wbs_level_definition_business_code",
                schema: "coding",
                table: "wbs_level_definition",
                column: "business_code",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_wbs_level_definition_title_normalized",
                schema: "coding",
                table: "wbs_level_definition",
                column: "title_normalized",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_wbs_node_level_id",
                schema: "coding",
                table: "wbs_node",
                column: "level_id");

            migrationBuilder.CreateIndex(
                name: "ix_wbs_node_parent_id",
                schema: "coding",
                table: "wbs_node",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ix_wbs_node_subproject_id",
                schema: "coding",
                table: "wbs_node",
                column: "subproject_id");

            migrationBuilder.CreateIndex(
                name: "ix_wbs_node_title_normalized",
                schema: "coding",
                table: "wbs_node",
                column: "title_normalized");

            migrationBuilder.CreateIndex(
                name: "ux_wbs_node_business_code",
                schema: "coding",
                table: "wbs_node",
                column: "business_code",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.Sql(RlsProjectPolicySql.InstallAllowedSubprojectsFunction);
            migrationBuilder.Sql(RlsProjectPolicySql.ForceSubprojectIsolation("coding", "wbs_node"));
            migrationBuilder.Sql(RlsClassificationPolicySql.InstallMaxClassificationRankFunction);
            migrationBuilder.Sql(RlsClassificationPolicySql.ForceClassificationCeiling("coding", "wbs_node"));
            migrationBuilder.Sql(RlsProjectPolicySql.GrantTableDml("coding", "wbs_level_definition"));
            migrationBuilder.Sql(RlsProjectPolicySql.GrantTableDml("coding", "wbs_node"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsClassificationPolicySql.DropClassificationCeiling("coding", "wbs_node"));
            migrationBuilder.Sql("DROP POLICY IF EXISTS subproject_isolation ON coding.wbs_node;");

            migrationBuilder.DropTable(
                name: "wbs_node",
                schema: "coding");

            migrationBuilder.DropTable(
                name: "wbs_level_definition",
                schema: "coding");
        }
    }
}
