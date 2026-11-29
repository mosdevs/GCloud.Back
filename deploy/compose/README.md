# Local infrastructure (Docker Compose)

Development-oriented stack for GovCloud back-end **stage 2** (pieces P020–P024). Production deploy uses different wiring; see `environments/Production.env.example` for key names only.

## Prerequisites

- [Docker](https://docs.docker.com/get-docker/) with Compose v2  
- [.NET 10 SDK](https://dotnet.microsoft.com/download)  
- Enough RAM for OpenSearch (~1 GiB heap in `compose.yaml`)

## Quick start

From the `GCloud.Back` repository root:

```powershell
# 1. Start infrastructure (creates .env from .env.example if missing)
.\deploy\compose\up.ps1

# 2. Optional: confirm Development Keycloak env (bootstrap + client secrets)
.\deploy\compose\seed\seed.ps1

# 2b. Optional: after Keycloak is healthy, verify govcloud machine token (P050)
.\deploy\compose\keycloak\verify-token.ps1

# 3. Connection strings are not in appsettings. Match deploy/compose/.env
#    (these values are the .env.example placeholders). See docs/secrets.md.
dotnet user-secrets set "ConnectionStrings:Primary" "Host=127.0.0.1;Port=5432;Database=govcloud;Username=govcloud_app;Password=dev-only-change-me" --project src/GovCloud.Host
dotnet user-secrets set "ConnectionStrings:RabbitMq" "amqp://app:dev-only-change-me@127.0.0.1:5672/" --project src/GovCloud.Host

# 4. Run the API host on this machine (Development). It is not a Compose service.
dotnet run --project src/GovCloud.Host

# 5. Smoke checks. launchSettings uses http://localhost:5204; trust the URL dotnet run prints.
curl http://localhost:5204/health/live
curl http://localhost:5204/health/ready
```

`/health/ready` is HTTP 200 only when PostgreSQL and RabbitMQ both accept a connection. An empty connection string or a refused connection is HTTP 503. `/health/live` stays process-only.

## Database roles

Compose keeps `POSTGRES_USER` (default `app`) as the cluster bootstrap superuser. Keycloak and Flowable use it. It bypasses row level security, so Host and Worker must not.

`deploy/compose/postgres/init/02-roles.sh` creates two more logins. Passwords are `GOVCLOUD_MIGRATOR_PASSWORD` and `GOVCLOUD_APP_PASSWORD` (placeholders in `.env.example`, overrides in gitignored `.env`). Init runs that script on a new volume. `postgres-bootstrap` runs it again so an existing volume still gets the roles.

| Login | Used by | Row security |
|-------|---------|--------------|
| `govcloud_migrator` | `ConnectionStrings:Migrator` (GovCloud.Migrator only) | `BYPASSRLS`, owns tables it creates |
| `govcloud_app` | `ConnectionStrings:Primary` (Host and Worker) | `NOBYPASSRLS`, not the table owner |

Project queries call `RlsSessionApplicator` inside an open transaction. That sets `govcloud.user_id`, `govcloud.allowed_subprojects` (PostgreSQL `uuid[]` text; empty means no project rows), `govcloud.max_classification`, and `govcloud.is_auditor`. The settings clear when the transaction ends. The HTTP pipeline does not call the applicator yet. On `lab.lab_project_row`, a restrictive policy ANDs `govcloud.max_classification` with the subproject policy. Missing or unknown ceilings expose only `normal` rows.

Volumes created before these roles existed still have tables owned by the bootstrap superuser. Reset with `down.ps1 -RemoveVolumes`, then migrate as `govcloud_migrator`.

## Loopback database overlay

`up.ps1` composes two files:

| File | Role |
|------|------|
| `compose.yaml` | Full dev stack. PostgreSQL has **no** `ports:` entry (SEC-12). |
| `compose.loopback-db.yaml` | Development-only. Publishes `127.0.0.1:5432:5432` and attaches `postgres` to the `loopback` network so that bind is real. |

Host readiness uses `Host=127.0.0.1` because the process is outside Compose and cannot resolve the hostname `postgres`. RabbitMQ is already on `127.0.0.1:5672` in the base file.

Pseudo-ops (no host database port):

```powershell
.\deploy\compose\up.ps1 -NoLoopbackDatabase
.\deploy\compose\verify-sec12.ps1
```

`verify-sec12.ps1` always renders **base** `compose.yaml`. A running container that publishes only `127.0.0.1` is the Development overlay, not a public bind. Any other host address fails the script.

If port 5432 on the host is already taken, the overlay will not bind. Do not point `ConnectionStrings:Primary` at an unrelated local PostgreSQL.

Stop without deleting data:

```powershell
.\deploy\compose\down.ps1
```

Reset dev volumes (destructive):

```powershell
.\deploy\compose\down.ps1 -RemoveVolumes
```

## Environment files

| File | Purpose |
|------|---------|
| `.env.example` | Default Development placeholders; `compose.yaml` loads this + optional `.env` |
| `environments/Development.env.example` | Same role; keep aligned with `.env.example` |
| `environments/Test.env.example` | Test placeholders; **do not reuse** `gcloud_dev_*` volumes |
| `environments/Production.env.example` | Keys only — inject values from secret store at deploy time |

Copy `.env.example` → `.env` to override secrets locally (`.env` is gitignored).

ASP.NET: `appsettings.{Development,Test,Production}.json` in `GovCloud.Host` and `GovCloud.Ingestion.Worker`. Put connection strings in [user secrets](https://learn.microsoft.com/en-us/aspnet/core/security/app-secrets) per `docs/secrets.md`.

## Health endpoints (Host)

- `/health/live` — process liveness. It does not check PostgreSQL or RabbitMQ.
- `/health/ready` — Unhealthy until both PostgreSQL (`ConnectionStrings:Primary`) and RabbitMQ (`ConnectionStrings:RabbitMq`) succeed. The JSON body has fixed descriptions and does not include exception text, SQL, or passwords.

Compose services have their own `healthcheck` blocks; `up.ps1` waits on those before printing next steps.

## WAL practice

Daily `compose.yaml` does not enable WAL archiving. `compose.pitr.yaml` is a separate project (`gcloud-pitr`) with `wal_level=replica` and an archive volume. Commands: `docs/ops/backup.md`.

## Security notes

- Base `compose.yaml` publishes **no** PostgreSQL host port (SEC-12). `.\deploy\compose\verify-sec12.ps1` checks that file.
- `compose.loopback-db.yaml` is the Development exception: `127.0.0.1:5432` only. Leave it out for pseudo-ops.
- Other published ports (RabbitMQ, Keycloak, MinIO, and the rest) are loopback `127.0.0.1`.

## Keycloak realm (P050)

Keycloak imports the **govcloud** realm on startup from `keycloak/import/`. Details, re-import after IGNORE_EXISTING skip, and `verify-token.ps1`: `deploy/compose/keycloak/README.md`.

## Related

- Seed policy: `deploy/compose/seed/README.md`  
- Keycloak realm: `deploy/compose/keycloak/README.md`  
- Secrets: `docs/secrets.md`  
- Backup and the one-time dump restore: `docs/ops/backup.md`  
- Configuration flags: `docs/configuration-flags.md`