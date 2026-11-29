-- P070 audit.events. Applied by AuditModuleMigrations as govcloud_migrator.
-- Physical partitions are monthly UTC ranges (P043). The hash chain is not per partition
-- and not per day: the application links each row to the chain tip, and the first row of a
-- later UTC day therefore stores the previous populated day's last hash.
-- Privileges for govcloud_app are applied by RuntimeRoleGrants (SELECT, INSERT only).

CREATE SCHEMA IF NOT EXISTS audit;

REVOKE ALL ON SCHEMA audit FROM PUBLIC;

CREATE SEQUENCE IF NOT EXISTS audit.event_chain_seq AS bigint;

REVOKE ALL ON SEQUENCE audit.event_chain_seq FROM PUBLIC;

CREATE TABLE IF NOT EXISTS audit.events (
    id uuid NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    chain_sequence bigint NOT NULL,
    actor_id uuid NOT NULL,
    active_role text NOT NULL,
    action text NOT NULL,
    entity_type text NOT NULL,
    entity_id uuid NULL,
    subproject_id uuid NULL,
    classification_code text NOT NULL,
    client_ip text NULL,
    trace_id text NULL,
    change_summary jsonb NOT NULL,
    previous_hash bytea NOT NULL,
    record_hash bytea NOT NULL,
    CONSTRAINT pk_events PRIMARY KEY (id, occurred_at),
    CONSTRAINT ck_events_chain_sequence CHECK (chain_sequence > 0),
    CONSTRAINT ck_events_active_role CHECK (char_length(active_role) BETWEEN 1 AND 100),
    CONSTRAINT ck_events_action CHECK (char_length(action) BETWEEN 1 AND 100),
    CONSTRAINT ck_events_entity_type CHECK (char_length(entity_type) BETWEEN 1 AND 100),
    CONSTRAINT ck_events_classification CHECK (classification_code IN ('normal', 'internal', 'confidential')),
    CONSTRAINT ck_events_client_ip CHECK (client_ip IS NULL OR char_length(client_ip) BETWEEN 1 AND 64),
    CONSTRAINT ck_events_trace_id CHECK (trace_id IS NULL OR char_length(trace_id) BETWEEN 1 AND 128),
    CONSTRAINT ck_events_change_summary CHECK (jsonb_typeof(change_summary) = 'object'),
    CONSTRAINT ck_events_previous_hash CHECK (octet_length(previous_hash) = 32),
    CONSTRAINT ck_events_record_hash CHECK (octet_length(record_hash) = 32)
) PARTITION BY RANGE (occurred_at);

REVOKE ALL ON TABLE audit.events FROM PUBLIC;

COMMENT ON TABLE audit.events IS 'رویداد ممیزی افزودنی';
COMMENT ON COLUMN audit.events.id IS 'شناسه رویداد';
COMMENT ON COLUMN audit.events.occurred_at IS 'زمان رویداد';
COMMENT ON COLUMN audit.events.chain_sequence IS 'ترتیب زنجیره درهم';
COMMENT ON COLUMN audit.events.actor_id IS 'فاعل';
COMMENT ON COLUMN audit.events.active_role IS 'نقش فعال';
COMMENT ON COLUMN audit.events.action IS 'کنش';
COMMENT ON COLUMN audit.events.entity_type IS 'نوع موجودیت';
COMMENT ON COLUMN audit.events.entity_id IS 'شناسه موجودیت';
COMMENT ON COLUMN audit.events.subproject_id IS 'زیرپروژه';
COMMENT ON COLUMN audit.events.classification_code IS 'سطح طبقه‌بندی';
COMMENT ON COLUMN audit.events.client_ip IS 'نشانی IP';
COMMENT ON COLUMN audit.events.trace_id IS 'شناسه ردیابی';
COMMENT ON COLUMN audit.events.change_summary IS 'خلاصه تغییر';
COMMENT ON COLUMN audit.events.previous_hash IS 'درهم رکورد قبلی';
COMMENT ON COLUMN audit.events.record_hash IS 'درهم این رکورد';

CREATE OR REPLACE FUNCTION audit.reject_mutation()
RETURNS trigger
LANGUAGE plpgsql
SET search_path = pg_catalog
AS $reject$
BEGIN
    RAISE EXCEPTION 'audit.events is append-only'
        USING ERRCODE = '42501';
END;
$reject$;

DROP TRIGGER IF EXISTS events_reject_update ON audit.events;
CREATE TRIGGER events_reject_update
    BEFORE UPDATE ON audit.events
    FOR EACH ROW
    EXECUTE FUNCTION audit.reject_mutation();

DROP TRIGGER IF EXISTS events_reject_delete ON audit.events;
CREATE TRIGGER events_reject_delete
    BEFORE DELETE ON audit.events
    FOR EACH ROW
    EXECUTE FUNCTION audit.reject_mutation();

CREATE INDEX IF NOT EXISTS ix_events_chain_sequence ON audit.events (chain_sequence);
CREATE INDEX IF NOT EXISTS ix_events_occurred_at ON audit.events (occurred_at);

-- January 2026 through December 2028. Later months are created by ensure_month_partition.
DO $precreate$
DECLARE
    month_start timestamp with time zone := TIMESTAMP WITH TIME ZONE '2026-01-01 00:00:00+00';
    month_end timestamp with time zone;
    partition_name text;
BEGIN
    WHILE month_start < TIMESTAMP WITH TIME ZONE '2029-01-01 00:00:00+00' LOOP
        month_end := month_start + INTERVAL '1 month';
        partition_name := 'events_y' || to_char(month_start AT TIME ZONE 'UTC', 'YYYY')
            || 'm' || to_char(month_start AT TIME ZONE 'UTC', 'MM');
        EXECUTE format(
            'CREATE TABLE IF NOT EXISTS audit.%I PARTITION OF audit.events FOR VALUES FROM (%L) TO (%L)',
            partition_name,
            month_start,
            month_end);
        month_start := month_end;
    END LOOP;
END;
$precreate$;

CREATE OR REPLACE FUNCTION audit.ensure_month_partition(p_occurred_at timestamp with time zone)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog
AS $ensure$
DECLARE
    month_start timestamp with time zone;
    month_end timestamp with time zone;
    partition_name text;
BEGIN
    IF p_occurred_at IS NULL THEN
        RAISE EXCEPTION 'occurred_at is required' USING ERRCODE = '22004';
    END IF;

    month_start := (date_trunc('month', (p_occurred_at AT TIME ZONE 'UTC')) AT TIME ZONE 'UTC');
    IF month_start < TIMESTAMP WITH TIME ZONE '2020-01-01 00:00:00+00'
       OR month_start >= TIMESTAMP WITH TIME ZONE '2100-01-01 00:00:00+00' THEN
        RAISE EXCEPTION 'audit partition month is outside the allowed window' USING ERRCODE = '22023';
    END IF;

    month_end := month_start + INTERVAL '1 month';
    partition_name := 'events_y' || to_char(month_start AT TIME ZONE 'UTC', 'YYYY')
        || 'm' || to_char(month_start AT TIME ZONE 'UTC', 'MM');

    IF EXISTS (
        SELECT 1
        FROM pg_catalog.pg_class AS partition_class
        JOIN pg_catalog.pg_namespace AS partition_namespace
            ON partition_namespace.oid = partition_class.relnamespace
        WHERE partition_namespace.nspname = 'audit'
          AND partition_class.relname = partition_name
    ) THEN
        RETURN;
    END IF;

    -- 872034002 is the partition-creation lock class. The chain tip uses 872034001 in the writer.
    PERFORM pg_catalog.pg_advisory_xact_lock(872034002, pg_catalog.hashtext(partition_name));

    IF EXISTS (
        SELECT 1
        FROM pg_catalog.pg_class AS partition_class
        JOIN pg_catalog.pg_namespace AS partition_namespace
            ON partition_namespace.oid = partition_class.relnamespace
        WHERE partition_namespace.nspname = 'audit'
          AND partition_class.relname = partition_name
    ) THEN
        RETURN;
    END IF;

    EXECUTE format(
        'CREATE TABLE audit.%I PARTITION OF audit.events FOR VALUES FROM (%L) TO (%L)',
        partition_name,
        month_start,
        month_end);
END;
$ensure$;

REVOKE ALL ON FUNCTION audit.reject_mutation() FROM PUBLIC;
REVOKE ALL ON FUNCTION audit.ensure_month_partition(timestamp with time zone) FROM PUBLIC;
