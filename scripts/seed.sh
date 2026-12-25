#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# The demo seeder is explicitly opted in for this stack (Seeding:AllowSeed gates it in real deployments).
docker compose -f "$ROOT/deploy/docker-compose.yml" exec -T -e Seeding__AllowSeed=true api dotnet Santechture.Api.dll seed --profile demo
