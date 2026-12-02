using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddObsResponsibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "responsible_unit_id",
                schema: "coding",
                table: "wbs_node",
                type: "uuid",
                nullable: true,
                comment: "شناسه واحد مسئول سازمانی");

            migrationBuilder.CreateTable(
                name: "obs_unit",
                schema: "coding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    parent_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "شناسه واحد والد"),
                    title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, comment: "عنوان واحد"),
                    title_normalized = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false, comment: "عنوان نرمال‌شده واحد"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "وضعیت فعال"),
                    business_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_obs_unit", x => x.id);
                    table.CheckConstraint("ck_obs_unit_no_self_parent", "parent_id IS NULL OR parent_id <> id");
                    table.ForeignKey(
                        name: "FK_obs_unit_obs_unit_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "coding",
                        principalTable: "obs_unit",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "واحد ساختار شکست سازمانی");

            migrationBuilder.CreateIndex(
                name: "IX_wbs_node_responsible_unit_id",
                schema: "coding",
                table: "wbs_node",
                column: "responsible_unit_id");

            migrationBuilder.CreateIndex(
                name: "IX_obs_unit_parent_id",
                schema: "coding",
                table: "obs_unit",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ux_obs_unit_business_code",
                schema: "coding",
                table: "obs_unit",
                column: "business_code",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_wbs_node_obs_unit_responsible_unit_id",
                schema: "coding",
                table: "wbs_node",
                column: "responsible_unit_id",
                principalSchema: "coding",
                principalTable: "obs_unit",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(GovCloud.SharedKernel.Persistence.Rls.RlsProjectPolicySql.GrantTableDml("coding", "obs_unit"));
            migrationBuilder.Sql("""
                CREATE FUNCTION coding.guard_obs_references() RETURNS trigger
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog
                AS $guard$
                BEGIN
                    IF current_setting('transaction_isolation') <> 'read committed' THEN
                        RAISE EXCEPTION 'OBS reference writes require READ COMMITTED' USING ERRCODE = '0A000';
                    END IF;
                    IF TG_TABLE_NAME = 'wbs_node' THEN
                        IF TG_OP = 'INSERT' OR NEW.responsible_unit_id IS DISTINCT FROM OLD.responsible_unit_id
                            OR (OLD.deleted_at IS NOT NULL AND NEW.deleted_at IS NULL) THEN
                            PERFORM 1 FROM coding.obs_unit WHERE id = NEW.responsible_unit_id
                                AND deleted_at IS NULL AND is_active FOR SHARE;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'Responsible unit unavailable' USING ERRCODE = '23514', CONSTRAINT = 'ck_wbs_responsible_unit';
                            END IF;
                        END IF;
                    ELSE
                        IF TG_OP = 'UPDATE' AND NEW.parent_id IS DISTINCT FROM OLD.parent_id THEN
                            RAISE EXCEPTION 'OBS parent is immutable' USING ERRCODE = '23514', CONSTRAINT = 'ck_obs_parent_immutable';
                        END IF;
                        IF TG_OP = 'UPDATE' AND OLD.deleted_at IS NULL
                            AND (NEW.deleted_at IS NOT NULL OR NOT NEW.is_active) THEN
                            IF EXISTS (SELECT 1 FROM coding.obs_unit WHERE parent_id = NEW.id AND deleted_at IS NULL)
                                OR EXISTS (SELECT 1 FROM coding.wbs_node WHERE responsible_unit_id = NEW.id AND deleted_at IS NULL) THEN
                                RAISE EXCEPTION 'OBS unit is in use' USING ERRCODE = '23514', CONSTRAINT = 'ck_obs_unit_in_use';
                            END IF;
                        END IF;
                        IF NEW.deleted_at IS NULL AND NEW.parent_id IS NOT NULL THEN
                            PERFORM 1 FROM coding.obs_unit WHERE id = NEW.parent_id
                                AND deleted_at IS NULL AND is_active FOR SHARE;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'OBS parent unavailable' USING ERRCODE = '23514', CONSTRAINT = 'ck_obs_active_parent';
                            END IF;
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $guard$;
                REVOKE ALL ON FUNCTION coding.guard_obs_references() FROM PUBLIC;
                CREATE TRIGGER guard_obs_unit BEFORE INSERT OR UPDATE ON coding.obs_unit
                    FOR EACH ROW EXECUTE FUNCTION coding.guard_obs_references();
                CREATE TRIGGER guard_wbs_responsible_unit BEFORE INSERT OR UPDATE OF responsible_unit_id, deleted_at ON coding.wbs_node
                    FOR EACH ROW EXECUTE FUNCTION coding.guard_obs_references();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER guard_wbs_responsible_unit ON coding.wbs_node;
                DROP TRIGGER guard_obs_unit ON coding.obs_unit;
                DROP FUNCTION coding.guard_obs_references();
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_wbs_node_obs_unit_responsible_unit_id",
                schema: "coding",
                table: "wbs_node");

            migrationBuilder.DropTable(
                name: "obs_unit",
                schema: "coding");

            migrationBuilder.DropIndex(
                name: "IX_wbs_node_responsible_unit_id",
                schema: "coding",
                table: "wbs_node");

            migrationBuilder.DropColumn(
                name: "responsible_unit_id",
                schema: "coding",
                table: "wbs_node");
        }
    }
}
