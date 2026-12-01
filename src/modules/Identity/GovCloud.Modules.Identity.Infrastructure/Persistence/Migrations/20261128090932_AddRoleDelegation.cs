using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRoleDelegation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "role_delegation",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    delegator_user_account_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "تفویض‌دهنده"),
                    delegatee_user_account_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "تفویض‌گیرنده"),
                    role_definition_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه تعریف نقش تفویض‌شده"),
                    role_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, comment: "کد پایدار نقش در زمان تفویض"),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "شروع بازه تفویض"),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "پایان بازه تفویض"),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, comment: "دلیل تفویض"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_delegation", x => x.id);
                    table.CheckConstraint("ck_role_delegation_parties", "delegator_user_account_id <> delegatee_user_account_id");
                    table.CheckConstraint("ck_role_delegation_range", "ends_at > starts_at");
                    table.CheckConstraint("ck_role_delegation_reason", "char_length(btrim(reason)) > 0 AND char_length(reason) <= 500");
                    table.ForeignKey(
                        name: "FK_role_delegation_role_definition_role_definition_id",
                        column: x => x.role_definition_id,
                        principalSchema: "identity",
                        principalTable: "role_definition",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_role_delegation_user_account_delegatee_user_account_id",
                        column: x => x.delegatee_user_account_id,
                        principalSchema: "identity",
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_role_delegation_user_account_delegator_user_account_id",
                        column: x => x.delegator_user_account_id,
                        principalSchema: "identity",
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "تفویض نقش");

            migrationBuilder.CreateIndex(
                name: "IX_role_delegation_business_code",
                schema: "identity",
                table: "role_delegation",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_role_delegation_delegatee_user_account_id",
                schema: "identity",
                table: "role_delegation",
                column: "delegatee_user_account_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_delegation_delegator_user_account_id_delegatee_user_ac~",
                schema: "identity",
                table: "role_delegation",
                columns: new[] { "delegator_user_account_id", "delegatee_user_account_id", "role_definition_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "IX_role_delegation_role_definition_id",
                schema: "identity",
                table: "role_delegation",
                column: "role_definition_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "role_delegation",
                schema: "identity");
        }
    }
}
