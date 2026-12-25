#!/usr/bin/env bash
set -euo pipefail
export MSYS_NO_PATHCONV=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

COMPOSE_FILE="deploy/docker-compose.yml"
COMPOSE_ARGS=(-f "$COMPOSE_FILE")

# Generate deploy/.env with random local secrets when missing (never commit it; it is gitignored).
if [ ! -f deploy/.env ]; then
  cat > deploy/.env <<EOF
POSTGRES_PASSWORD=$(openssl rand -hex 16)
REDIS_PASSWORD=$(openssl rand -hex 16)
GRAFANA_ADMIN_USER=admin
GRAFANA_ADMIN_PASSWORD=$(openssl rand -hex 16)
EXPOSE_DEV_PORTS=0
EOF
  echo "Generated deploy/.env with random local passwords."
fi

# Load deploy/.env so opt-ins like EXPOSE_DEV_PORTS take effect.
set -a
# shellcheck disable=SC1091
. deploy/.env
set +a

# Opt-in host port publishes for direct-run local development (databases, Prometheus, Grafana, OTLP).
if [ "${EXPOSE_DEV_PORTS:-0}" = "1" ]; then
  COMPOSE_ARGS+=(-f "deploy/docker-compose.dev-ports.yml")
fi

if [ ! -f deploy/nginx/certs/server.crt ]; then
  mkdir -p deploy/nginx/certs
  openssl req -x509 -nodes -newkey rsa:2048 -days 365 \
    -keyout deploy/nginx/certs/server.key \
    -out deploy/nginx/certs/server.crt \
    -subj "/CN=localhost" \
    -addext "subjectAltName=DNS:localhost,IP:127.0.0.1"
fi

if [ ! -f deploy/jwt/signing.pem ]; then
  mkdir -p deploy/jwt
  openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out deploy/jwt/signing.pem
fi

if [ ! -f deploy/secrets/encryption.key ]; then
  mkdir -p deploy/secrets
  openssl rand -hex 32 > deploy/secrets/encryption.key
fi

docker compose "${COMPOSE_ARGS[@]}" up -d --build --wait
# The demo seeder is explicitly opted in for this stack (Seeding:AllowSeed gates it in real deployments).
docker compose "${COMPOSE_ARGS[@]}" exec -T -e Seeding__AllowSeed=true api dotnet Santechture.Api.dll seed --profile demo

echo "Santechture ERP is up:  https://localhost"
echo "API reference:          https://localhost/scalar"
echo "Demo admin:             admin@santechture.local / Santechture#Admin2026"
if [ "${EXPOSE_DEV_PORTS:-0}" = "1" ]; then
  echo "Dev tools exposed:      PostgreSQL 5432, Redis 6379, Prometheus 9090, Grafana 3000, OTLP 4317/4318"
fi
