using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Persistence.IntegrationTests.Migrations
{
    /// <inheritdoc />
    public partial class InitialLab : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "lab");

            migrationBuilder.CreateTable(
                name: "lab_note",
                schema: "lab",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    body = table.Column<string>(type: "text", nullable: false, comment: "متن یادداشت"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده"),
                    valid_from = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "آغاز اعتبار کسب‌وکار"),
                    valid_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "پایان اعتبار کسب‌وکار"),
                    recorded_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان ثبت در سامانه"),
                    recorded_to = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "پایان بازه ثبت"),
                    supersedes_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "شناسه ردیف جایگزین‌شده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lab_note", x => x.id);
                },
                comment: "یادداشت آزمایشی");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lab_note",
                schema: "lab");
        }
    }
}
