using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssignmentPolicyVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "version",
                schema: "identity",
                table: "role_assignment",
                type: "bigint",
                nullable: false,
                defaultValue: 1L,
                comment: "نسخه خوش بینانه تخصیص محدوده");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "version",
                schema: "identity",
                table: "role_assignment");
        }
    }
}
