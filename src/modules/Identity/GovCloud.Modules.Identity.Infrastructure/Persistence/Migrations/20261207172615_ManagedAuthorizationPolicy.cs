using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ManagedAuthorizationPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE TABLE identity.authorization_policy_seed (version integer PRIMARY KEY); COMMENT ON TABLE identity.authorization_policy_seed IS 'نسخه داده اولیه سیاست مجوز'; COMMENT ON COLUMN identity.authorization_policy_seed.version IS 'نسخه seed تکمیل شده';");
            migrationBuilder.DropIndex(
                name: "IX_role_assignment_user_account_id_role_definition_id",
                schema: "identity",
                table: "role_assignment");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "identity",
                table: "role_definition",
                type: "boolean",
                nullable: false,
                defaultValue: true,
                comment: "فعال بودن نقش");

            migrationBuilder.AddColumn<Guid>(
                name: "owner_program_id",
                schema: "identity",
                table: "role_definition",
                type: "uuid",
                nullable: true,
                comment: "کلان پروژه مالک نقش سفارشی؛ تهی برای نقش پایه");

            migrationBuilder.AddColumn<long>(
                name: "version",
                schema: "identity",
                table: "role_definition",
                type: "bigint",
                nullable: false,
                defaultValue: 1L,
                comment: "نسخه خوش بینانه سیاست نقش");

            migrationBuilder.CreateTable(
                name: "authorization_policy_rule",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    role_definition_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه نقش"),
                    resource_type = table.Column<int>(type: "integer", nullable: false, comment: "کد نوع منبع"),
                    action = table.Column<int>(type: "integer", nullable: false, comment: "کد کنش"),
                    requires_own_result = table.Column<bool>(type: "boolean", nullable: false, comment: "محدودیت مشاهده نتیجه خود"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_authorization_policy_rule", x => x.id);
                    table.CheckConstraint("ck_policy_own_result", "NOT requires_own_result OR (resource_type = 7 AND action = 1)");
                    table.CheckConstraint("ck_policy_resource_action", "resource_type BETWEEN 1 AND 10 AND action BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_authorization_policy_rule_role_definition_role_definition_id",
                        column: x => x.role_definition_id,
                        principalSchema: "identity",
                        principalTable: "role_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "سیاست اجرایی مجوز نقش و منبع و کنش");

            migrationBuilder.CreateIndex(
                name: "IX_role_assignment_user_account_id_role_definition_id",
                schema: "identity",
                table: "role_assignment",
                columns: new[] { "user_account_id", "role_definition_id" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_authorization_policy_rule_role_definition_id_resource_type_~",
                schema: "identity",
                table: "authorization_policy_rule",
                columns: new[] { "role_definition_id", "resource_type", "action" },
                unique: true,
                filter: "deleted_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE identity.authorization_policy_seed");
            migrationBuilder.DropTable(
                name: "authorization_policy_rule",
                schema: "identity");

            migrationBuilder.DropIndex(
                name: "IX_role_assignment_user_account_id_role_definition_id",
                schema: "identity",
                table: "role_assignment");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "identity",
                table: "role_definition");

            migrationBuilder.DropColumn(
                name: "owner_program_id",
                schema: "identity",
                table: "role_definition");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "identity",
                table: "role_definition");

            migrationBuilder.CreateIndex(
                name: "IX_role_assignment_user_account_id_role_definition_id",
                schema: "identity",
                table: "role_assignment",
                columns: new[] { "user_account_id", "role_definition_id" },
                unique: true);
        }
    }
}
