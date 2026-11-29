using GovCloud.SharedKernel.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Persistence.IntegrationTests.Migrations
{
    /// <inheritdoc />
    public partial class AddLabProjectRowClassification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "classification_code",
                schema: "lab",
                table: "lab_project_row",
                type: "text",
                nullable: false,
                defaultValue: "normal",
                comment: "طبقه‌بندی");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lab_project_row_classification_code",
                schema: "lab",
                table: "lab_project_row",
                sql: "classification_code IN ('normal', 'internal', 'confidential')");

            migrationBuilder.Sql(RlsClassificationPolicySql.InstallMaxClassificationRankFunction);
            migrationBuilder.Sql(RlsClassificationPolicySql.ForceClassificationCeiling("lab", "lab_project_row"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RlsClassificationPolicySql.DropClassificationCeiling("lab", "lab_project_row"));
            migrationBuilder.Sql(RlsClassificationPolicySql.DropMaxClassificationRankFunction);

            migrationBuilder.DropCheckConstraint(
                name: "ck_lab_project_row_classification_code",
                schema: "lab",
                table: "lab_project_row");

            migrationBuilder.DropColumn(
                name: "classification_code",
                schema: "lab",
                table: "lab_project_row");
        }
    }
}
