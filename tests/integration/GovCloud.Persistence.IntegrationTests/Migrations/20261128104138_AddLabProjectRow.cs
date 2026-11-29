using System;
using GovCloud.SharedKernel.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Persistence.IntegrationTests.Migrations
{
    /// <inheritdoc />
    public partial class AddLabProjectRow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lab_project_row",
                schema: "lab",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    subproject_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه زیرپروژه"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lab_project_row", x => x.id);
                },
                comment: "ردیف آزمایشی محدوده زیرپروژه");

            migrationBuilder.CreateIndex(
                name: "IX_lab_project_row_subproject_id",
                schema: "lab",
                table: "lab_project_row",
                column: "subproject_id");

            migrationBuilder.Sql(RlsProjectPolicySql.InstallAllowedSubprojectsFunction);
            migrationBuilder.Sql(RlsProjectPolicySql.ForceSubprojectIsolation("lab", "lab_project_row"));
            migrationBuilder.Sql(RlsProjectPolicySql.GrantTableDml("lab", "lab_project_row"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lab_project_row",
                schema: "lab");

            migrationBuilder.Sql(RlsProjectPolicySql.DropAllowedSubprojectsFunction);
        }
    }
}
