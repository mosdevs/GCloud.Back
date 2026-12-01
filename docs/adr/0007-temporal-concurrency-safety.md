# ADR 0007 — Temporal reads and concurrent publication safety

- **Status:** Accepted for the stage 4/7 verification remediation
- **Date:** 2026-12-01
- **References:** ADR 0003; plan stages 3, 4 and 7; DB-03, DB-04, RPT-05, SEC-04; review F05, F06 and R01

## Context

Historical reports must reproduce the rows visible at the requested instant even after a later soft deletion. The current soft-delete filter removes those rows before the temporal predicate runs. Publication of two correction drafts from separate contexts can also close the same predecessor twice because the database does not detect a stale `RecordedTo` value. Finally, a caller-supplied repeatable-read transaction can retain an old audit-chain snapshot after waiting for the chain lock.

## Decision

`AsOf(T)` selectively disables only the named `SoftDelete` filter and adds `DeletedAt IS NULL OR T < DeletedAt` to the existing half-open recorded-time and business-time predicates. A deletion takes effect exactly at `DeletedAt`. Other named filters, explicit caller predicates and database RLS remain in force. `IncludeDeleted()` remains the explicit auditor query for present stored rows; composing it with `AsOf` still applies historical deletion semantics.

EF conventions mark the existing nullable `RecordedTo` property as a concurrency token. Correcting a predecessor therefore updates it only while its stored token still matches the value loaded by that context. Saving the predecessor and successor must occur in one `SaveChanges` transaction. Callers must handle `DbUpdateConcurrencyException` by discarding/reloading their stale unit of work; they must not blindly retry publication. A filtered unique index on `SupersedesId` for rows with non-null `RecordedAt` additionally permits at most one published successor, including soft-deleted successors. Multiple unpublished drafts remain permitted. Existing applied migrations stay unchanged; the Lab example receives a new migration. Deployment must investigate existing duplicate published successors rather than deleting or rewriting history to make the index succeed.

Audit append accepts caller transactions only at `ReadCommitted`. The guard runs before partition creation, advisory locking or any audit command; it throws without committing, rolling back or changing the caller's transaction. Independent append explicitly starts `ReadCommitted`, including when the connection's server default differs. A new statement after the chain lock then sees the latest committed tip. Supporting stronger caller isolation later requires a separately verified algorithm.

Working-calendar operations advance civil Persian dates with BCL `PersianCalendar` arithmetic, rather than adding 24 hours to UTC instants. A date carries no time zone; historical clock changes must not repeat or skip calendar dates. Counting the final supported BCL date must not attempt to advance beyond it.

## Consequences and verification

Regression tests cover deletion boundaries, recorded/business-time exclusions, preservation of other named filters, stale contexts and duplicate successors, permitted correction drafts, rejected caller isolation and existing read-committed append/rollback behavior. Calendar tests cover both historical seasonal transitions, holidays/rest days and date-range boundaries. These changes add no endpoint, permission or dependency. PostgreSQL integration tests remain mandatory; a build or query-shape assertion alone is not evidence that database concurrency passed.
