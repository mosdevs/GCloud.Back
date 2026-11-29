-- P072 audit.siem_export_queue. Applied by AuditModuleMigrations after 001_audit_events.sql.
-- The row is inserted in the same transaction as audit.events. A later SIEM failure
-- updates this queue and must not roll back a committed audit event (SEC-05).
-- (event_id, occurred_at) matches audit.events (id, occurred_at). There is no foreign key,
-- so detaching an events partition stays a migrator operation.
-- govcloud_app receives UPDATE on this table only, after RuntimeRoleGrants.
-- It still has no UPDATE or DELETE on audit.events.

CREATE TABLE IF NOT EXISTS audit.siem_export_queue (
    event_id uuid NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    enqueued_at timestamp with time zone NOT NULL,
    exported_at timestamp with time zone NULL,
    attempt_count integer NOT NULL DEFAULT 0,
    next_attempt_at timestamp with time zone NOT NULL,
    last_error text NULL,
    CONSTRAINT pk_siem_export_queue PRIMARY KEY (event_id, occurred_at),
    CONSTRAINT ck_siem_export_queue_attempt_count CHECK (attempt_count >= 0),
    CONSTRAINT ck_siem_export_queue_last_error CHECK (
        last_error IS NULL OR char_length(last_error) BETWEEN 1 AND 500)
);

REVOKE ALL ON TABLE audit.siem_export_queue FROM PUBLIC;

COMMENT ON TABLE audit.siem_export_queue IS 'صف تکرار خروجی SIEM';
COMMENT ON COLUMN audit.siem_export_queue.event_id IS 'شناسه رویداد';
COMMENT ON COLUMN audit.siem_export_queue.occurred_at IS 'زمان رویداد';
COMMENT ON COLUMN audit.siem_export_queue.enqueued_at IS 'زمان ورود به صف';
COMMENT ON COLUMN audit.siem_export_queue.exported_at IS 'زمان خروجی موفق';
COMMENT ON COLUMN audit.siem_export_queue.attempt_count IS 'شمار تلاش ناموفق';
COMMENT ON COLUMN audit.siem_export_queue.next_attempt_at IS 'زمان تلاش بعدی';
COMMENT ON COLUMN audit.siem_export_queue.last_error IS 'خطای آخرین تلاش';

CREATE INDEX IF NOT EXISTS ix_siem_export_queue_due
    ON audit.siem_export_queue (next_attempt_at)
    WHERE exported_at IS NULL;
