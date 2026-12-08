using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence.Migrations;

[DbContext(typeof(IdentityDbContext))]
[Migration("20261207190000_SingleSessionRevocation")]
public sealed class SingleSessionRevocation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE identity.single_session_revocation (
            user_account_id uuid NOT NULL REFERENCES identity.user_account(id) ON DELETE RESTRICT,
            session_id varchar(128) NOT NULL CHECK (session_id ~ '^[a-zA-Z0-9_-]{1,128}$'),
            subject varchar(128) NOT NULL CHECK (subject ~ '^[a-zA-Z0-9_-]{1,128}$'),
            requested_by uuid NOT NULL,
            request_id uuid NOT NULL DEFAULT gen_random_uuid(),
            trace_id varchar(128) NULL,
            attempt_count integer NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
            next_attempt_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            completed_at timestamptz NULL,
            PRIMARY KEY(user_account_id, session_id)
        );
        CREATE INDEX ix_single_session_revocation_due ON identity.single_session_revocation(next_attempt_at) WHERE completed_at IS NULL;
        COMMENT ON TABLE identity.single_session_revocation IS 'صف پایدار ابطال همان نشست؛ فاقد رمز یا توکن';
        COMMENT ON COLUMN identity.single_session_revocation.user_account_id IS 'شناسه حساب مالک نشست';
        COMMENT ON COLUMN identity.single_session_revocation.session_id IS 'شناسه فنی نشست ارائه‌دهنده؛ هرگز در DTO نمایش داده نمی‌شود';
        COMMENT ON COLUMN identity.single_session_revocation.subject IS 'شناسه موضوع مالک نشست';
        COMMENT ON COLUMN identity.single_session_revocation.requested_by IS 'درخواست‌کننده مجاز ابطال';
        COMMENT ON COLUMN identity.single_session_revocation.request_id IS 'حصار نسل درخواست برای رد تکمیل اجاره قدیمی';
        COMMENT ON COLUMN identity.single_session_revocation.trace_id IS 'شناسه پیگیری درخواست';
        COMMENT ON COLUMN identity.single_session_revocation.attempt_count IS 'تعداد تلاش و حصار اجاره';
        COMMENT ON COLUMN identity.single_session_revocation.next_attempt_at IS 'زمان تلاش بعد یا پایان اجاره';
        COMMENT ON COLUMN identity.single_session_revocation.completed_at IS 'زمان تأیید ابطال و ثبت ممیزی نتیجه';
        """);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE identity.single_session_revocation;");
}
