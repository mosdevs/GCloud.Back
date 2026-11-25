# Local seed (stage 2, piece P023)

There is **no business seed data** in this repository yet. Databases start empty aside from PostgreSQL extensions (`deploy/compose/postgres/init`) and sidecar schema migrations on first run.

## Development-only: Keycloak bootstrap admin

When you use Development placeholders (`deploy/compose/.env` copied from `.env.example` or `environments/Development.env.example`), Keycloak `start-dev` maps:

- `KEYCLOAK_ADMIN` → bootstrap admin username  
- `KEYCLOAK_ADMIN_PASSWORD` → bootstrap admin password  

Keycloak creates this account when the **keycloak** database is new. It is local Development convenience, not production identity.

## GovCloud realm import (P050)

On start, Keycloak imports realm **govcloud** from `deploy/compose/keycloak/import/govcloud-realm.json` (`--import-realm`). Client secrets must be set in `.env`:

- `KEYCLOAK_WEB_CLIENT_SECRET`
- `KEYCLOAK_MACHINE_CLIENT_SECRET`
- `KEYCLOAK_IDENTITY_ADMIN_CLIENT_SECRET` (service account `govcloud-identity-admin`; assign `manage-users` after import — see keycloak/README.md)

See `deploy/compose/keycloak/README.md` for IGNORE_EXISTING behavior and how to wipe Keycloak state to re-import.

## Verify machine token

After the stack is healthy:

```powershell
.\deploy\compose\keycloak\verify-token.ps1
```

## Test / Production templates

- `environments/Test.env.example` — do not commit filled `KEYCLOAK_ADMIN_PASSWORD` values; use an isolated gitignored `.env` for a test stack.  
- `environments/Production.env.example` — variable names only; secrets come from the deployment secret store.

## Optional validation

Run `deploy/compose/seed/seed.ps1` to confirm Development env placeholders (bootstrap admin and client secrets) are present. The script does **not** seed business data; realm import is performed by the Keycloak container on startup.