# Identity security recovery data dictionary

Scope: P054, P055, P063, P071; ADR 0006. Migration: `20261201090000_AddIdentitySecurityRecovery`.
These technical tables are not domain records. They contain no passwords, tokens, client secrets, OTP secrets, usernames, or arbitrary Keycloak event details. UTC timestamps use PostgreSQL `timestamptz`. The runtime application does not own the tables.

| Table / column | Type and constraints | Consumer / purpose |
| --- | --- | --- |
| `identity.keycloak_revocation.user_account_id` | `uuid`, PK, restrictive FK to `identity.user_account.id` | Durable logout for a locally disabled account; inserted in the same transaction as disable and audit. |
| `subject` | `varchar(128)`, required, nonempty | Opaque Keycloak subject used only by the authenticated logout adapter. |
| `attempt_count` | `integer`, required, nonnegative | Attempt counter and lease fencing token; bounded at 1,000,000. |
| `next_attempt_at` | `timestamptz`, required | Retry due time or current five-minute lease expiration. Partial index selects unfinished due work. |
| `completed_at` | `timestamptz`, optional | Set only after successful remote logout; null means recovery is pending. |
| `identity.keycloak_event_checkpoint.realm` | `varchar(128)`, PK | Separates checkpoints by configured Keycloak realm. |
| `from_ms` | `bigint`, required, nonnegative | Inclusive epoch-millisecond lower bound; initial zero imports retained history. Completed windows replay five minutes for delayed events. |
| `to_ms` | `bigint`, optional, at least `from_ms` | Fixed inclusive upper bound of an in-progress window, thirty seconds behind receipt time; null requests the next window. |
| `page_offset` | `integer`, required, nonnegative | Pagination resume offset inside that fixed window. Row lock and expected cursor prevent concurrent advancement. |
| `identity.keycloak_event_inbox.realm` | `varchar(128)`, composite PK | Source realm component of the idempotency key. |
| `event_id` | `uuid`, composite PK | Keycloak source event identity. Overlap and interrupted-page retries do not duplicate audit events. |
| `received_at` | `timestamptz`, required | Local successful receipt time. The inbox row, associated audit row and checkpoint advance commit atomically. |

Audit source time is retained separately in the safe `source_occurred_at` summary field. The audit event's own time is receipt time so delayed authentication events cannot reopen a closed hash-chain day. Audit summary retains only source event ID/type/time and a normalized IP address. Local account ID is resolved from the opaque subject when available.

The worker needs Keycloak `view-events` and `manage-users` service-account roles. Disabled/unavailable remote administration leaves jobs pending and emits an operational warning. Operators must monitor polling failures, perform any required backfill beyond the five-minute overlap, and restore service before Keycloak's thirty-day source retention expires; deleted source events cannot be reconstructed by this feature. Inbox IDs remain retained with their audit records to preserve replay idempotency.
