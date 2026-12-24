#!/usr/bin/env bash
set -euo pipefail
export MSYS_NO_PATHCONV=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

COMPOSE_FILE="deploy/docker-compose.yml"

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

docker compose -f "$COMPOSE_FILE" up -d --build --wait
docker compose -f "$COMPOSE_FILE" exec -T api dotnet Santechture.Api.dll seed --profile demo

echo "Santechture ERP is up:  https://localhost"
echo "API reference:          https://localhost/scalar"
echo "Demo admin:             admin@santechture.local / Santechture#Admin2026"
