# ADR 004 · Transactional outbox for side effects

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

Workflow transitions and other business events need side effects (notifications, future
integration events) that must not be lost when the business transaction commits, and must not
fire if it rolls back. Doing them inline would couple the transaction to external systems and
risk partial side effects.

## Options considered

1. **Inline side effects in the same transaction** — coupling to external systems inside the
   commit path; a slow consumer stalls every business operation.
2. **Fire-and-forget after commit** — crashes between commit and send lose events.
3. **Transactional outbox** — the event row is written in the same transaction as the business
   change; a worker polls, retries with backoff and dead-letters after N attempts. **(chosen)**

## Decision

Use the transactional outbox pattern. `OutboxDispatcher.Enqueue()` writes an
`audit.outbox_messages` row inside the business transaction. The `Worker` process polls on a
5-second loop, indexed by `next_attempt_at`, and applies a retry schedule with a failed/dead
state after 5 attempts.

**Honest current state (v1.0):** the enqueue and retry machinery are real and every workflow
transition enqueues an event, but the dispatcher's delivery step is a deliberate no-op — no
notification or integration bus is attached yet. "processed" means "delivery attempted", not
"delivered". Attaching a real consumer is a Phase 7/v1.1 item; the contract that matters
(transactional durability of the event) is already proven.

## Consequences

**What this forces in the codebase**

- `src/Modules/Audit/OutboxDispatcher.cs` — `Enqueue()` in the ambient transaction; `DispatchAsync()`
  with retry (`next_attempt_at` backoff) and dead-letter state after 5 attempts.
- `src/Worker/ScheduledWorker.cs` — `outbox` run loop, 5-second interval.
- `audit.outbox_messages` — statuses `pending` / `processed` / `failed`; index
  `ix_outbox_messages_pending` on `(status, next_attempt_at)`.
- Every workflow transition (`workflow.instance.submitted`, `approved`, `rejected`, `returned`,
  `task.approved`, `task.delegated`, …) enqueues an event through the same helper.
- `OutboxLagGrowing` Prometheus alert rule guards the backlog.

**Positive**

- Event durability is transactional — no lost or phantom side effects.
- The business path never blocks on a downstream consumer.

**Negative**

- At-least-once semantics: consumers must be idempotent (idempotency keys already standard on
  device endpoints).
- Poll loop adds a Worker process to operate; acceptable for single-host scale.
