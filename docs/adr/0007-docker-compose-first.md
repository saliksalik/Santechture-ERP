# ADR 007 · Docker Compose first

- Status: Accepted
- Date: 2026-12
- Deciders: Syed Muhammad Salik Ahmad

## Context

The system must run on-premise on a single host, be reproducible from a cold clone, and stay
deployable on any Docker host (VM or bare metal). A one-command environment is also what makes
the demo, the Playwright suites and the backup drill all run against the same topology.

## Options considered

1. **Kubernetes from day one** — correct for scale-out, absurd for one host and one developer;
   the ops surface dwarfs the application.
2. **Bare-metal installs of each component** — no reproducibility between machines.
3. **Docker Compose as the reference deployment** — one file, health checks, internal-only
   networks, `.env.example` for secrets, `scripts/up.sh` for the one-command path. **(chosen)**

## Decision

`deploy/docker-compose.yml` is the reference deployment: PostgreSQL, Redis, migrations, API,
Worker, nginx TLS edge, OpenTelemetry collector, Prometheus, Grafana, Vector and the scan-sim
profile — with health checks and an internal-only application network. Images are pinned by
digest in the release bundle. Kubernetes remains possible without application change because
the application itself is stateless behind nginx (ADR 001).

## Consequences

**What this forces in the codebase**

- `deploy/docker-compose.yml` — services with health checks; observability ports unpublished to
  the host (only reachable on the internal network).
- `deploy/docker-compose.dev-ports.yml` — dev-only overlay that publishes ports; never used in
  production instructions.
- `scripts/up.sh`, `down.sh`, `reset.sh`, `seed.sh` — one-command lifecycle.
- `.env.example` — every secret templated; `.env` is gitignored.
- Non-root container images (`Dockerfile` for `api` and `worker`); nginx terminates TLS at the
  edge (`deploy/nginx/nginx.conf`).
- Redis behind `requirepass`; PostgreSQL refuses a default password — both fail closed at
  startup when `.env` is missing.

**Positive**

- Cold-start proof: fresh clone → `scripts/up.sh` → deterministic seed → login.
- One topology for demo, tests and drills — what CI tests is what the demo runs.

**Negative**

- Single-host only; HA and DR are documented out of scope (TECH-002/TECH-016).
- Compose networking must be understood by any operator; the runbook covers the moving parts.
