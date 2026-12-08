# Managed Identity policy — CV1-010 to CV1-015

Source: ElzamatSanad.docx §7-2-11, §9-8-3/4; ADR 0014. Existing account, role, RACI and assignment identifiers are preserved. Migrations `20261207172615_ManagedAuthorizationPolicy` and `20261207173223_AssignmentPolicyVersion` are additive; duplicate assignment uniqueness is restricted to live rows so revoked assignments remain history.

| Table / column | Constraint / use |
| --- | --- |
| `identity.role_definition.owner_program_id` | Nullable UUID; null denotes a protected historical baseline role, otherwise the owning macroproject. |
| `is_active` | Boolean, existing rows migrated to true; false removes effective grants and active RACI catalog entries without deleting role codes. |
| `version` | Int64 starting at 1, optimistic concurrency for policy/display changes. |
| `identity.role_assignment.version` | Int64 starting at 1; scope edits require expected assignment ID and version and increment version. |
| `identity.authorization_policy_rule.id` | UUID primary key and normal Entity audit/history columns. |
| `role_definition_id` | Required restrictive FK to role definition. |
| `resource_type` | Integer 1–10 matching the public resource enum. |
| `action` | Integer 1–7 matching the public action enum. |
| `requires_own_result` | True only for evaluation View, enforced by DB check. |
| `(role_definition_id, resource_type, action)` | Unique among non-deleted rules. Old policies are soft deleted in the same transaction as their replacements. |
| `identity.authorization_policy_seed.version` | Primary key marking completed versioned seed; transaction/advisory lock prevents reseeding and restoration of revoked runtime policies. |

The lookup reads active role policies on each request; no policy cache or static fallback exists. Custom sensitive grants require MFA. JWT hints grant nothing. Project scope settings and classification remain separate protections. Administration requires local system-administrator permission for an explicit macroproject plus MFA. Coding verifies subproject ownership; new contract-scoped administration remains denied while the contract owner module is deferred. Legacy contract assignments remain readable for existing authorization.

The HTTP contract is `/api/v1/identity/programs/{programId}/roles` (list/create/update) and `/users/{userId}/assignments` (permanent assignment, scope edit or timed grant; delete with `temporary=true` revokes a timed grant). Scope arrays are nonempty, bounded to 100 IDs and checked against the macroproject. Role policies are limited to 70 unique resource/action cells. Existing global baseline roles are immutable through these scoped management APIs; custom roles support display rename, policy replacement and deactivation with expected version. Timed grants are rescaled by revoking then creating a replacement, not by extending an expired grant implicitly. Runtime delegation/BPMN remains deferred.

Role/policy/assignment changes append access-change audit in the same ReadCommitted transaction. Policy summaries contain stable codes, action IDs and versions; credentials and OTP/token data are never persisted. Account and role advisory locks plus optimistic versions protect concurrent administrators. No role with assignments or RACI is physically deleted by the API.

Protected capability: identity.user_account.can_read_global_audit is a boolean default false, added by migration 20261207180000_ProtectedGlobalAuditCapability. No scoped API or seed grants it; an independently approved operational bootstrap is required. Trusted lookup maps it to AuthenticatedAccount.CanReadGlobalAudit and requires MFA. Global Audit authorization additionally checks local administrator authority.
