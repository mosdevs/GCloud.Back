# Keycloak — GovCloud realm (piece P050)

Development Keycloak imports the **govcloud** realm from `import/govcloud-realm.json` when the container starts with `start-dev --import-realm`. Client secrets in that file are substituted from compose env (`KEYCLOAK_WEB_CLIENT_SECRET`, `KEYCLOAK_MACHINE_CLIENT_SECRET`, `KEYCLOAK_IDENTITY_ADMIN_CLIENT_SECRET` in `deploy/compose/.env`).

## Realm and clients

| Item | Value |
|------|--------|
| Realm id | `govcloud` |
| Interactive client | `govcloud-web` — Authorization Code + PKCE (confidential) |
| Machine client | `govcloud-machine` — Client Credentials only (service account) |
| Identity admin client | `govcloud-identity-admin` — Client Credentials only, for session revoke (P054) and the `govcloud.mfa` attribute (P055). Not an API audience |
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

## Identity admin client (P054)

`govcloud-identity-admin` is a confidential service account. Its secret is `${KEYCLOAK_IDENTITY_ADMIN_CLIENT_SECRET}`. The imported client does **not** receive `realm-management` / `manage-users` automatically: Keycloak creates `service-account-govcloud-identity-admin` when the client is imported, and assigning that role in the same realm JSON is unreliable (duplicate service-account user). Host calls stay fail-closed until the role is granted.

After a fresh import (see IGNORE_EXISTING below), from `deploy/compose`:

```powershell
# From deploy/compose. Admin user and password are KEYCLOAK_ADMIN / KEYCLOAK_ADMIN_PASSWORD in .env.
docker compose -f compose.yaml exec keycloak /opt/keycloak/bin/kcadm.sh config credentials --server http://127.0.0.1:8080 --realm master --user $env:KEYCLOAK_ADMIN --password $env:KEYCLOAK_ADMIN_PASSWORD
docker compose -f compose.yaml exec keycloak /opt/keycloak/bin/kcadm.sh add-roles -r govcloud --uusername service-account-govcloud-identity-admin --cclientid realm-management --rolename manage-users
```

Load those two variables into the PowerShell session from `.env` first. Do not commit the password. The Host setting `Identity:KeycloakAdmin:Enabled` stays **false** until this client can call the Admin API. With the flag false, local deactivation still rejects the next API JWT; Keycloak sessions are not revoked.

An existing **govcloud** realm is not updated on container restart. Recreate the Keycloak database to import this client. The same `manage-users` role lets the Host write `govcloud.mfa` (P055).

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

## MFA for external and approver users (P055)

The imported realm sets `browserFlow` to `govcloud-browser`. That flow is cookie or username/password, then subflow `govcloud-browser-conditional-otp`. OTP is required only when the user attribute `govcloud.mfa` equals `required` (`conditional-user-attribute`: `include_group_attributes=false`, `not=false`, `regex=false`). The OTP policy is TOTP, HmacSHA256, 6 digits, 30 seconds.

Keycloak 26 user profile ignores undeclared attributes by default. The realm import therefore registers `govcloud.mfa` on the declarative user profile (admin view/edit only) and sets `unmanagedAttributePolicy` to `ADMIN_EDIT`. Without that, Admin API writes of `govcloud.mfa` are dropped and browser login issues a code after password alone.

`govcloud-web` binds that browser flow. `govcloud-machine` stays non-interactive: standard flow, implicit flow, and direct access grants stay off, and it has no browser-flow override.

The Host sets `govcloud.mfa=required` when a contractor invitation is issued, then revokes existing sessions so a password-only session cannot continue. With `Identity:KeycloakAdmin:Enabled` false (the default until `manage-users` is granted), that marker is unavailable and invitation issue fails closed with `identity.mfa_marker_unavailable`. It does not store an invitation that could log in without a second factor.

An existing **govcloud** realm is not updated on restart (`IGNORE_EXISTING`). Re-import with the database recreate steps above before expecting this flow.

```powershell
.\deploy\compose\keycloak\verify-mfa-denial.ps1
```

The script creates a temporary user with `govcloud.mfa=required` and no OTP credential, walks the browser login, and passes only when Keycloak does not issue an authorization code. It deletes the user afterward and does not print passwords or tokens. Exit code 2 means Keycloak was not reachable.

`manage-users` on `service-account-govcloud-identity-admin` is still granted with the commands above. The realm JSON does not attach that role.

## Dev machine token (client credentials)

With the stack up and Keycloak healthy on `http://127.0.0.1:8080`:

```powershell
.\deploy\compose\keycloak\verify-token.ps1
```

The script reads `KEYCLOAK_MACHINE_CLIENT_SECRET` from `deploy/compose/.env` (or falls back to `.env.example`), requests a token for client `govcloud-machine`, and prints token length plus `aud`, `iss`, and `exp` from the JWT payload without printing the full access token by default.

Use `-ShowToken` only when you need the raw JWT for debugging.

## Admin console

Bootstrap admin credentials come from `KEYCLOAK_ADMIN` / `KEYCLOAK_ADMIN_PASSWORD` in `.env` (Development only). Console: http://127.0.0.1:8080/ (master realm admin).