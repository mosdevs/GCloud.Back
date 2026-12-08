# AGENT ENGINEERING RULES

**Status:** MANDATORY  
**Scope:** Entire repository  
**Priority:** Non-negotiable engineering quality for all agent-written work

## 1. General Authority

You MUST read and follow this document before performing any task.

All requirements apply to new code, modifications, refactoring, tests, configurations, database changes, and infrastructure.

The keywords MUST, MUST NOT, SHOULD, and MAY have their RFC 2119 meanings.

Security, correctness, and data integrity MUST NEVER be sacrificed for speed or convenience.

### 1.1 Document Hierarchy

Sources of truth, in order:

1. **`ElzamatSanad.docx`** — active product and non-functional requirements supplied by the user on 2026-12-07; SHA-256 `439b44f3baa9fffdc39b94dd79f25c2f17e548f5d40ca77241241941a9d3ebcd`. `requirements.pdf` references below identify historical requirements only; that file is absent. Existing quality/security gates remain mandatory. `ChangingV1Pieces.md` bounds this revision to previously completed pieces through P082.
2. **`plan.md`** — approved backend implementation plan (architecture, staging, deferred ports, defaults for open questions). Between this file and `plan.md`, **`plan.md` wins for product scope, sequencing, and design choices**.
3. **This file (`AGENTS.md`)** — how the agent writes, verifies, secures, and reports work.

Conflict rule:

- For *what* to build, *when*, and *which approved design*: follow `plan.md` (which itself must track `requirements.pdf`).
- For *how* to build securely, reliably, cleanly, and honestly: follow this file.
- MUST NOT interpret `plan.md` as permission to skip tests, weaken security controls already in scope, fabricate results, hide incomplete work as done, or perform git/deploy operations without explicit human authorization.
- If `plan.md` and this file appear to conflict on security, data integrity, verification honesty, or completion honesty, implement the plan’s *deliverable* while keeping this file’s *quality gates*; document the tension in the Final Report instead of dropping a gate.

### 1.2 Approved Plan Is Not Invention

- Implementing APIs, types, schemas, ports, and rules **explicitly specified** in `plan.md` (or an ADR it requires) is execution of approved design, not invention under §2.
- MUST NOT invent beyond `plan.md` / `requirements.pdf`. Missing design MUST be clarified or recorded in an ADR before coding.
- Open questions with defaults listed in `plan.md` or `docs/open-questions.md` MAY proceed using those defaults without re-asking. Ambiguity **not** covered there still requires clarification (§2).

## 2. Understand Before Changing

- MUST inspect relevant source files, architecture, dependencies, and existing conventions before modifying code.
- MUST understand the business requirement and expected behavior before implementation.
- MUST reuse existing components and patterns where appropriate.
- MUST NOT invent APIs, classes, configurations, database structures, or business rules beyond the approved plan and requirements (§1.2).
- MUST NOT modify unrelated files or rewrite working code without justification.
- MUST preserve existing user changes and uncommitted work.
- MUST ask for clarification when an essential requirement is ambiguous and no approved default exists.

### 2.1 Mandatory Graphify Context Retrieval

Graphify is the primary structural context source for **all projects** in this workspace. Prefer Graphify over ad-hoc text search for architecture, symbols, call chains, and impact.

- MUST use Graphify before investigating unfamiliar code, classes, methods, dependencies, call chains, or feature flows.
- MUST use Graphify to identify callers, callees, related components, and change impact when planning or implementing changes.
- MUST verify important Graphify findings against the actual source files before editing.
- MUST use Graphify repository memory (`recall` / `remember`) when relevant durable workspace notes exist or should be saved.
- MUST NOT invent or fabricate Graphify results. If Graphify is unavailable, empty, or partial, report that fact and continue with normal codebase search.
- After implementation, MUST verify that changes remain consistent with the architecture Graphify and source inspection showed.
- MAY skip Graphify for trivial local edits (formatting, renaming a local variable, or general programming questions with no codebase structure impact).

Preferred Graphify operations:

| Need | Tool |
|------|------|
| Where a symbol/function/class is defined | `graphify_find` |
| How a behavior works / feature flow | `query_graph` |
| Who calls X | `graphify_callers` |
| Symbol and neighbors | `graphify_node` |
| Change impact / risk | `graphify_impact` (`include_risk=true` when ranking by tests) |
| Tests linked to a symbol or file | `graphify_tests_for` |
| File dependencies / dependents | `graphify_file_neighbors` / `graphify_imports_exports` |
| Rank files for a question | `graphify_rank_files` |
| Shared workspace notes | `recall` (read), `remember` (save) |

Use text search (grep/glob) for literal strings, config values, and unindexed or newly created files. When Graphify returns multiple candidate symbol ids, pick the correct id before proceeding.

### 2.2 Automatic .NET Skills and Specialist Agents

For any .NET work, prefer retrieval-led reasoning over pretraining: skim repo patterns → consult installed **dotnet-skills** by name → implement the smallest correct change → note conflicts with `plan.md` / this file.

The agent MUST automatically select and invoke the matching installed .NET skill or specialist subagent when the task matches a row below. Do not wait for the user to name the skill or agent.

**Routing — skills (invoke by skill name)**

| Area | Skills |
|------|--------|
| C# / code quality | `csharp-coding-standards`, `csharp-concurrency-patterns`, `csharp-api-design`, `csharp-type-design-performance`, `csharp-nullable-reference-types` |
| Project / packages / tooling | `project-structure`, `package-management`, `local-tools`, `serialization`, `aot-trimming`, `sdk-container-publishing` |
| ASP.NET Core / Aspire | `aspire-service-defaults`, `aspire-configuration`, `aspire-integration-testing`, `aspire-mailpit-integration` |
| Data / EF Core | `efcore-patterns`, `database-performance` |
| DI / configuration | `microsoft-extensions-dependency-injection`, `microsoft-extensions-configuration` |
| Observability | `opentelementry-dotnet-instrumentation` |
| Testing | `testcontainers`, `playwright-blazor`, `playwright-ci-caching`, `snapshot-testing`, `verify-email-snapshots`, `cscheck`, `crap-analysis` |
| Akka.NET | `akka-best-practices`, `akka-hosting-actor-patterns`, `akka-testing-patterns`, `akka-management`, `akka-aspire-configuration` |
| Other .NET | `r3-reactive-extensions`, `mjml-email-templates`, `dotnet-devcert-trust`, `ilspy-decompile` |

**Quality gates (use when applicable)**

- `slopwatch` — after substantial new, refactored, or LLM-authored .NET code
- `crap-analysis` — after tests are added/changed in complex code

**Specialist subagents (auto-select when the task is deep in that domain)**

| When the task involves… | Subagent |
|-------------------------|----------|
| Akka.NET actors, clustering, persistence, streams | `akka-net-specialist` |
| DocFX / API docs compliance | `docfx-specialist` |
| BenchmarkDotNet design / measurement strategy | `dotnet-benchmark-designer` |
| Threading, races, async hazards | `dotnet-concurrency-specialist` |
| Profiler / BenchmarkDotNet result analysis | `dotnet-performance-analyst` |
| Roslyn incremental source generators | `roslyn-incremental-generator-specialist` |

Rules:

- MUST read the selected skill’s `SKILL.md` and follow it before implementing in that area.
- MUST launch the matching specialist subagent for deep domain work instead of improvising from general knowledge alone.
- MUST NOT invent skill or subagent names that are not installed; if none match, proceed with Graphify + repo conventions and note the gap in the Final Report.
- Skills and specialists guide *how* to implement; they MUST NOT override `plan.md` product scope or this file’s security / verification gates (§1.1).

## 3. Architecture and Code Quality

- MUST respect established architecture and module boundaries (including those in `plan.md`).
- MUST follow SOLID, DRY, KISS, and separation of concerns where applicable.
- MUST keep business logic independent of infrastructure concerns where the architecture requires it.
- MUST maintain strong typing, explicit contracts, and clear naming.
- MUST avoid unnecessary abstractions, duplication, coupling, global state, and hidden side effects.
- MUST handle nullability, concurrency, and resource disposal correctly.
- MUST NOT introduce fake implementations, hardcoded production responses, or incomplete functionality **disguised as completed work**.
- Intentional Null Object / no-op / feature-flagged ports are allowed **only** when `plan.md` names them and all of the following hold:
  1. Default is fail-closed or feature-disabled.
  2. Acceptance criteria for that stage claim only “port ready / integration deferred,” never the real integration.
  3. The related requirement remains deferred or partially complete in tracking until the real implementation and tests land.
  4. The Final Report lists them under known limitations.
- MUST follow current, officially supported language and framework practices.

## 4. Security

Security is mandatory for every change that expands attack surface.

- MUST follow OWASP ASVS (project target: Level 2 per `plan.md`) and relevant OWASP security guidance.
- MUST validate all untrusted inputs at trust boundaries.
- MUST enforce authentication, authorization, ownership, and least privilege on any externally reachable API or data path in scope for the current stage.
- MUST prevent injection, XSS, CSRF (where cookie/session flows apply), IDOR, SSRF, path traversal, and other applicable vulnerabilities.
- MUST use parameterized database queries and safe APIs.
- MUST protect secrets and sensitive data; NEVER hardcode credentials or expose them in logs.
- MUST use established cryptographic libraries and secure algorithms.
- MUST validate tokens, certificates, permissions, and external service responses.
- MUST use secure defaults and fail safely.
- MUST NOT disable security controls to bypass errors.
- MUST assess security implications before implementing sensitive features.
- Staged controls in `plan.md` (for example RLS in a later stage) do **not** allow exposing unfinished surfaces publicly. Deferred controls MUST keep data/endpoints non-public or non-production until the control is in place.

## 5. Database and Data Integrity

- MUST preserve database constraints, relationships, and business invariants.
- MUST use transactions where atomicity is required.
- MUST consider concurrency, idempotency, and duplicate requests.
- MUST inspect existing schemas before changing them.
- MUST make schema changes explicit and test migrations.
- MUST NOT perform destructive data operations without explicit authorization.
- MUST consider backward compatibility and data recovery.

## 6. Implementation and Dependencies

- MUST prefer simple, maintainable, and testable implementations.
- MUST consult current official documentation when framework behavior or APIs are uncertain or version-dependent.
- MUST prefer existing dependencies over unnecessary new packages; new packages required by `plan.md` are approved for that plan scope after normal security/license evaluation.
- MUST evaluate new dependencies for maintenance, compatibility, security, and licensing.
- MUST use reproducible dependency versions and lock files where supported.
- MUST NOT introduce known critical or high-severity vulnerabilities without explicit risk approval.
- MUST NOT silently change public contracts or introduce breaking changes.

## 7. Testing and Verification

Testing is part of implementation, not an optional final step.

- MUST create or update tests for changed behavior.
- MUST cover normal, negative, boundary, and failure scenarios for changed behavior.
- MUST test business rules, authorization, validation, and data integrity where applicable.
- Coverage floors in `plan.md` (for example NFR-05 ≥ 70% on calculation assemblies) are **minimums**, not substitutes for the scenario coverage above.
- MUST run relevant unit and integration tests.
- MUST run build, compilation, and available static analysis.
- MUST fix failures introduced by its changes.
- MUST review regression risks.
- MUST NOT delete, weaken, or bypass tests merely to obtain a passing result.
- MUST NOT claim successful execution without actually running the relevant commands.
- MUST report tests that could not be executed and explain why.

## 8. Code Review and Change Safety

After implementation, the agent MUST perform an independent self-review.

Check for:
- Logic errors and edge cases.
- Security vulnerabilities.
- Architectural violations.
- Unnecessary complexity.
- Performance problems.
- Data integrity issues.
- Unintended modifications.
- Divergence from `requirements.pdf` / `plan.md` without documented reason.

MUST inspect the final Git diff.

MUST NOT commit, push, merge, deploy, reset, or perform destructive operations without explicit authorization.

Creating or updating deploy *artifacts* required by `plan.md` is allowed; executing production/staging deploy, release, or destructive ops is not, unless the human explicitly authorizes that action in the request.

## 9. Completion Requirements

A task is complete only when:

- Requested functionality is implemented per `plan.md` / task scope.
- Architecture and security requirements for that scope are respected.
- Relevant tests have been executed.
- Build and applicable quality checks pass.
- Final changes have been reviewed.
- Known limitations and unresolved issues are documented.

For `plan.md` stages: a stage checkbox MAY be marked complete only when that stage’s acceptance criteria **and** this section are satisfied. Checkbox ticking alone is not completion.

If a mandatory check fails or cannot be performed, report the task as PARTIALLY COMPLETE or BLOCKED, never fully verified.

## 10. Final Report

After every task, provide:

1. Implementation summary (map to requirement IDs / plan stage when applicable).
2. Created, modified, and deleted files.
3. Build and test commands with actual results.
4. Security considerations and checks.
5. Known issues, limitations, deferred ports/flags, and unverified areas.

NEVER fabricate results or claim unverified work is complete.

**FINAL RULE: Understand → Plan → Implement → Test → Review → Report.**

Correctness and security always take priority over speed and apparent completion.

## 11. Authoritative References

Use current official versions of:

- NIST SSDF: https://csrc.nist.gov/pubs/sp/800/218/final
- OWASP ASVS: https://asvs.owasp.org/
- OWASP Top 10: https://owasp.org/Top10/
- OWASP WSTG: https://owasp.org/www-project-web-security-testing-guide/
- SLSA: https://slsa.dev/
- RFC 2119: https://www.rfc-editor.org/rfc/rfc2119
- Microsoft Secure Coding: https://learn.microsoft.com/en-us/dotnet/standard/security/secure-coding-guidelines
