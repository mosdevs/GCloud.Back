using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdditionalAccessAndAuditorMission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "additional_access_grant",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    user_account_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "ذی‌نفع دسترسی اضافه"),
                    role_definition_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه تعریف نقش ارتقایافته"),
                    role_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, comment: "کد پایدار نقش در زمان اعطا"),
                    requires_explicit_scope = table.Column<bool>(type: "boolean", nullable: false, comment: "آیا نقش در زمان اعطا ستاره‌دار بوده است"),
                    scope_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "نوع محدوده"),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "شروع دسترسی اضافه"),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "انقضای دسترسی اضافه"),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, comment: "دلیل دسترسی اضافه"),
                    scope_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false, comment: "شناسه‌های محدوده"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_additional_access_grant", x => x.id);
                    table.CheckConstraint("ck_additional_access_grant_range", "expires_at > starts_at");
                    table.CheckConstraint("ck_additional_access_grant_reason", "char_length(btrim(reason)) > 0 AND char_length(reason) <= 500");
                    table.ForeignKey(
                        name: "FK_additional_access_grant_role_definition_role_definition_id",
                        column: x => x.role_definition_id,
                        principalSchema: "identity",
                        principalTable: "role_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_additional_access_grant_user_account_user_account_id",
                        column: x => x.user_account_id,
                        principalSchema: "identity",
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "دسترسی اضافه با انقضا");

            migrationBuilder.CreateTable(
                name: "auditor_mission",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    user_account_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "حساب ممیز"),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "شروع مأموریت"),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "پایان مأموریت"),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, comment: "دلیل مأموریت"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_auditor_mission", x => x.id);
                    table.CheckConstraint("ck_auditor_mission_range", "ends_at > starts_at");
                    table.CheckConstraint("ck_auditor_mission_reason", "char_length(btrim(reason)) > 0 AND char_length(reason) <= 500");
                    table.ForeignKey(
                        name: "FK_auditor_mission_user_account_user_account_id",
                        column: x => x.user_account_id,
                        principalSchema: "identity",
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "بازه مأموریت ممیز");

            migrationBuilder.CreateIndex(
                name: "IX_additional_access_grant_business_code",
                schema: "identity",
                table: "additional_access_grant",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_additional_access_grant_role_definition_id",
                schema: "identity",
                table: "additional_access_grant",
                column: "role_definition_id");

            migrationBuilder.CreateIndex(
                name: "IX_additional_access_grant_user_account_id_role_definition_id_~",
                schema: "identity",
                table: "additional_access_grant",
                columns: new[] { "user_account_id", "role_definition_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "IX_auditor_mission_business_code",
                schema: "identity",
                table: "auditor_mission",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_auditor_mission_user_account_id_starts_at",
                schema: "identity",
                table: "auditor_mission",
                columns: new[] { "user_account_id", "starts_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "additional_access_grant",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "auditor_mission",
                schema: "identity");
        }
    }
}
