# ADR 0010 — OBS and mandatory WBS responsibility (P081)

Accepted for FR-STR-02, 2026-12-02.

OBS is shared organizational configuration in Coding, like WBS level definitions. It contains only unit code, title, parent and active state; no people, contacts or classified project data. Read authorization reuses the WBS configuration catalog policy; writes require UsersAndConfiguration/Register under an effective program scope. WBS responsibility remains subject to the existing PlanProgress authorization and PostgreSQL RLS. Selecting a unit never grants access to its WBS nodes.

Unit IDs and parents are immutable. Creation attaches to an existing active parent; title and active state can change. The existing configurable depth/child limits apply. Deleting or deactivating a unit referenced by a live child or WBS node is rejected, including RLS-hidden nodes. Configuration mutations serialize with a transaction advisory lock. Database triggers coordinate reference writes and unit retirement using row locks at READ COMMITTED, check parent existence/state, and reject parent changes and snapshot isolation writes. A narrowly scoped SECURITY DEFINER existence guard has a fixed pg_catalog search_path, qualified names and no data output.

Every WBS create/update request must supply a nonempty ResponsibleUnitId. Domain validation, a foreign key, NOT NULL and an active-unit reference guard enforce the link. Assignment changes use the existing scoped WBS update and atomic audit transaction. This intentionally tightens the pre-release HTTP contract: old clients must send the new field. No inherited or placeholder responsibility is inferred.

Upgrade is explicit and preserves existing rows. The first migration adds OBS and a nullable responsibility column. The second refuses to enforce NOT NULL while any stored WBS row lacks a real unit. Operators upgrading nonempty databases must stop at the first migration, supply reviewed real organizational units and a per-node mapping (including archived rows), then apply the second migration before starting the new host. Automatic startup must fail safely on unmapped data. No migration or backfill is executed against an existing environment in this task. New empty databases need no backfill. There is no production seed organization.

P082 RACI, WBS moves/code history and structure snapshots remain outside this change. Tests must cover authorization, real PostgreSQL migrations, missing/inactive references, hidden dependents, both retirement/reference races, rollback on audit failure, required HTTP fields and normal CRUD/assignment.
