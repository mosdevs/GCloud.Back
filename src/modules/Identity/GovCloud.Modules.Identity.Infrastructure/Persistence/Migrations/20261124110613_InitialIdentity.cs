using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "identity");

            migrationBuilder.CreateTable(
                name: "role_definition",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    display_name = table.Column<string>(type: "text", nullable: false, comment: "نام نمایشی قابل پیکربندی"),
                    requires_explicit_scope = table.Column<bool>(type: "boolean", nullable: false, comment: "آیا نقش ستاره‌دار ماتریس است و محدوده صریح می‌خواهد"),
                    allowed_scope_kinds = table.Column<string[]>(type: "text[]", nullable: false, comment: "گونه‌های محدوده مجاز"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_definition", x => x.id);
                },
                comment: "تعریف نقش کسب‌وکار");

            migrationBuilder.CreateTable(
                name: "user_account",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    keycloak_subject_id = table.Column<string>(type: "text", nullable: false, comment: "شناسه موضوع Keycloak"),
                    display_name = table.Column<string>(type: "text", nullable: false, comment: "نام نمایشی"),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "نوع حساب"),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "وضعیت حساب"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_account", x => x.id);
                },
                comment: "حساب کاربری محلی");

            migrationBuilder.CreateTable(
                name: "role_assignment",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    user_account_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه حساب کاربری"),
                    role_definition_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه تعریف نقش"),
                    role_code = table.Column<string>(type: "text", nullable: false, comment: "کد پایدار نقش در زمان تخصیص"),
                    requires_explicit_scope = table.Column<bool>(type: "boolean", nullable: false, comment: "آیا نقش در زمان تخصیص ستاره‌دار بوده است"),
                    scope_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "نوع محدوده"),
                    scope_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false, comment: "شناسه‌های محدوده"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_assignment", x => x.id);
                    table.ForeignKey(
                        name: "FK_role_assignment_user_account_user_account_id",
                        column: x => x.user_account_id,
                        principalSchema: "identity",
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "تخصیص نقش به حساب کاربری");

            migrationBuilder.CreateIndex(
                name: "IX_role_assignment_user_account_id",
                schema: "identity",
                table: "role_assignment",
                column: "user_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_assignment_user_account_id_role_definition_id",
                schema: "identity",
                table: "role_assignment",
                columns: new[] { "user_account_id", "role_definition_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_role_definition_business_code",
                schema: "identity",
                table: "role_definition",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_account_business_code",
                schema: "identity",
                table: "user_account",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_account_keycloak_subject_id",
                schema: "identity",
                table: "user_account",
                column: "keycloak_subject_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "role_assignment",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "role_definition",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "user_account",
                schema: "identity");
        }
    }
}
