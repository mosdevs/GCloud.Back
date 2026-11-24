-- Design sketch: monthly RANGE partitioning for audit.events (Gregorian UTC months).
-- Not applied by EF migrations in stage 4; operational DDL for DBA review.

CREATE SCHEMA IF NOT EXISTS audit;

CREATE TABLE IF NOT EXISTS audit.events (
    id uuid NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    event_type text NOT NULL,
    payload jsonb NOT NULL,
    CONSTRAINT pk_audit_events PRIMARY KEY (id, occurred_at)
) PARTITION BY RANGE (occurred_at);

-- Example child partitions (UTC month boundaries):
-- CREATE TABLE audit.events_y2026m01 PARTITION OF audit.events
--     FOR VALUES FROM ('2026-01-01 00:00:00+00') TO ('2026-02-01 00:00:00+00');
-- CREATE TABLE audit.events_y2026m02 PARTITION OF audit.events
--     FOR VALUES FROM ('2026-02-01 00:00:00+00') TO ('2026-03-01 00:00:00+00');

CREATE INDEX IF NOT EXISTS ix_audit_events_occurred_at ON audit.events (occurred_at);