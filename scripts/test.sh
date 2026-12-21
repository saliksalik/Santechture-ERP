#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

dotnet test src/Santechture.sln -c Release --nologo

(cd web && pnpm typecheck && pnpm build)
