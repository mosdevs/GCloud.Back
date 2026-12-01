using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations;

/// <summary>Technical durable security state. Not domain entities and never stores credentials.</summary>
[DbContext(typeof(IdentityDbContext))]
[Migration("20261201090000_AddIdentitySecurityRecovery")]
public sealed class AddIdentitySecurityRecovery : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE identity.keycloak_revocation (
            user_account_id uuid PRIMARY KEY REFERENCES identity.user_account(id) ON DELETE RESTRICT,
            subject varchar(128) NOT NULL CHECK (length(subject) > 0),
            attempt_count integer NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
            next_attempt_at timestamptz NOT NULL,
            completed_at timestamptz NULL
        );
        CREATE INDEX ix_keycloak_revocation_due ON identity.keycloak_revocation(next_attempt_at) WHERE completed_at IS NULL;
        COMMENT ON TABLE identity.keycloak_revocation IS 'صف پایدار ابطال نشست هویت';
        COMMENT ON COLUMN identity.keycloak_revocation.user_account_id IS 'شناسه حساب غیرفعال‌شده';
        COMMENT ON COLUMN identity.keycloak_revocation.subject IS 'شناسه موضوع Keycloak بدون اطلاعات ورود';
        COMMENT ON COLUMN identity.keycloak_revocation.attempt_count IS 'تعداد تلاش و حصار مالکیت اجاره';
        COMMENT ON COLUMN identity.keycloak_revocation.next_attempt_at IS 'زمان تلاش بعدی یا پایان اجاره';
        COMMENT ON COLUMN identity.keycloak_revocation.completed_at IS 'زمان تأیید ابطال نشست';
        CREATE TABLE identity.keycloak_event_checkpoint (
            realm varchar(128) PRIMARY KEY,
            from_ms bigint NOT NULL DEFAULT 0 CHECK (from_ms >= 0),
            to_ms bigint NULL CHECK (to_ms IS NULL OR to_ms >= from_ms),
            page_offset integer NOT NULL DEFAULT 0 CHECK (page_offset >= 0)
        );
        COMMENT ON TABLE identity.keycloak_event_checkpoint IS 'نشانگر دریافت رویداد امنیتی Keycloak';
        COMMENT ON COLUMN identity.keycloak_event_checkpoint.realm IS 'قلمرو منبع رویداد';
        COMMENT ON COLUMN identity.keycloak_event_checkpoint.from_ms IS 'ابتدای پنجره به میلی‌ثانیه یونیکس با هم‌پوشانی';
        COMMENT ON COLUMN identity.keycloak_event_checkpoint.to_ms IS 'انتهای ثابت پنجره به میلی‌ثانیه یونیکس';
        COMMENT ON COLUMN identity.keycloak_event_checkpoint.page_offset IS 'مکان ادامه صفحه‌بندی پنجره';
        CREATE TABLE identity.keycloak_event_inbox (
            realm varchar(128) NOT NULL,
            event_id uuid NOT NULL,
            received_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (realm, event_id)
        );
        COMMENT ON TABLE identity.keycloak_event_inbox IS 'شناسه یکتای رویداد امنیتی دریافت‌شده';
        COMMENT ON COLUMN identity.keycloak_event_inbox.realm IS 'قلمرو منبع برای جداسازی شناسه‌ها';
        COMMENT ON COLUMN identity.keycloak_event_inbox.event_id IS 'شناسه یکتای رویداد منبع برای حذف تکرار';
        COMMENT ON COLUMN identity.keycloak_event_inbox.received_at IS 'زمان دریافت موفق و هم‌تراکنش با ممیزی';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE identity.keycloak_event_inbox;
        DROP TABLE identity.keycloak_event_checkpoint;
        DROP TABLE identity.keycloak_revocation;
        """);
}
