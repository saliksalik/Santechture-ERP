import { useQuery } from "@tanstack/react-query";
import { Lock } from "lucide-react";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select } from "../components/ui";
import { api, errorMessage, unwrap, type ItemResponse, type StockLedgerPage, type WarehouseNode } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { flattenLocations } from "../lib/inventory";
import { humanize, money, num, qty, statusTone } from "../lib/ops";

const sourceTypes = ["grn", "landed_cost", "issue", "transfer_out", "transfer_in", "adjustment", "status_change", "goods_return"];

export function InventoryLedgerPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("inventory.stock.read")) {
    return <NoAccess permission="inventory.stock.read" />;
  }
  return <LedgerContent />;
}

function LedgerContent() {
  const [itemId, setItemId] = useState("");
  const [storeId, setStoreId] = useState("");
  const [sourceType, setSourceType] = useState("");
  const [page, setPage] = useState(1);

  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });
  const ledger = useQuery({
    queryKey: ["inventory", "ledger", itemId, storeId, sourceType, page],
    queryFn: () =>
      unwrap<StockLedgerPage>(
        api.GET("/api/v1/inventory/ledger", {
          params: {
            query: {
              page,
              pageSize: 50,
              ...(itemId ? { itemId } : {}),
              ...(storeId ? { storeId } : {}),
              ...(sourceType ? { sourceType } : {}),
            },
          },
        }),
      ),
  });

  const { stores } = flattenLocations(locations.data);
  const data = ledger.data;
  const totalPages = data ? Math.max(1, Math.ceil(num(data.total) / Math.max(1, num(data.pageSize)))) : 1;

  return (
    <div className="space-y-5">
      <PageHeader
        title="Stock Ledger"
        subtitle="Immutable record of every receipt, issue, transfer, status change, adjustment and landed cost allocation"
        actions={
          <span className="inline-flex items-center gap-1.5 rounded-lg border border-line bg-card px-3 py-1.5 text-xs font-medium text-ink-2">
            <Lock size={13} aria-hidden="true" />
            Append-only · database trigger enforced
          </span>
        }
      />
      <Card>
        <div className="mb-4 grid gap-2 sm:grid-cols-3">
          <Select
            value={itemId}
            onChange={(event) => {
              setItemId(event.target.value);
              setPage(1);
            }}
            aria-label="Filter by item"
          >
            <option value="">All items</option>
            {(items.data ?? []).map((item) => (
              <option key={item.id} value={item.id}>
                {item.code} · {item.name}
              </option>
            ))}
          </Select>
          <Select
            value={storeId}
            onChange={(event) => {
              setStoreId(event.target.value);
              setPage(1);
            }}
            aria-label="Filter by store"
          >
            <option value="">All stores</option>
            {stores.map((store) => (
              <option key={store.id} value={store.id}>
                {store.code} · {store.name}
              </option>
            ))}
          </Select>
          <Select
            value={sourceType}
            onChange={(event) => {
              setSourceType(event.target.value);
              setPage(1);
            }}
            aria-label="Filter by source"
          >
            <option value="">All source types</option>
            {sourceTypes.map((type) => (
              <option key={type} value={type}>
                {humanize(type)}
              </option>
            ))}
          </Select>
        </div>

        {ledger.isLoading && <LoadingText />}
        {ledger.isError && <ErrorText message={errorMessage(ledger.error)} />}
        {data && (
          <>
            <Table>
              <THead>
                <Th>#</Th>
                <Th>When</Th>
                <Th>Item</Th>
                <Th>Location</Th>
                <Th>Batch</Th>
                <Th className="text-right">Quantity</Th>
                <Th className="text-right">Unit cost</Th>
                <Th className="text-right">Value adj.</Th>
                <Th>Status</Th>
                <Th>Source</Th>
                <Th>Notes</Th>
              </THead>
              <TBody>
                {data.items.length === 0 && <EmptyRow colSpan={11} message="No ledger entries match these filters." />}
                {data.items.map((row) => (
                  <Tr key={row.id}>
                    <Td className="font-mono text-xs text-muted">{row.id}</Td>
                    <Td className="whitespace-nowrap text-xs">{formatDateTime(row.occurredAt)}</Td>
                    <Td>
                      <div className="font-mono text-xs text-muted">{row.itemCode}</div>
                      <div>{row.itemName}</div>
                    </Td>
                    <Td className="text-xs">
                      <span className="font-mono">{row.storeCode}</span> / <span className="font-mono">{row.binCode}</span>
                    </Td>
                    <Td className="font-mono text-xs">{row.batchNo ?? "—"}</Td>
                    <Td className={`text-right font-mono font-semibold ${num(row.quantity) < 0 ? "text-danger" : num(row.quantity) > 0 ? "text-success" : ""}`}>
                      {num(row.quantity) > 0 ? "+" : ""}
                      {qty(row.quantity)}
                    </Td>
                    <Td className="text-right font-mono">{num(row.unitCost) > 0 ? money(row.unitCost) : "—"}</Td>
                    <Td className="text-right font-mono">{num(row.valueAdjustment) !== 0 ? money(row.valueAdjustment) : "—"}</Td>
                    <Td>
                      <Badge tone={statusTone(row.status)}>{humanize(row.status)}</Badge>
                    </Td>
                    <Td className="text-xs">
                      <div className="font-medium">{humanize(row.sourceType)}</div>
                      <div className="font-mono text-muted">{row.sourceNo}</div>
                    </Td>
                    <Td className="max-w-[180px] text-xs text-muted">
                      <span className="block truncate" title={row.notes ?? ""}>
                        {row.notes ?? "—"}
                      </span>
                    </Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
            <div className="mt-3 flex flex-wrap items-center justify-between gap-2 text-xs text-muted">
              <span>
                {data.total} ledger row(s) · Page {data.page} of {totalPages}
              </span>
              <div className="flex gap-2">
                <Button size="sm" variant="secondary" disabled={page <= 1} onClick={() => setPage((current) => Math.max(1, current - 1))}>
                  Previous
                </Button>
                <Button size="sm" variant="secondary" disabled={page >= totalPages} onClick={() => setPage((current) => current + 1)}>
                  Next
                </Button>
              </div>
            </div>
          </>
        )}
      </Card>
      <p className="text-xs text-muted">
        Balances are never overwritten: corrections and landed costs are added as new rows, and PostgreSQL triggers reject any UPDATE, DELETE or
        TRUNCATE on the ledger table.
      </p>
    </div>
  );
}
