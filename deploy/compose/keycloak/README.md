# Keycloak — GovCloud realm (piece P050)

Development Keycloak imports the **govcloud** realm from `import/govcloud-realm.json` when the container starts with `start-dev --import-realm`. Client secrets in that file are substituted from compose env (`KEYCLOAK_WEB_CLIENT_SECRET`, `KEYCLOAK_MACHINE_CLIENT_SECRET` in `deploy/compose/.env`).

## Realm and clients

| Item | Value |
|------|--------|
| Realm id | `govcloud` |
| Interactive client | `govcloud-web` — Authorization Code + PKCE (confidential) |
| Machine client | `govcloud-machine` — Client Credentials only (service account) |
| API audience (JWT) | `govcloud-api` — via client scope `govcloud-api-audience` for Host JWT validation (piece **P052**) |

Business roles and authorization remain in the local identity schema (piece **P051**), not in Keycloak realm roles beyond defaults.

## Security defaults in the imported realm (SEC-02)

- Public registration off; password reset off (contractor invite is application-owned later).
- Password policy: length 12–128, not username/email (ASVS-aligned; no composition/history rules).
- Brute-force: temporary lockout after 5 failures (`LINEAR`, max wait 900s).
- SSO idle 1800s / max 28800s; access token lifespan **300s**; refresh rotation with max reuse 0.
- `govcloud-web`: Authorization Code + required PKCE S256; no direct access grants.
- `govcloud-machine`: Client Credentials only (no interactive login, no refresh token).

Dev issuer for Host JWT later (**P052**): `http://127.0.0.1:8080/realms/govcloud` (use `127.0.0.1`, not `localhost` — the compose publish is IPv4 loopback only).

## Import behavior

Keycloak uses **IGNORE_EXISTING** for realm import: if the **govcloud** realm already exists in the keycloak Postgres database, startup **skips** re-import and changes to `govcloud-realm.json` do not apply automatically. Client secrets from `${KEYCLOAK_*}` are resolved **once at import** and stored in Postgres; changing `.env` alone does not rotate them.

Preferred re-import (keeps `govcloud` / other DBs):

```powershell
# from deploy/compose
docker compose -f compose.yaml stop keycloak
docker compose -f compose.yaml exec -T postgres env PGPASSWORD=dev-only-change-me `
  psql -U app -d postgres -c "DROP DATABASE IF EXISTS keycloak;"
docker compose -f compose.yaml exec -T postgres env PGPASSWORD=dev-only-change-me `
  psql -U app -d postgres -c "CREATE DATABASE keycloak OWNER app;"
docker compose -f compose.yaml up -d --force-recreate keycloak
```

Full wipe (also drops Postgres volume data for RabbitMQ/MinIO/etc.): `.\deploy\compose\down.ps1 -RemoveVolumes` then `.\up.ps1`.

## Deferred pieces (P051–P055)

Not in this scaffold:

- MFA enforcement and realm tuning beyond the imported JSON
- Local identity module / invite flows
- Host JWT middleware and API authorization wiring (**P052**)

## Dev machine token (client credentials)

With the stack up and Keycloak healthy on `http://127.0.0.1:8080`:

```powershell
.\deploy\compose\keycloak\verify-token.ps1
```

The script reads `KEYCLOAK_MACHINE_CLIENT_SECRET` from `deploy/compose/.env` (or falls back to `.env.example`), requests a token for client `govcloud-machine`, and prints token length plus `aud`, `iss`, and `exp` from the JWT payload without printing the full access token by default.

Use `-ShowToken` only when you need the raw JWT for debugging.

## Admin console

Bootstrap admin credentials come from `KEYCLOAK_ADMIN` / `KEYCLOAK_ADMIN_PASSWORD` in `.env` (Development only). Console: http://127.0.0.1:8080/ (master realm admin).