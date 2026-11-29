#!/bin/bash
# GovCloud login roles (P061).
# govcloud_migrator: deploy-only table owner, BYPASSRLS.
# govcloud_app: runtime login, NOBYPASSRLS, not a table owner.
# Passwords come from the environment. Keep attributes aligned with DatabaseRoleBootstrap.
# Subshell so `set -euo pipefail` does not leak when Postgres sources a non-executable init script.
(
set -euo pipefail

if [ -z "${PGPASSWORD:-}" ] && [ -n "${POSTGRES_PASSWORD:-}" ]; then
  export PGPASSWORD="$POSTGRES_PASSWORD"
fi

: "${GOVCLOUD_MIGRATOR_PASSWORD:?GOVCLOUD_MIGRATOR_PASSWORD is required}"
: "${GOVCLOUD_APP_PASSWORD:?GOVCLOUD_APP_PASSWORD is required}"
: "${POSTGRES_DB:?POSTGRES_DB is required}"

psql_user="${PGUSER:-${POSTGRES_USER:-postgres}}"
psql_host_args=()
if [ -n "${PGHOST:-}" ]; then
  psql_host_args=(--host "$PGHOST")
fi

psql \
  --set=ON_ERROR_STOP=1 \
  --no-psqlrc \
  --username "$psql_user" \
  "${psql_host_args[@]}" \
  --dbname "$POSTGRES_DB" \
  -v migrator_password="$GOVCLOUD_MIGRATOR_PASSWORD" \
  -v app_password="$GOVCLOUD_APP_PASSWORD" \
  -v dbname="$POSTGRES_DB" <<'SQL'
SELECT format(
    'CREATE ROLE govcloud_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT BYPASSRLS PASSWORD %L',
    :'migrator_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'govcloud_migrator')
\gexec

SELECT format(
    'ALTER ROLE govcloud_migrator WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT BYPASSRLS PASSWORD %L',
    :'migrator_password')
\gexec

SELECT format(
    'CREATE ROLE govcloud_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT NOBYPASSRLS PASSWORD %L',
    :'app_password')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'govcloud_app')
\gexec

SELECT format(
    'ALTER ROLE govcloud_app WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE INHERIT NOBYPASSRLS PASSWORD %L',
    :'app_password')
\gexec

SELECT format('GRANT CONNECT, CREATE ON DATABASE %I TO govcloud_migrator', :'dbname')
\gexec

SELECT format('GRANT CONNECT ON DATABASE %I TO govcloud_app', :'dbname')
\gexec

GRANT USAGE, CREATE ON SCHEMA public TO govcloud_migrator;
SQL
)
