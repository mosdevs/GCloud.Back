# Backup and restore (stage 2)

Logical backup is `pg_dump` / `pg_restore`. WAL archiving for pseudo-ops practice is `deploy/compose/compose.pitr.yaml`. Daily `deploy/compose/compose.yaml` does not turn `archive_mode` on.

Measured RPO/RTO and a point-in-time replay belong to stage 26 (plan: SEC-10, NFR-03, DB-01), in `docs/ops/restore-drill.md` when that stage is done. Targets from the plan: lose at most one hour of data, restore within eight hours. This page does not claim those numbers were measured.

Commands below use the container's local socket (`pg_dump` / `psql` with no `-h`). The official image trusts local sockets, so the password is not placed on the command line. They work while PostgreSQL has no host port (base compose, SEC-12). Run them from `GCloud.Back`. The running dev container name is `gcloud-dev-postgres-1` when the project name is `gcloud-dev`.

Image pin, same digest as `compose.yaml`:

```text
pgvector/pgvector:0.8.7-pg16-bookworm@sha256:484e838076e04939d27d3e176e91c86eea96236126023be8d3059761122e579f
```

Role and database match `deploy/compose/.env.example` unless `deploy/compose/.env` overrides them: user `app`, database `govcloud`.

## Logical backup

Custom format (what the drill below used):

```powershell
docker exec gcloud-dev-postgres-1 pg_dump --username=app --dbname=govcloud --format=custom --no-owner --no-acl --file=/tmp/govcloud.dump
docker cp gcloud-dev-postgres-1:/tmp/govcloud.dump .\govcloud.dump
docker exec gcloud-dev-postgres-1 rm -f /tmp/govcloud.dump
```

Plain SQL, if you want `psql` instead of `pg_restore`:

```powershell
docker exec gcloud-dev-postgres-1 pg_dump --username=app --dbname=govcloud --no-owner --no-acl --file=/tmp/govcloud.sql
docker cp gcloud-dev-postgres-1:/tmp/govcloud.sql .\govcloud.sql
docker exec gcloud-dev-postgres-1 rm -f /tmp/govcloud.sql
```

`docker compose -f deploy/compose/compose.yaml exec -T postgres pg_dump ...` is the same server; `-T` is required when you do not want a TTY. Do not commit the dump. It is a copy of the database.

## Restore onto an empty instance

The empty instance is a second container. It does not mount `gcloud_dev_postgres_data` and it publishes no host port. `POSTGRES_PASSWORD` is required by the image entrypoint; local `pg_restore` does not send it. Use the Development placeholder (or the value in `.env` if you overrode it).

```powershell
docker rm -f gcloud-restore-empty 2>$null
docker run -d --name gcloud-restore-empty `
  -e POSTGRES_USER=app `
  -e POSTGRES_PASSWORD=dev-only-change-me `
  -e POSTGRES_DB=govcloud `
  pgvector/pgvector:0.8.7-pg16-bookworm@sha256:484e838076e04939d27d3e176e91c86eea96236126023be8d3059761122e579f

# wait until this prints "accepting connections"
docker exec gcloud-restore-empty pg_isready -U app -d govcloud

docker cp .\govcloud.dump gcloud-restore-empty:/tmp/govcloud.dump
docker exec gcloud-restore-empty pg_restore --username=app --dbname=govcloud --no-owner --no-acl /tmp/govcloud.dump
docker exec gcloud-restore-empty psql -U app -d govcloud -c "SELECT extname FROM pg_extension ORDER BY 1;"
```

Plain SQL restore into that same empty database:

```powershell
docker cp .\govcloud.sql gcloud-restore-empty:/tmp/govcloud.sql
docker exec gcloud-restore-empty psql --username=app --dbname=govcloud --set=ON_ERROR_STOP=1 --file=/tmp/govcloud.sql
```

Remove the empty instance when you are finished. This does not touch the dev volume.

```powershell
docker rm -f gcloud-restore-empty
```

`docker port gcloud-restore-empty` must print nothing. `5432/tcp` in `docker ps` without `127.0.0.1` or `0.0.0.0` means the port stays inside Docker.

## WAL / PITR path

`compose.pitr.yaml` is a separate Compose project (`gcloud-pitr`). Do not merge it with `compose.yaml`. Its volumes are `gcloud_pitr_postgres_data` and `gcloud_pitr_wal_archive`, not the dev volume.

Settings passed to Postgres:

- `wal_level=replica`
- `archive_mode=on`
- `archive_timeout=60s` (Postgres reports this as `1min`)
- `archive_command=test ! -f /var/lib/postgresql/wal_archive/%f && cp %p /var/lib/postgresql/wal_archive/%f`

The archive directory is a volume mounted at `/var/lib/postgresql/wal_archive`, created by the entrypoint as `postgres:postgres` mode `700` before the server starts. No host port is published. Postgres still listens on `0.0.0.0` inside the container network namespace; that is not a host publish. Confirm with `docker port` (empty) and `docker ps` (`5432/tcp` only).

```powershell
docker compose -f deploy/compose/compose.pitr.yaml up -d
docker compose -f deploy/compose/compose.pitr.yaml exec -T postgres pg_isready -U app -d govcloud
docker compose -f deploy/compose/compose.pitr.yaml exec -T postgres psql -U app -d govcloud -c "SHOW wal_level;" -c "SHOW archive_mode;" -c "SHOW archive_command;"
docker compose -f deploy/compose/compose.pitr.yaml exec -T postgres psql -U app -d govcloud -c "SELECT pg_switch_wal();"
docker compose -f deploy/compose/compose.pitr.yaml exec -T postgres ls -la /var/lib/postgresql/wal_archive
docker compose -f deploy/compose/compose.pitr.yaml exec -T postgres psql -U app -d govcloud -c "SELECT archived_count, failed_count, last_archived_wal, last_failed_wal FROM pg_stat_archiver;"
```

Wait until the log line `PostgreSQL init process complete; ready for start up.` before `pg_switch_wal`. The entrypoint starts a temporary server to run `postgres/init`, then shuts it down. A command in that window fails with `the database system is shutting down`.

Stop the practice stack without deleting the archive volume:

```powershell
docker compose -f deploy/compose/compose.pitr.yaml down
```

`down -v` also deletes `gcloud_pitr_postgres_data` and `gcloud_pitr_wal_archive`. Replaying those segments onto a timeline is the stage 26 drill, not this page.

## Recorded restore exercise (2026-11-24)

Ran on this workstation at about 12:45 (UTC+3:30) against the already running `gcloud-dev-postgres-1` (Compose project `gcloud-dev`, base `compose.yaml`, no host port on Postgres).

1. Source identity: `current_user` `app`, `current_database` `govcloud`.
2. Probe on the source, then removed after the restore:

```sql
CREATE TABLE p024_restore_probe (id integer PRIMARY KEY, note text NOT NULL);
INSERT INTO p024_restore_probe (id, note) VALUES (1, 'p024-2026-11-24');
```

Source read back `1 | p024-2026-11-24`.

3. `pg_dump --format=custom --no-owner --no-acl` inside the source container. Copied to the host temp directory. Size **2546 bytes**. The temp file and `/tmp/p024-govcloud.dump` in the source container were deleted afterward.
4. Empty instance `gcloud-p024-restore-empty`, same image digest, `POSTGRES_USER=app`, `POSTGRES_DB=govcloud`, Development placeholder password, **no** `-p`. `pg_isready` succeeded. `docker port gcloud-p024-restore-empty` printed nothing.
5. `pg_restore --username=app --dbname=govcloud --no-owner --no-acl` **exit code 0**.
6. Query on the empty instance:

```text
 id |      note
----+-----------------
  1 | p024-2026-11-24
```

Extensions on the empty instance:

```text
 extname
----------
 pgcrypto
 plpgsql
 vector
```

7. Cleanup: `DROP TABLE p024_restore_probe` on the dev database (`to_regclass('public.p024_restore_probe')` was null afterward). `docker rm -f gcloud-p024-restore-empty`.

### WAL archive check the same day

`docker compose -f deploy/compose/compose.pitr.yaml up -d` on a new volume. After init finished:

```text
 wal_level
-----------
 replica

 archive_mode
--------------
 on

 archive_command
------------------------------------------------------------------------------------------
 test ! -f /var/lib/postgresql/wal_archive/%f && cp %p /var/lib/postgresql/wal_archive/%f

 archive_timeout
-----------------
 1min
```

`SELECT pg_switch_wal();` returned `0/20000F0`. Archive directory:

```text
-rw------- 1 postgres postgres 16777216 Nov 24 09:15 000000010000000000000001
-rw------- 1 postgres postgres 16777216 Nov 24 09:16 000000010000000000000002
```

`pg_stat_archiver`: `archived_count` 2, `failed_count` 0, `last_archived_wal` `000000010000000000000002`, `last_failed_wal` null.

`docker ps` showed `5432/tcp` with no host address. `docker port gcloud-pitr-postgres-1` printed nothing. The container was then removed with `docker compose -f deploy/compose/compose.pitr.yaml down` (volumes `gcloud_pitr_postgres_data` and `gcloud_pitr_wal_archive` kept). Segments were not restored onto a second timeline. That replay is stage 26.

## بازردیابی CV1-005 — مرجع جدید

مرجع فعال `ElzamatSanad.docx` است. ظرفیت، MFA، قفل تلاش ناموفق، حد نگهداری ده‌سال، RPO/RTO و ASVS L2 موجود تصمیم‌های امن قبلی‌اند؛ سند جدید اعداد آن‌ها را عیناً تجویز نمی‌کند. تا تصویب سیاست جایگزین کاهش نمی‌یابند. جزئیات قانونی نگهداری/آرشیو/حذف در §۸-۱۰-۶/۷ همچنان نیازمند تعیین تکلیف کارفرماست. Keycloak داخلی طبق ADR0015 مستقل از LDAP/SSO است؛ realm و DB هویت هر دو باید پشتیبان داشته باشند. تمرین dump قبلی حفظ می‌شود و اثبات PITR/RPO/RTO نیست. `Integrations:Ldap` و اتصال SIEM کارفرما و runtime جانشینی موکول‌اند؛ وجود تنظیمات یا port به معنی اتصال واقعی نیست. راه‌اندازی آزمایشی و تغییر کد مجوز deploy یا بازیابی مخرب محیط عملیاتی نیست.
