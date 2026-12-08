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

## Independent identity and lifecycle correction (CV1, through P082)

The dedicated realm is the application's independent credential provider (ADR 0015); no LDAP, identity federation or organizational SSO is required. Existing subjects and local IDs are preserved. Passwords, OTP secrets, recovery tokens and raw session IDs are never accepted by profile APIs or returned by account/session DTOs.

With the Identity database and verified admin adapter configured, `/api/v1/identity/programs/{programId}/accounts` exposes scoped management of local profiles/status. Creation provisions a disabled Keycloak user and disabled local record without roles; it enables local admission only after both persist and provider enable/logout succeeds. Partial provisioning leaves disabled rows for operator reconciliation. Do not delete orphan users automatically. Management lists contain accounts created by the manager plus self; direct detail additionally permits targets whose complete scope resolves under that manager. Contract-scoped administration remains denied until the deferred Contracts ownership adapter exists.

Suspended/disabled accounts fail the next local JWT lookup even if external logout is pending. The durable revocation queue retries external logout. Reactivation revokes old provider sessions before local activation and does not restore expired scopes. All human JWTs validate their signed `sid` against active provider sessions when `Identity:KeycloakAdmin:Enabled=true`; provider failure or missing sid rejects authentication. Without that adapter, session/recovery APIs return unavailable and no remote logout guarantee is claimed. Token/session checks use bounded responses and disable HTTP redirects.

Use the authenticated provider account console at `/realms/govcloud/account/` for password change and self session controls. Public password reset remains off. An authorized MFA-protected local administrator can request `POST .../accounts/{id}/recovery`; Keycloak sends a standard UPDATE_PASSWORD action email with 300 second expiry. Configure the realm SMTP transport from secrets using the approved environment procedure before using recovery; SMTP success and completion are not established by HTTP 202. The API accepts neither a password nor a redirect URL. Recovery first revokes sessions; the link does not reactivate a suspended/disabled local account or remove required OTP. Recovery initiation is limited to five requests per local actor per minute.

`GET .../accounts/{id}/sessions` and `DELETE .../sessions/{handle}` support self or permitted administrators, using opaque owner-bound handles. The same unknown outcome covers unrelated and missing handles. Successful provider logout and LOGOUT_ERROR are imported by the existing durable security inbox as separate audit actions, preserving source occurrence time in the summary. Administrative session revocation is a separate event; expiry is never presented as explicit logout. The existing audit checkpoint and replay protections still apply.

Backup includes the Keycloak database (credentials, MFA and sessions), the Identity database (status/scopes/policy, audit and revocation checkpoints), and approved encrypted configuration secrets. Keep their restoration point consistent; restoring Identity alone does not restore provider credentials. The existing backup exercise is not new proof of PITR/RPO/RTO or live recovery completion.

The import explicitly defines every client scope it references. `basic` supplies the real user `sub` and session `auth_time`; `profile`, `email`, `web-origins`, and `acr` retain the standard Keycloak claims. `roles` maps resolved realm/client roles and their audiences, and is attached only to the identity admin client. An explicit `clientScopes` import does not fill in undeclared built-in scopes automatically.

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

`fullScopeAllowed` stays **false** on every GovCloud client. The identity admin client's dedicated role scope permits only `realm-management` / `manage-users` and `view-events`; the service account must also be explicitly granted those roles. Its token contains the intersection of assigned roles and allowed scope roles. A role scope mapping is not a service-account privilege grant.

Keycloak **26.8.2** additionally requires the `kc-admin-api` scope and the realm Admin REST API URL in the token's audience. Only `govcloud-identity-admin` receives that scope by default. Its built-in `oidc-admin-api-audience-mapper` computes the audience from the server's configured frontend URL; it is not a hardcoded API URL or the GovCloud API audience. Keep Keycloak's audience check enabled. See the [26.8.2 upgrading guide](https://www.keycloak.org/docs/26.8.2/upgrading/#admin-rest-api-now-enforces-an-audience-check) and [matching mapper source](https://github.com/keycloak/keycloak/blob/26.8.2/services/src/main/java/org/keycloak/protocol/oidc/mappers/AdminApiAudienceMapper.java).

After a fresh import (see IGNORE_EXISTING below), from `deploy/compose`:

```powershell
# From deploy/compose. Admin user and password are KEYCLOAK_ADMIN / KEYCLOAK_ADMIN_PASSWORD in .env.
docker compose -f compose.yaml exec keycloak /opt/keycloak/bin/kcadm.sh config credentials --server http://127.0.0.1:8080 --realm master --user $env:KEYCLOAK_ADMIN --password $env:KEYCLOAK_ADMIN_PASSWORD
docker compose -f compose.yaml exec keycloak /opt/keycloak/bin/kcadm.sh add-roles -r govcloud --uusername service-account-govcloud-identity-admin --cclientid realm-management --rolename manage-users
docker compose -f compose.yaml exec keycloak /opt/keycloak/bin/kcadm.sh add-roles -r govcloud --uusername service-account-govcloud-identity-admin --cclientid realm-management --rolename view-events
```

Load those two variables into the PowerShell session from `.env` first. Do not commit the password. The Host setting `Identity:KeycloakAdmin:Enabled` stays **false** until this client can call the Admin API. With the flag false, local deactivation rejects the next API JWT and returns `identity.session_revocation_pending`; its durable logout job remains queued. No remote logout is reported as successful. Enable the setting after granting both roles so recovery and event import run.

An existing **govcloud** realm is not updated on container restart. Apply the explicit update steps below. The same `manage-users` role lets the Host write `govcloud.mfa` (P055).

## Import behavior

Keycloak uses **IGNORE_EXISTING** for realm import: if the **govcloud** realm already exists in the keycloak Postgres database, startup **skips** re-import and changes to `govcloud-realm.json` do not apply automatically. Client secrets from `${KEYCLOAK_*}` are resolved **once at import** and stored in Postgres; changing `.env` alone does not rotate them.

### Updating an existing realm

1. Back up the existing realm/database under the environment's approved procedure. Keep remote administration disabled in the Host until verification succeeds.
2. As a realm administrator, create or update the scopes and their mappers from `import/govcloud-realm.json`: `basic`, `roles`, `web-origins`, `acr`, `profile`, `email`, `govcloud-api-audience`, and `kc-admin-api`. Update existing scope objects in place, preserving their IDs, unrelated realm configuration, users, and client secrets.
3. Match each GovCloud client's default/optional scope assignments to the JSON. Keep `fullScopeAllowed` off. In **Clients > govcloud-identity-admin > Client scopes > dedicated scope > Scope**, assign only `realm-management` / `manage-users` and `view-events`. Do not add these role scope mappings, the `roles` scope, or `kc-admin-api` to the web/machine clients.
4. Grant the identity admin service account the two required roles using the explicit commands above. These assignments remain an administrator action, separate from the realm's allowed role scope mappings.
5. Apply the browser flow, authentication reference configurations, and admin-only `govcloud.mfa` profile attribute from the same JSON if the realm predates them. Retain password/OTP authentication and PKCE requirements.
6. Obtain fresh tokens after the update. Verify a protected user's login requires OTP, its access token has the real `sub` and signed `pwd`/`otp` AMR, and the identity admin token carries `kc-admin-api`, the computed Admin REST audience, and only its assigned in-scope management roles. Verify the required Admin REST operations before enabling Host remote administration. Do not print or save bearer tokens in diagnostic logs.

The version-matched [OIDC scope factory](https://github.com/keycloak/keycloak/blob/26.8.2/services/src/main/java/org/keycloak/protocol/oidc/OIDCLoginProtocolFactory.java) defines the standard mappers. The [service account documentation](https://www.keycloak.org/docs/latest/server_admin/index.html#_service_accounts) explains role assignment versus role scope mappings. Restarting with `--import-realm` does not perform these updates.

### Disposable development re-import

The following procedure destroys all users, sessions, keys, and configuration in the **keycloak** database. Use it only for a disposable development realm whose data can be discarded; it preserves the separate `govcloud` application database. Use the update procedure above for an existing persistent realm.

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

For every effective external or approver role, including temporary grants, Host also requires issuer-signed `amr` values `pwd` and `otp`. The password and OTP executions set their actual authentication references and the `oidc-amr-mapper` adds those references to access tokens. An `acr=2` claim or the MFA user attribute alone is insufficient. A legacy approver without evidence is denied and the Host attempts to set its MFA marker and revoke its old session; the next login must complete OTP. Internal roles outside the protected list retain their existing login behavior.

The identity security worker polls authenticated Admin REST `GET /admin/realms/govcloud/events` for failed logins and lockouts. It uses closed ascending time windows, durable pagination, a five-minute overlap and event-ID deduplication. Audit insertion, inbox receipt and checkpoint advancement commit together. It stores safe metadata and the original source time; passwords, tokens, usernames and arbitrary details are discarded. Keycloak event retention is 30 days, so monitor recovery failures and restore polling before that outage window. Delays longer than the overlap require an operator backfill; the application does not claim to recover events that Keycloak has deleted. The worker also retries durable session logout jobs with leases and bounded backoff. See ADR 0006 for the recovery contract.

An existing **govcloud** realm is not updated on restart (`IGNORE_EXISTING`). Apply the update procedure above, or re-import only a disposable development realm, before expecting this flow.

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

Individual-session DELETE returns HTTP 202 (`pending`) after atomically recording the request audit and `identity.single_session_revocation` job. The security worker retries only the selected session; provider/audit failure leaves durable work pending, and an already absent session completes idempotently. The completion audit and completed marker commit together. Include this technical queue in Identity backups. Profile/status/recovery and session revocation serialize their scope check with role assignments using the same account advisory lock.
