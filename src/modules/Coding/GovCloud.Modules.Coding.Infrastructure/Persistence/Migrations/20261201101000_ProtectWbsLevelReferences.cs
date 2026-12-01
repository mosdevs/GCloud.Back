using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence.Migrations;

[DbContext(typeof(CodingDbContext))]
[Migration("20261201101000_ProtectWbsLevelReferences")]
public sealed class ProtectWbsLevelReferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE FUNCTION coding.guard_level_references() RETURNS trigger
        LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog
        AS $guard$
        DECLARE parent uuid;
        BEGIN
            IF current_setting('transaction_isolation') <> 'read committed' THEN
                RAISE EXCEPTION 'WBS reference writes require READ COMMITTED isolation' USING ERRCODE = '0A000';
            END IF;
            IF TG_TABLE_NAME = 'wbs_node' THEN
              IF TG_OP = 'INSERT' OR NEW.level_id IS DISTINCT FROM OLD.level_id THEN
                PERFORM 1 FROM coding.wbs_level_definition
                    WHERE id = NEW.level_id AND deleted_at IS NULL AND is_active FOR SHARE;
                IF NOT FOUND THEN
                    RAISE EXCEPTION 'WBS level is unavailable' USING ERRCODE = '23514', CONSTRAINT = 'ck_wbs_active_level';
                END IF;
              END IF;
            ELSE
                IF TG_OP = 'UPDATE' AND OLD.deleted_at IS NULL AND NEW.deleted_at IS NOT NULL THEN
                    IF EXISTS (SELECT 1 FROM coding.wbs_node WHERE level_id = NEW.id AND deleted_at IS NULL)
                        OR EXISTS (SELECT 1 FROM coding.wbs_level_definition
                            WHERE id <> NEW.id AND deleted_at IS NULL AND NEW.id = ANY(allowed_parent_level_ids)) THEN
                        RAISE EXCEPTION 'WBS level is in use' USING ERRCODE = '23514', CONSTRAINT = 'ck_wbs_level_in_use';
                    END IF;
                END IF;
                IF NEW.deleted_at IS NULL THEN
                    FOR parent IN SELECT unnest(NEW.allowed_parent_level_ids) ORDER BY 1 LOOP
                        IF parent <> NEW.id THEN
                            PERFORM 1 FROM coding.wbs_level_definition
                                WHERE id = parent AND deleted_at IS NULL FOR SHARE;
                            IF NOT FOUND THEN
                                RAISE EXCEPTION 'WBS parent level is unavailable' USING ERRCODE = '23514', CONSTRAINT = 'ck_wbs_parent_level';
                            END IF;
                        END IF;
                    END LOOP;
                END IF;
            END IF;
            RETURN NEW;
        END;
        $guard$;
        REVOKE ALL ON FUNCTION coding.guard_level_references() FROM PUBLIC;
        CREATE TRIGGER guard_wbs_node_level BEFORE INSERT OR UPDATE OF level_id ON coding.wbs_node
            FOR EACH ROW EXECUTE FUNCTION coding.guard_level_references();
        CREATE TRIGGER guard_wbs_level_delete BEFORE UPDATE ON coding.wbs_level_definition
            FOR EACH ROW EXECUTE FUNCTION coding.guard_level_references();
        CREATE TRIGGER guard_wbs_level_parents BEFORE INSERT ON coding.wbs_level_definition
            FOR EACH ROW EXECUTE FUNCTION coding.guard_level_references();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TRIGGER guard_wbs_level_parents ON coding.wbs_level_definition;
        DROP TRIGGER guard_wbs_level_delete ON coding.wbs_level_definition;
        DROP TRIGGER guard_wbs_node_level ON coding.wbs_node;
        DROP FUNCTION coding.guard_level_references();
        """);
}
