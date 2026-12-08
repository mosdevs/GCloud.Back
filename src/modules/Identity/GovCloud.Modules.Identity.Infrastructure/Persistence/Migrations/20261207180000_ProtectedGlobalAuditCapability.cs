using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations;

/// <summary>Protected, default-deny bootstrap capability; not editable by a scoped administrator.</summary>
[DbContext(typeof(IdentityDbContext))]
[Migration("20261207180000_ProtectedGlobalAuditCapability")]
public sealed class ProtectedGlobalAuditCapability : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<bool>(
        name: "can_read_global_audit", schema: "identity", table: "user_account", type: "boolean", nullable: false,
        defaultValue: false, comment: "مجوز حفاظت شده خواندن ممیزی سراسری؛ فقط راه اندازی مصوب");

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(
        name: "can_read_global_audit", schema: "identity", table: "user_account");
}
