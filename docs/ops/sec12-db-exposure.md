# SEC-12 — PostgreSQL not reachable from the host (pseudo-ops Compose)

**Requirement (plan.md, stage 2 acceptance):** From the host machine, the PostgreSQL port in pseudo-ops mode must not be reachable from outside the Compose network.

**Scope (P022):** `deploy/compose/compose.yaml` — `postgres` service only. RabbitMQ remains on loopback (`127.0.0.1`) for local tooling; that is intentional and not part of this check.

## Design

| Check | Expected |
| --- | --- |
| `postgres` in `compose.yaml` | No `ports:` section |
| `postgres` networks | `gcloud_dev_data` (`internal: true`) |
| Rendered config | No `ports` under `postgres` |
| Running container | `HostConfig.PortBindings` is `{}`; `docker port` prints nothing |

Only services on the same Compose networks (e.g. future Host/Worker) reach PostgreSQL at hostname `postgres:5432`.

## Automated check

From the repository root:

```powershell
.\deploy\compose\verify-sec12.ps1
```

Exit code `0` means SEC-12 is satisfied for PostgreSQL.

## Manual verification (recorded 2026-11-24)

Stack was running via `docker compose -f deploy/compose/compose.yaml up -d`.

### 1. Rendered compose — no postgres host ports

```powershell
Set-Location deploy\compose
docker compose config
```

Confirm the `postgres:` block has **no** `ports:` key (unlike `rabbitmq`, which lists `127.0.0.1:5672` and `127.0.0.1:15672`).

### 2. Container port bindings

```powershell
docker ps --filter "name=gcloud-dev-postgres" --format "table {{.Names}}\t{{.Ports}}"
```

**Observed:**

```text
NAMES                   PORTS
gcloud-dev-postgres-1   5432/tcp
```

`5432/tcp` without `0.0.0.0:…` or `127.0.0.1:…` means the port is exposed to other containers only, not published to the host.

```powershell
docker port gcloud-dev-postgres-1
```

**Observed:** (empty output — no host mapping)

```powershell
docker inspect gcloud-dev-postgres-1 --format '{{json .HostConfig.PortBindings}}'
docker inspect gcloud-dev-postgres-1 --format '{{json .NetworkSettings.Ports}}'
```

**Observed:**

```text
{}
{"5432/tcp":null}
```

### 3. Host TCP connect — distinguish local Postgres from Compose

A listener on `127.0.0.1:5432` on the **host OS** does **not** prove Compose published PostgreSQL. On the verification host, a non-Docker PostgreSQL instance was listening on `0.0.0.0:5432` / `:::5432` (process unrelated to `gcloud-dev-postgres-1`).

To confirm Compose did not publish the service:

- Use `docker port gcloud-dev-postgres-1` (must be empty).
- Or attempt a TCP connect to the **published** address only if `docker inspect` shows a `HostIp`/`HostPort` pair — there should be none.

Reachability **inside** the Compose network (expected to work):

```powershell
docker run --rm --network gcloud_dev_data `
  pgvector/pgvector:0.8.7-pg16-bookworm `
  pg_isready -h postgres -p 5432
```

(Requires env/credentials matching `.env` / `.env.example` if authentication is enforced for your test image invocation.)

## Development loopback overlay (P024)

`deploy/compose/up.ps1` includes `compose.loopback-db.yaml` by default so a Host process on the developer machine can open `127.0.0.1:5432`. That overlay is not pseudo-ops.

| Mode | Command | Postgres on the host |
|------|---------|----------------------|
| Development | `.\deploy\compose\up.ps1` | `127.0.0.1:5432` only |
| Pseudo-ops | `.\deploy\compose\up.ps1 -NoLoopbackDatabase` | no host port |

`verify-sec12.ps1` renders **base** `compose.yaml` and fails if that file gives `postgres` any `ports:` entry. If the running container publishes something other than `127.0.0.1`, the script fails. Loopback-only is reported as the Development overlay.

Switching a running project from the overlay back to pseudo-ops recreates `postgres` when you `up.ps1 -NoLoopbackDatabase`. Confirm with `docker port <postgres-container>` (empty) and `docker inspect ... PortBindings` (`{}`).

## Result

`compose.yaml` satisfies SEC-12 for PostgreSQL: **no host port publication**, internal-only network. Automated script `deploy/compose/verify-sec12.ps1` passed on 2026-11-24 against the running `gcloud-dev` stack (that run was base compose, before the loopback overlay). Re-run the script after P024; a loopback-only container is not a public bind, and the base file is still the gate.