using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIdentityPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "permission_definition",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    display_name = table.Column<string>(type: "text", nullable: false, comment: "نام نمایشی"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_permission_definition", x => x.id);
                },
                comment: "تعریف مجوز");

            migrationBuilder.CreateTable(
                name: "role_permission",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    role_definition_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه تعریف نقش"),
                    permission_definition_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه تعریف مجوز"),
                    role_code = table.Column<string>(type: "text", nullable: false, comment: "کد پایدار نقش در زمان اعطا"),
                    permission_code = table.Column<string>(type: "text", nullable: false, comment: "کد پایدار مجوز در زمان اعطا"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_permission", x => x.id);
                    table.ForeignKey(
                        name: "FK_role_permission_permission_definition_permission_definition~",
                        column: x => x.permission_definition_id,
                        principalSchema: "identity",
                        principalTable: "permission_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_role_permission_role_definition_role_definition_id",
                        column: x => x.role_definition_id,
                        principalSchema: "identity",
                        principalTable: "role_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "اعطای مجوز به نقش");

            migrationBuilder.CreateIndex(
                name: "IX_permission_definition_business_code",
                schema: "identity",
                table: "permission_definition",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_role_permission_business_code",
                schema: "identity",
                table: "role_permission",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_role_permission_permission_definition_id",
                schema: "identity",
                table: "role_permission",
                column: "permission_definition_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_permission_role_definition_id_permission_definition_id",
                schema: "identity",
                table: "role_permission",
                columns: new[] { "role_definition_id", "permission_definition_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "role_permission",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "permission_definition",
                schema: "identity");
        }
    }
}
