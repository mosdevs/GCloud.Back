using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractorInvitation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contractor_invitation",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    contract_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه قرارداد"),
                    letter_reference = table.Column<string>(type: "text", nullable: false, comment: "شماره نامه رسمی"),
                    letter_reference_normalized = table.Column<string>(type: "text", nullable: false, comment: "شماره نامه نرمال‌شده"),
                    display_name = table.Column<string>(type: "text", nullable: false, comment: "نام پیمانکار در نامه"),
                    keycloak_subject_id = table.Column<string>(type: "text", nullable: false, comment: "شناسه موضوع Keycloak"),
                    token_hash = table.Column<byte[]>(type: "bytea", nullable: false, comment: "درهم توکن یک‌بارمصرف"),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false, comment: "وضعیت دعوت"),
                    contract_ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "پایان قرارداد"),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "انقضای مؤثر دعوت"),
                    grace_days_applied = table.Column<int>(type: "integer", nullable: false, comment: "مهلت پس از قرارداد در زمان صدور"),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان پذیرش"),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان ابطال"),
                    revoked_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "ابطال‌کننده"),
                    user_account_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "شناسه حساب ساخته‌شده"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contractor_invitation", x => x.id);
                    table.CheckConstraint("ck_contractor_invitation_expiry", "expires_at >= contract_ends_at");
                    table.CheckConstraint("ck_contractor_invitation_grace", "grace_days_applied >= 0 AND grace_days_applied <= 90");
                    table.CheckConstraint("ck_contractor_invitation_status", "status IN ('Pending', 'Accepted', 'Revoked')");
                    table.CheckConstraint("ck_contractor_invitation_status_login", "(\r\n    status = 'Accepted'\r\n    AND user_account_id IS NOT NULL\r\n    AND accepted_at IS NOT NULL\r\n)\r\nOR (\r\n    status = 'Pending'\r\n    AND user_account_id IS NULL\r\n    AND accepted_at IS NULL\r\n    AND revoked_at IS NULL\r\n    AND revoked_by IS NULL\r\n)\r\nOR (\r\n    status = 'Revoked'\r\n    AND user_account_id IS NULL\r\n    AND accepted_at IS NULL\r\n    AND revoked_at IS NOT NULL\r\n    AND revoked_by IS NOT NULL\r\n)");
                    table.CheckConstraint("ck_contractor_invitation_token_hash_len", "octet_length(token_hash) = 32");
                    table.ForeignKey(
                        name: "FK_contractor_invitation_user_account_user_account_id",
                        column: x => x.user_account_id,
                        principalSchema: "identity",
                        principalTable: "user_account",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "دعوت پیمانکار");

            migrationBuilder.CreateIndex(
                name: "ix_contractor_invitation_contract_id",
                schema: "identity",
                table: "contractor_invitation",
                column: "contract_id");

            migrationBuilder.CreateIndex(
                name: "IX_contractor_invitation_user_account_id",
                schema: "identity",
                table: "contractor_invitation",
                column: "user_account_id");

            migrationBuilder.CreateIndex(
                name: "ux_contractor_invitation_business_code",
                schema: "identity",
                table: "contractor_invitation",
                column: "business_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_contractor_invitation_letter",
                schema: "identity",
                table: "contractor_invitation",
                columns: new[] { "contract_id", "letter_reference_normalized" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_contractor_invitation_pending_subject",
                schema: "identity",
                table: "contractor_invitation",
                columns: new[] { "contract_id", "keycloak_subject_id" },
                unique: true,
                filter: "status = 'Pending' AND deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ux_contractor_invitation_token_hash",
                schema: "identity",
                table: "contractor_invitation",
                column: "token_hash",
                unique: true);

            migrationBuilder.Sql(@"
CREATE TABLE IF NOT EXISTS identity.outbox_message (
  message_id uuid PRIMARY KEY,
  occurred_at timestamptz NOT NULL,
  type text NOT NULL,
  payload jsonb NOT NULL,
  trace_id text NULL,
  published_at timestamptz NULL,
  attempt_count integer NOT NULL DEFAULT 0
);
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contractor_invitation",
                schema: "identity");

            migrationBuilder.Sql("DROP TABLE IF EXISTS identity.outbox_message;");
        }
    }
}
