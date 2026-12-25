# Santechture ERP · Open-Source Inventory (v1.0.0)

Third-party software shipped or depended upon, with licence families. Full machine-readable
SBOM is produced by Syft in CI (`ci.yml` security job). Central package management
(`Directory.Packages.props`, `web/package.json`) pins every direct dependency.

## Runtime · backend (.NET 10)

| Package | Version | Licence | Purpose |
|---|---|---|---|
| Microsoft.EntityFrameworkCore(.Relational/.Design) | 10.0.16 | MIT | Data access |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.4 | PostgreSQL | PostgreSQL provider |
| EFCore.NamingConventions | 10.0.1 | Apache-2.0 | snake_case mapping |
| Microsoft.Extensions.Hosting | 10.0.16 | MIT | Worker host |
| Serilog.AspNetCore | 10.0.0 | Apache-2.0 | Structured JSON logging |
| StackExchange.Redis | 3.5.15 | MIT | Redis client |
| Microsoft.AspNetCore.OpenApi / Scalar.AspNetCore | 10.0.16 / 3.6.0 | MIT | API docs (admin-gated) |
| AspNetCore.HealthChecks.NpgSql / .Redis | 9.0.0 | Apache-2.0 | Health checks |
| OpenTelemetry.* (Hosting, AspNetCore, Http, Runtime, EF Core, OTLP, Prometheus exporters) | 1.22.0 | Apache-2.0 | Tracing/metrics |
| Konscious.Security.Cryptography.Argon2 | 1.3.1 | MIT | Argon2id hashing |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.16 | MIT | RS256 validation |
| Microsoft.Bcl.Cryptography | 10.0.16 | MIT | AES-256-GCM field encryption |
| Otp.NET | 1.4.1 | MIT | TOTP MFA |

## Test-only (not shipped)

| Package | Version | Licence |
|---|---|---|
| Microsoft.NET.Test.Sdk / Microsoft.AspNetCore.Mvc.Testing | 18.13.0 / 10.0.16 | MIT |
| xunit / xunit.runner.visualstudio | 2.9.3 / 3.1.5 | Apache-2.0 |
| AwesomeAssertions | 9.6.0 | Apache-2.0 |
| coverlet.collector | 10.1.1 | MIT |
| Testcontainers.PostgreSql / .Redis | 4.17.0 | MIT |

## Frontend (runtime)

| Package | Version | Licence | Purpose |
|---|---|---|---|
| react / react-dom | 19.3.1 | MIT | UI |
| react-router | 7.18.8 | MIT | Routing |
| @tanstack/react-query | 5.108.8 | MIT | Server state |
| openapi-fetch | 0.17.0 | MIT | Typed API client |
| qrcode.react | 4.2.0 | ISC | QR labels |
| lucide-react | 1.94.0 | ISC | Icons |

## Frontend (build/dev only)

| Package | Version | Licence |
|---|---|---|
| vite | 6.x | MIT |
| typescript | 5.x | Apache-2.0 |
| tailwindcss / @tailwindcss/vite | 4.x | MIT |
| @vitejs/plugin-react | 4.7.0 | MIT |
| openapi-typescript | 7.13.0 | MIT |
| @playwright/test | 1.66.1 | Apache-2.0 |
| @types/* | — | MIT |

## Infrastructure images (runtime)

| Image | Purpose | Notes |
|---|---|---|
| postgres:16 (pinned) | OLTP store | custom format dumps; immutability triggers in app |
| redis:7 (pinned) | Session/cache | `requirepass` enforced |
| nginx (pinned) | TLS edge, static SPA | hardened headers in `deploy/nginx/nginx.conf` |
| otel/opentelemetry-collector-contrib, prom/prometheus, grafana/grafana, timberio/vector | Observability | internal-only network |
| python (scan-sim profile) | Device simulator | dev/demo only |

All application images are pinned by digest in the release bundle (`release/v1.0.0/`); Trivy
scans them in CI and the pipeline fails on unmitigated HIGH/CRITICAL findings. No GPL/AGPL
components are linked; all runtime licences above are permissive (MIT / Apache-2.0 / ISC /
PostgreSQL). Licence ownership transfer remains a contractual artefact (TECH-058 Out).
