#!/usr/bin/env bash
set -euo pipefail
export MSYS_NO_PATHCONV=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

COMPOSE_FILE="deploy/docker-compose.yml"
PG=(docker compose -f "$COMPOSE_FILE" exec -T postgres)
BACKUP_KEEP="${BACKUP_KEEP:-7}"
if ! [[ "$BACKUP_KEEP" =~ ^[0-9]+$ ]] || [ "$BACKUP_KEEP" -lt 1 ]; then
  echo "BACKUP_KEEP must be a positive integer." >&2
  exit 1
fi
STAMP="$(date -u +%Y%m%dT%H%M%SZ)"
NAME="santechture-$STAMP.dump"

echo "Backing up database 'santechture' to /backups/$NAME inside the postgres volume..."

"${PG[@]}" sh -c \
  "mkdir -p /backups && pg_dump -U santechture -d santechture --format=custom --no-owner --no-privileges -f /backups/$NAME"

SIZE="$("${PG[@]}" sh -c "wc -c < /backups/$NAME" | tr -d ' \r\n')"
TOC="$("${PG[@]}" sh -c "pg_restore --list /backups/$NAME | wc -l" | tr -d ' \r\n')"

if [ "${SIZE:-0}" -lt 1024 ]; then
  echo "Backup file is unexpectedly small ($SIZE bytes) — removing it." >&2
  "${PG[@]}" rm -f "/backups/$NAME"
  exit 1
fi

echo "Backup complete: /backups/$NAME ($SIZE bytes, $TOC TOC entries)"

"${PG[@]}" sh -c \
  "ls -1t /backups/santechture-*.dump 2>/dev/null | tail -n +$((BACKUP_KEEP + 1)) | while read -r old; do rm -f \"\$old\"; echo \"Rotated out \$old\"; done"

echo "Retention: keeping the newest $BACKUP_KEEP backup(s) in the /backups volume."
