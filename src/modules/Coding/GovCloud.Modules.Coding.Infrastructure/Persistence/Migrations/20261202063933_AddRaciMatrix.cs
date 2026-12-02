using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRaciMatrix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION coding.raci_roles_valid(roles text[], minimum_count integer, maximum_count integer)
                RETURNS boolean LANGUAGE sql IMMUTABLE PARALLEL SAFE
                SET search_path = pg_catalog
                AS $roles$
                    SELECT roles IS NOT NULL
                        AND cardinality(roles) BETWEEN minimum_count AND maximum_count
                        AND COALESCE(array_ndims(roles), 1) = 1
                        AND NOT EXISTS (SELECT 1 FROM unnest(roles) AS role(code)
                            WHERE code IS NULL OR code !~ '^[a-z][a-z0-9_.]{0,99}$')
                        AND (SELECT count(DISTINCT code) FROM unnest(roles) AS role(code)) = cardinality(roles)
                $roles$;
                REVOKE ALL ON FUNCTION coding.raci_roles_valid(text[], integer, integer) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION coding.raci_roles_valid(text[], integer, integer) TO govcloud_migrator, govcloud_app;
                """);
            migrationBuilder.CreateTable(
                name: "raci_matrix",
                schema: "coding",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه داخلی"),
                    wbs_node_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "شناسه گره ساختار شکست کار"),
                    decision_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, comment: "کد نوع تصمیم؛ خالی برای خود فعالیت"),
                    accountable_role_codes = table.Column<List<string>>(type: "text[]", nullable: false, comment: "کد نقش پاسخگو"),
                    consulted_role_codes = table.Column<List<string>>(type: "text[]", nullable: false, comment: "کد نقش‌های مشورت‌شونده"),
                    informed_role_codes = table.Column<List<string>>(type: "text[]", nullable: false, comment: "کد نقش‌های مطلع"),
                    responsible_role_codes = table.Column<List<string>>(type: "text[]", nullable: false, comment: "کد نقش‌های مسئول اجرا"),
                    business_code = table.Column<string>(type: "text", nullable: false, comment: "کد معنادار کسب‌وکار"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, comment: "زمان ایجاد"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "ایجادکننده"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true, comment: "زمان حذف منطقی"),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "حذف‌کننده")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_raci_matrix", x => x.id);
                    table.CheckConstraint("ck_raci_accountable_roles", "coding.raci_roles_valid(accountable_role_codes, 0, 1)");
                    table.CheckConstraint("ck_raci_consulted_roles", "coding.raci_roles_valid(consulted_role_codes, 0, 32)");
                    table.CheckConstraint("ck_raci_decision_type", "decision_type = '' OR decision_type ~ '^[a-z][a-z0-9_.]{0,63}$'");
                    table.CheckConstraint("ck_raci_informed_roles", "coding.raci_roles_valid(informed_role_codes, 0, 32)");
                    table.CheckConstraint("ck_raci_responsible_roles", "coding.raci_roles_valid(responsible_role_codes, 1, 32)");
                    table.ForeignKey(
                        name: "FK_raci_matrix_wbs_node_wbs_node_id",
                        column: x => x.wbs_node_id,
                        principalSchema: "coding",
                        principalTable: "wbs_node",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "ماتریس مسئولیت فعالیت و نوع تصمیم");

            migrationBuilder.CreateIndex(
                name: "ux_raci_matrix_node_decision",
                schema: "coding",
                table: "raci_matrix",
                columns: new[] { "wbs_node_id", "decision_type" },
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.Sql("""
                ALTER TABLE coding.raci_matrix ENABLE ROW LEVEL SECURITY;
                ALTER TABLE coding.raci_matrix FORCE ROW LEVEL SECURITY;
                CREATE POLICY wbs_visibility ON coding.raci_matrix FOR ALL TO govcloud_app
                    USING (EXISTS (SELECT 1 FROM coding.wbs_node AS node
                        WHERE node.id = raci_matrix.wbs_node_id AND node.deleted_at IS NULL))
                    WITH CHECK (EXISTS (SELECT 1 FROM coding.wbs_node AS node
                        WHERE node.id = raci_matrix.wbs_node_id AND node.deleted_at IS NULL));

                CREATE FUNCTION coding.guard_raci_references() RETURNS trigger
                LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog
                AS $guard$
                BEGIN
                    IF current_setting('transaction_isolation') <> 'read committed' THEN
                        RAISE EXCEPTION 'RACI reference writes require READ COMMITTED isolation' USING ERRCODE = '0A000';
                    END IF;
                    IF TG_TABLE_NAME = 'raci_matrix' THEN
                        IF TG_OP = 'UPDATE' AND (NEW.wbs_node_id IS DISTINCT FROM OLD.wbs_node_id
                            OR NEW.decision_type IS DISTINCT FROM OLD.decision_type) THEN
                            RAISE EXCEPTION 'RACI target is immutable' USING ERRCODE = '23514', CONSTRAINT = 'ck_raci_immutable_target';
                        END IF;
                        IF NEW.deleted_at IS NULL THEN
                            PERFORM 1 FROM coding.wbs_node AS node
                                JOIN coding.wbs_level_definition AS level ON level.id = node.level_id
                                WHERE node.id = NEW.wbs_node_id AND node.deleted_at IS NULL AND node.is_active
                                    AND level.deleted_at IS NULL AND level.is_active
                                    AND (NEW.decision_type <> '' OR level.business_code = 'activity')
                                FOR SHARE OF node, level;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'RACI node is unavailable' USING ERRCODE = '23514', CONSTRAINT = 'ck_raci_active_node';
                            END IF;
                        END IF;
                    ELSIF OLD.deleted_at IS NULL AND NEW.deleted_at IS NOT NULL THEN
                        IF EXISTS (SELECT 1 FROM coding.raci_matrix WHERE wbs_node_id = NEW.id AND deleted_at IS NULL) THEN
                            RAISE EXCEPTION 'WBS node has RACI links' USING ERRCODE = '23514', CONSTRAINT = 'ck_wbs_raci_in_use';
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $guard$;
                REVOKE ALL ON FUNCTION coding.guard_raci_references() FROM PUBLIC;
                CREATE TRIGGER guard_raci_node BEFORE INSERT OR UPDATE ON coding.raci_matrix
                    FOR EACH ROW EXECUTE FUNCTION coding.guard_raci_references();
                CREATE TRIGGER guard_wbs_raci_delete BEFORE UPDATE OF deleted_at ON coding.wbs_node
                    FOR EACH ROW EXECUTE FUNCTION coding.guard_raci_references();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER guard_wbs_raci_delete ON coding.wbs_node;
                DROP TRIGGER guard_raci_node ON coding.raci_matrix;
                DROP FUNCTION coding.guard_raci_references();
                """);
            migrationBuilder.DropTable(
                name: "raci_matrix",
                schema: "coding");
            migrationBuilder.Sql("DROP FUNCTION coding.raci_roles_valid(text[], integer, integer);");
        }
    }
}
