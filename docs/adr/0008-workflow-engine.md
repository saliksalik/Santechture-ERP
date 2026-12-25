# ADR 008 · Generic workflow engine

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

Maker-checker approvals recur everywhere: purchase requisitions, vendor invoices, payments,
trace overrides, CAPA actions. Hard-coding each approval flow would mean N bespoke state
machines with N sets of bugs. The guide's control spine requires one engine with segregation
of duties resolved per step.

## Options considered

1. **Per-module approval flags** — quick, but every new flow re-implements transitions,
   permissions and audit; SoD can be bypassed inconsistently.
2. **BPMN engine** — powerful, heavyweight for the vertical slice; drags in a designer and a
   deployment story this project does not need.
3. **Generic workflow engine in the database** — versioned JSON definitions with sequential and
   conditional steps; instances and tasks resolved against the RBAC permission catalogue;
   escalation, delegation and reminders as Worker jobs; outbox events on every transition.
   **(chosen)**

## Decision

A `workflow` schema holds definitions, steps, instances and tasks. Each step names the
permission required to approve it; the engine resolves the assignee against IAM, which is also
where duty-conflict pairs live (`DUTY_CONFLICT` rejection at assignment). Amount-based routing
(e.g. PR thresholds) and conditional steps are part of the definition language. Every
transition emits an outbox event. PR, invoice, payment, trace override and CAPA approvals all
run on this engine — none of them own their own state machine.

The engine reuses an ambient transaction when one exists (it never opens a nested transaction),
which is what makes "submit + first transition + audit + outbox" one atomic unit.

## Consequences

**What this forces in the codebase**

- `src/Modules/Workflow` — definitions, instances, tasks, `SubmitAsync`/`ActAsync` with
  ambient-transaction handling.
- `workflow` schema tables and EF Core mappings in `src/Shared/Migrations`.
- Permission-name-per-step resolution against the IAM catalogue; maker/checker SoD enforced at
  both role assignment and task assignment.
- Outbox events on every transition (ADR 004).
- Escalation, delegation and reminders as Worker jobs.
- `WorkflowTests` integration suite; approvals exercised end-to-end in Playwright
  (`approvals.spec.ts`).

**Positive**

- One audited, tested state machine instead of five.
- New approval flows are data (a definition), not code.

**Negative**

- The definition language is intentionally small — exotic orchestration stays out of scope.
- Versioning discipline required: changing a definition in flight is versioned, not edited.
