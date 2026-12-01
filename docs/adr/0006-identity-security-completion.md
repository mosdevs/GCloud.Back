# ADR 0006 — Complete the stage 5–7 identity security paths

Status: Accepted for the authorized security completion work, 2026-12-01.

## Context

P055 recorded MFA rules without enforcing them for every effective local role. P054 had no durable recovery after a remote logout failure. P063 composed temporary access only in tests. P071 did not import password failures and lockouts from Keycloak. These are completion gaps in the approved stages, rather than new product features.

## Decisions

1. Resolve effective local roles, unexpired additional grants, and the current auditor mission from the database for each authenticated request. Preserve that resolved mission in the request principal. Never derive business roles or missions from JWT claims.
2. Enforce MFA again at the API boundary for every effective external or approver role. Require the issuer-signed AMR values `pwd` and `otp`, recorded by actual successful Keycloak authentication executions. A role code, user attribute, or `acr` claim alone is insufficient evidence. A legacy account without evidence is denied immediately; the application attempts MFA enrollment and session revocation so its next login uses OTP. Domain-only role assignment remains synchronous and compatible, but cannot make a password-only token usable. Invitation activation continues to enroll MFA before issue.
3. Configure Keycloak's AMR mapper and `default.reference.value` on the password and OTP executions. An administrator must re-import/update an existing realm; the application continues to deny missing evidence until that is done.
4. Enqueue Keycloak logout work atomically with local deactivation and its audit/outbox writes. Attempt remote logout immediately, acknowledging the durable work only after success. Failure returns an explicit pending error while preserving local disable. A database-backed worker retries with bounded backoff and leases; disabled remote administration is unavailable, never a successful no-op.
5. Import Keycloak `LOGIN_ERROR` and temporary/permanent lockout events using authenticated server-side Admin REST `GET /admin/realms/{realm}/events`. There is no public callback. Use fixed, closed time windows, ascending pagination, a durable checkpoint, and a unique inbox key per realm/event ID. Import each page, its deduplication IDs, audit rows, and checkpoint in one database transaction. Retry an interrupted page without advancing the checkpoint. Replay a five-minute overlap between completed windows for delayed events; event IDs remove duplicates. Preserve original event time as a safe summary field and use local receipt time as audit-chain time, because an earlier chain day is closed. Do not ingest usernames, passwords, tokens, or arbitrary event details. The deployment must grant `view-events` and retain events longer than a polling outage; retention loss requires an operational alert/recovery, not a claim of recovered events.
6. The technical queue, inbox, and checkpoint tables belong to `identity`, are added by a new explicit migration, and contain no credentials. The existing runtime role owns none of them. Multiple hosts coordinate through database row locks and leases. Worker failures remain visible in structured outcome logs and do not roll back completed local security actions.
7. Make the imported realm self-contained: declare every referenced OIDC client scope with the Keycloak 26.8.2 standard mappers, including real `sub`/`auth_time` in `basic` and resolved role claims in `roles`. Keep `fullScopeAllowed=false` for all GovCloud clients. Allow only `manage-users` and `view-events` through the identity admin client's role scope mappings, while leaving actual service-account privilege grants explicit after import. Attach `roles` and `kc-admin-api` only to that admin client. Keycloak 26.8.2 requires both `kc-admin-api` and the Admin REST API audience; use the built-in dynamic audience mapper and retain the server's audience check. Existing realms require an explicit in-place scope/flow update and fresh tokens; startup import skips existing realms.

## Verification

Cover missing/malformed and valid MFA evidence for each protected role, ordinary internal roles, temporary elevation and mission boundaries, durable deactivation enqueue/retry, HTTP rejection/redaction, event-page deduplication and rollback, and runtime composition. Check that every referenced client scope exists, subject/authentication-time claims use real server state, and Admin REST scope/audience and role mappings remain limited to the admin client without automatic privilege grants. Real Keycloak and PostgreSQL integration tests remain required in an environment with those services; unavailable execution is reported explicitly.

## Official references

- Keycloak Admin REST API (`GET /events`, epoch-millisecond date bounds, ascending direction, pagination and EventRepresentation): https://www.keycloak.org/docs-api/26.8.2/rest-api/index.html
- Keycloak server administration, Authentication Method Reference execution references: https://www.keycloak.org/docs/latest/server_admin/index.html
- Keycloak built-in AMR protocol mapper `oidc-amr-mapper`: https://www.keycloak.org/admin-api/protocol-mappers
- Keycloak execution reference property constant `default.reference.value`: https://www.keycloak.org/docs-api/26.8.2/javadocs/constant-values.html
- Keycloak 26.8.2 Admin REST audience and `kc-admin-api` upgrade requirement: https://www.keycloak.org/docs/26.8.2/upgrading/#admin-rest-api-now-enforces-an-audience-check
- Keycloak 26.8.2 standard OIDC scopes and mappers: https://github.com/keycloak/keycloak/blob/26.8.2/services/src/main/java/org/keycloak/protocol/oidc/OIDCLoginProtocolFactory.java
- Keycloak 26.8.2 computed Admin REST audience mapper: https://github.com/keycloak/keycloak/blob/26.8.2/services/src/main/java/org/keycloak/protocol/oidc/mappers/AdminApiAudienceMapper.java
