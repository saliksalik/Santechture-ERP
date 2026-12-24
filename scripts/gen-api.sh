#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

dotnet build src/Api/Santechture.Api.csproj -c Release --nologo -v quiet
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Api -c Release --no-build -- openapi "$ROOT/artifacts/openapi.json" >/dev/null

cd web
pnpm exec openapi-typescript ../artifacts/openapi.json -o src/lib/api/schema.d.ts
