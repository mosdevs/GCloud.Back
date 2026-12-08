---
type: "query"
date: "2026-12-02T05:16:16.243446+00:00"
question: "P081 final local verification and next authorized action"
contributor: "graphify"
outcome: "corrected"
correction: "Initial Host74/74 test counters had cleanup failure and exit1; only final full Host79/79 exit0 closes verification. Earlier intermediate memory said final checks pending."
source_nodes: ["WbsNodeService", "EfCodingStore", "OutboxFixture"]
---

# Q: P081 final local verification and next authorized action

## Answer

2026-12-02: P081 FR-STR-02 OBS and mandatory WBS ResponsibleUnitId implemented. Final separate suites: Host full including HTTPS Keycloak79/79 exit0, Persistence63/63, Coding19/19, Architecture23/23, SharedKernel136/136. Build warnaserror and final formatter passed. EfCodingStore clears tracker after rollback. Test-only CoordinatedTestHost coalesces entrypoint/factory shutdown; ConfigureAwait(false) context regression passed and independent P2 closed. No new commit/push/deploy or existing realm/DB change. P080/P081 checkboxes await authorized push of new supporting fixes. Legacy rows need reviewed explicit unit mapping before NOT NULL. Read docs/reviews/2026-12-02-p081.md and ResumeFromHere.md. P082 remains out of scope.

## Outcome

- Signal: corrected
- Correction: Initial Host74/74 test counters had cleanup failure and exit1; only final full Host79/79 exit0 closes verification. Earlier intermediate memory said final checks pending.

## Source Nodes

- WbsNodeService
- EfCodingStore
- OutboxFixture