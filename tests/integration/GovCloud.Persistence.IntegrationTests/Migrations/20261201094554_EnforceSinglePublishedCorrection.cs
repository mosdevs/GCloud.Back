using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Persistence.IntegrationTests.Migrations
{
    /// <inheritdoc />
    public partial class EnforceSinglePublishedCorrection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_lab_note_supersedes_id",
                schema: "lab",
                table: "lab_note",
                column: "supersedes_id",
                unique: true,
                filter: "recorded_at IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_lab_note_supersedes_id",
                schema: "lab",
                table: "lab_note");
        }
    }
}
