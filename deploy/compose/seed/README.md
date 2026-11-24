# Local seed (stage 2, piece P023)

There is **no business seed data** in this repository yet. Databases start empty aside from PostgreSQL extensions (`deploy/compose/postgres/init`) and sidecar schema migrations on first run.

## Development-only: Keycloak bootstrap admin

When you use Development placeholders (`deploy/compose/.env` copied from `.env.example` or `environments/Development.env.example`), Keycloak `start-dev` maps:

- `KEYCLOAK_ADMIN` → bootstrap admin username  
- `KEYCLOAK_ADMIN_PASSWORD` → bootstrap admin password  

Keycloak creates this account when the **keycloak** database is new. It is local Development convenience, not realm import or production identity.

## Test / Production templates

- `environments/Test.env.example` — do not commit filled `KEYCLOAK_ADMIN_PASSWORD` values; use an isolated gitignored `.env` for a test stack.  
- `environments/Production.env.example` — variable names only; secrets come from the deployment secret store.

## Optional validation

Run `deploy/compose/seed/seed.ps1` to confirm Development env placeholders are present before you rely on the Keycloak bootstrap admin. The script does **not** import realms or seed business data.