#!/usr/bin/env bash
set -euo pipefail
export MSYS_NO_PATHCONV=1

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

COMPOSE_FILE="deploy/docker-compose.yml"
PG=(docker compose -f "$COMPOSE_FILE" exec -T postgres)
SCRATCH_DB="${SCRATCH_DB:-santechture_restore_drill}"

psql_db() {
  local database="$1"
  shift
  "${PG[@]}" psql -U santechture -d "$database" -v ON_ERROR_STOP=1 -qAt "$@"
}

drop_scratch() {
  psql_db postgres -c "DROP DATABASE IF EXISTS \"$SCRATCH_DB\" WITH (FORCE);" >/dev/null 2>&1 || true
}

trap drop_scratch EXIT

NAME="${1:-}"
if [ -z "$NAME" ]; then
  NAME="$("${PG[@]}" sh -c 'ls -1t /backups/santechture-*.dump 2>/dev/null | head -n 1' | tr -d '\r\n')"
fi
NAME="${NAME##*/}"
if [ -z "$NAME" ]; then
  echo "No backup found. Run scripts/backup.sh first." >&2
  exit 1
fi

now_ms() {
  date +%s%3N 2>/dev/null || echo $(( $(date +%s) * 1000 ))
}

VERIFY_SQL="SELECT json_build_object(
  'migrations', (SELECT count(*) FROM \"__EFMigrationsHistory\"),
  'users', (SELECT count(*) FROM iam.users),
  'journals', (SELECT count(*) FROM finance.journals),
  'journal_lines', (SELECT count(*) FROM finance.journal_lines),
  'stock_entries', (SELECT count(*) FROM inventory.stock_ledger_entries),
  'purchase_orders', (SELECT count(*) FROM procurement.purchase_orders),
  'production_orders', (SELECT count(*) FROM production.production_orders),
  'inspections', (SELECT count(*) FROM quality.inspections),
  'trace_units', (SELECT count(*) FROM trace.trace_units),
  'sales_orders', (SELECT count(*) FROM sales.sales_orders),
  'fixed_assets', (SELECT count(*) FROM assets.fixed_assets),
  'snapshots', (SELECT count(*) FROM reporting.snapshots)
)::text;"

BALANCE_SQL="SELECT (COALESCE(SUM(debit), 0) - COALESCE(SUM(credit), 0))::text FROM finance.journal_lines;"

echo "Restore drill using /backups/$NAME -> scratch database '$SCRATCH_DB'"

drop_scratch
psql_db postgres -c "CREATE DATABASE \"$SCRATCH_DB\";"

START="$(now_ms)"
"${PG[@]}" pg_restore -U santechture -d "$SCRATCH_DB" --no-owner --no-privileges --exit-on-error "/backups/$NAME"
END="$(now_ms)"
RESTORE_MS=$((END - START))

LIVE="$(psql_db santechture -c "$VERIFY_SQL" | tr -d '\r\n')"
RESTORED="$(psql_db "$SCRATCH_DB" -c "$VERIFY_SQL" | tr -d '\r\n')"
BALANCE="$(psql_db "$SCRATCH_DB" -c "$BALANCE_SQL" | tr -d '\r\n')"

echo "Restored row counts: $RESTORED"
echo "Live row counts:     $LIVE"
if [ "$LIVE" != "$RESTORED" ]; then
  echo "Row count verification FAILED: restored database differs from live." >&2
  exit 1
fi
if [ "$BALANCE" != "0.0000" ] && [ "$BALANCE" != "0" ]; then
  echo "Journal balance verification FAILED: restored journal lines are unbalanced ($BALANCE)." >&2
  exit 1
fi

drop_scratch
trap - EXIT

echo "Verification passed: row counts match live and journal lines are balanced (sum debit - credit = $BALANCE)."
echo "Restore time: ${RESTORE_MS} ms (scratch database dropped afterwards)."
