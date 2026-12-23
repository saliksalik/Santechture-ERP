import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { useSearchParams } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type TraceRouteResponse,
  type TraceUnitDetailResponse,
  type TraceUnitSummary,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, num, qty, statusTone } from "../lib/ops";

export function TraceExplorerPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("trace.unit.read") ||
    hasPermission("trace.tower.read") ||
    hasPermission("trace.master.manage") ||
    hasPermission("trace.receipt.post");
  if (!allowed) {
    return <NoAccess permission="trace.unit.read" />;
  }
  return <ExplorerContent />;
}

function ExplorerContent() {
  const [searchParams] = useSearchParams();
  const [query, setQuery] = useState("");
  const [unitType, setUnitType] = useState("");
  const [stageCode, setStageCode] = useState("");
  const [status, setStatus] = useState("");
  const [applied, setApplied] = useState({ query: "", unitType: "", stageCode: "", status: "" });
  const [selectedSerial, setSelectedSerial] = useState(searchParams.get("serial") ?? "");

  const routes = useQuery({
    queryKey: ["trace", "routes"],
    queryFn: () => unwrap<TraceRouteResponse[]>(api.GET("/api/v1/trace/routes")),
  });
  const units = useQuery({
    queryKey: ["trace", "units", applied],
    queryFn: () =>
      unwrap<TraceUnitSummary[]>(
        api.GET("/api/v1/trace/units", {
          params: {
            query: {
              query: applied.query || undefined,
              unitType: applied.unitType || undefined,
              stageCode: applied.stageCode || undefined,
              status: applied.status || undefined,
            },
          },
        }),
      ),
  });
  const detail = useQuery({
    queryKey: ["trace", "unit", selectedSerial],
    queryFn: () =>
      unwrap<TraceUnitDetailResponse>(
        api.GET("/api/v1/trace/units/{serial}", { params: { path: { serial: selectedSerial } } }),
      ),
    enabled: selectedSerial.length > 0,
  });

  function submit(event: FormEvent) {
    event.preventDefault();
    setApplied({ query: query.trim(), unitType, stageCode, status });
  }

  function reset() {
    setQuery("");
    setUnitType("");
    setStageCode("");
    setStatus("");
    setApplied({ query: "", unitType: "", stageCode: "", status: "" });
  }

  const list = units.data ?? [];
  const stages = routes.data?.[0]?.stages ?? [];
  const unit = detail.data;

  function openLabel(serial: string) {
    window.open(`/trace/packing?serial=${encodeURIComponent(serial)}`, "_self");
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Trace Explorer"
        subtitle="Search serials or asset tags and reconstruct the full genealogy: supplier carton, parent/child packing, scan events and derived asset serial range"
      />

      <Card>
        <form className="grid gap-3 sm:grid-cols-2 xl:grid-cols-[2fr_1fr_1fr_1fr_auto]" onSubmit={submit}>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Serial or asset tag</span>
            <TextInput value={query} onChange={(event) => setQuery(event.target.value)} placeholder="e.g. DV-2026-000001 or AST-2026-000001" />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Unit type</span>
            <Select value={unitType} onChange={(event) => setUnitType(event.target.value)}>
              <option value="">All types</option>
              <option value="device">Device</option>
              <option value="kit">Kit</option>
              <option value="carton">Carton</option>
              <option value="crate">Crate</option>
              <option value="pallet_out">Pallet out</option>
              <option value="pallet_in">Pallet in</option>
            </Select>
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Stage</span>
            <Select value={stageCode} onChange={(event) => setStageCode(event.target.value)}>
              <option value="">All stages</option>
              {stages.map((stage) => (
                <option key={stage.code} value={stage.code}>
                  {humanize(stage.code)}
                </option>
              ))}
            </Select>
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Status</span>
            <Select value={status} onChange={(event) => setStatus(event.target.value)}>
              <option value="">All statuses</option>
              <option value="active">Active</option>
              <option value="packed">Packed</option>
              <option value="consumed">Consumed</option>
              <option value="quarantined">Quarantined</option>
              <option value="decommissioned">Decommissioned</option>
            </Select>
          </label>
          <div className="flex items-end gap-2">
            <Button type="submit">Search</Button>
            <Button type="button" variant="secondary" onClick={reset}>
              Reset
            </Button>
          </div>
        </form>
      </Card>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Units</h2>
            <p className="mt-0.5 text-xs text-muted">Select a unit to trace every event from supplier carton to site asset</p>
          </div>
          <Badge>{list.length} unit{list.length === 1 ? "" : "s"}</Badge>
        </div>
        {units.isLoading && <LoadingText />}
        {units.isError && <ErrorText message={errorMessage(units.error)} />}
        {units.data && (
          <Table>
            <THead>
              <Th>Serial</Th>
              <Th>Type / product</Th>
              <Th>Stage</Th>
              <Th>Status</Th>
              <Th>Parent</Th>
              <Th>Asset tag</Th>
              <Th>Labels</Th>
              <Th>Actions</Th>
            </THead>
            <TBody>
              {list.length === 0 && <EmptyRow colSpan={8} message="No trace units match the filters." />}
              {list.map((item) => (
                <Tr key={item.id}>
                  <Td>
                    <div className="font-mono text-xs font-semibold text-ink">{item.serial}</div>
                    <div className="mt-0.5 font-mono text-[10px] text-muted">{item.serialPayload}</div>
                  </Td>
                  <Td className="text-xs">
                    <div>{humanize(item.unitType)}</div>
                    <div className="mt-0.5 text-[11px] text-muted">{item.productName ?? item.productCode ?? "—"}</div>
                  </Td>
                  <Td className="text-xs">{humanize(item.stageCode)}</Td>
                  <Td>
                    <Badge tone={statusTone(item.status)}>{humanize(item.status)}</Badge>
                  </Td>
                  <Td className="font-mono text-[11px] text-ink-2">{item.parentSerial ?? "—"}</Td>
                  <Td className="font-mono text-[11px] text-ink-2">{item.assetTag ?? "—"}</Td>
                  <Td className="text-xs">{item.labelPrintCount}</Td>
                  <Td>
                    <div className="flex flex-wrap gap-1.5">
                      <Button size="sm" variant={selectedSerial === item.serial ? "primary" : "secondary"} onClick={() => setSelectedSerial(item.serial)}>
                        Trace
                      </Button>
                      {num(item.labelPrintCount) > 0 && (
                        <Button size="sm" variant="ghost" onClick={() => openLabel(item.serial)}>
                          Label
                        </Button>
                      )}
                    </div>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {selectedSerial && (
        <Card>
          {detail.isLoading && <LoadingText />}
          {detail.isError && <ErrorText message={errorMessage(detail.error)} />}
          {unit && (
            <div className="space-y-5">
              <div className="flex flex-wrap items-start justify-between gap-3">
                <div>
                  <h2 className="text-lg font-bold tracking-tight text-ink">{unit.unit.serial}</h2>
                  <p className="mt-0.5 text-xs text-muted">
                    {humanize(unit.unit.unitType)} · {unit.unit.productName ?? unit.unit.productCode ?? "No product"} · route {unit.unit.routeCode ?? "—"}
                  </p>
                </div>
                <div className="flex flex-wrap items-center gap-2">
                  <Badge tone={statusTone(unit.unit.status)}>{humanize(unit.unit.status)}</Badge>
                  <Badge tone="neutral">{humanize(unit.unit.stageCode)}</Badge>
                  {unit.unit.assetTag && <Badge tone="good">{unit.unit.assetTag}</Badge>}
                </div>
              </div>

              <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                <InfoTile label="Serial payload" value={unit.unit.serialPayload} mono />
                <InfoTile label="Quantity / UoM" value={`${qty(unit.unit.quantity)} ${unit.unit.uom}`} />
                <InfoTile label="Stage entered" value={formatDateTime(unit.unit.stageEnteredAt)} />
                <InfoTile label="Labels printed" value={`${unit.unit.labelPrintCount}${unit.unit.labelPrintedAt ? ` · ${formatDateTime(unit.unit.labelPrintedAt)}` : ""}`} />
              </div>

              {unit.assetSerialRange && (
                <div className="rounded-md border border-line bg-paper/60 p-4">
                  <h3 className="text-sm font-semibold text-ink">Derived asset serial range</h3>
                  <p className="mt-1 text-xs text-muted">
                    Prefix {unit.assetSerialRange.prefix} · year {unit.assetSerialRange.year} · range{" "}
                    <span className="font-mono text-ink">{unit.assetSerialRange.fromSerial}</span> →{" "}
                    <span className="font-mono text-ink">{unit.assetSerialRange.toSerial}</span> · {unit.assetSerialRange.count} serial(s) ·{" "}
                    {unit.assetSerialRange.productCode ?? "—"}
                  </p>
                </div>
              )}

              <div className="grid gap-5 lg:grid-cols-2">
                <div>
                  <h3 className="mb-2 text-sm font-semibold text-ink">Genealogy</h3>
                  <div className="space-y-3">
                    <div>
                      <div className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-muted">Ancestors (supplier carton → parent)</div>
                      {unit.ancestors.length === 0 ? (
                        <p className="text-xs text-muted">No parent units — this is a top-level unit.</p>
                      ) : (
                        <div className="flex flex-wrap items-center gap-2 text-xs">
                          {unit.ancestors.map((ancestor, index) => (
                            <span key={ancestor.id} className="flex items-center gap-2">
                              {index > 0 && <span className="text-muted">→</span>}
                              <button
                                type="button"
                                onClick={() => setSelectedSerial(ancestor.serial)}
                                className="rounded border border-line bg-paper px-2 py-1 text-left transition hover:border-teal"
                              >
                                <span className="font-mono font-semibold text-ink">{ancestor.serial}</span>
                                <span className="ml-1.5 text-[10px] text-muted">{humanize(ancestor.unitType)}</span>
                              </button>
                            </span>
                          ))}
                          <span className="text-muted">→</span>
                          <span className="rounded border border-teal/40 bg-teal-soft px-2 py-1 font-mono font-semibold text-teal-2">{unit.unit.serial}</span>
                        </div>
                      )}
                    </div>
                    <div>
                      <div className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-muted">Children</div>
                      {unit.children.length === 0 ? (
                        <p className="text-xs text-muted">No child units linked.</p>
                      ) : (
                        <Table>
                          <THead>
                            <Th>Serial</Th>
                            <Th>Type</Th>
                            <Th>Stage</Th>
                            <Th>Status</Th>
                          </THead>
                          <TBody>
                            {unit.children.map((child) => (
                              <Tr key={child.id}>
                                <Td>
                                  <button
                                    type="button"
                                    className="font-mono text-[11px] font-semibold text-teal hover:underline"
                                    onClick={() => setSelectedSerial(child.serial)}
                                  >
                                    {child.serial}
                                  </button>
                                </Td>
                                <Td className="text-xs">{humanize(child.unitType)}</Td>
                                <Td className="text-xs">{humanize(child.stageCode)}</Td>
                                <Td>
                                  <Badge tone={statusTone(child.status)}>{humanize(child.status)}</Badge>
                                </Td>
                              </Tr>
                            ))}
                          </TBody>
                        </Table>
                      )}
                    </div>
                  </div>
                </div>

                <div>
                  <h3 className="mb-2 text-sm font-semibold text-ink">Event trail ({unit.events.length})</h3>
                  {unit.events.length === 0 ? (
                    <p className="text-xs text-muted">No scan events recorded for this unit.</p>
                  ) : (
                    <Table>
                      <THead>
                        <Th>When</Th>
                        <Th>Stage</Th>
                        <Th>Scan</Th>
                        <Th>Status</Th>
                        <Th>Device</Th>
                      </THead>
                      <TBody>
                        {unit.events.map((event) => (
                          <Tr key={event.id}>
                            <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(event.occurredAt)}</Td>
                            <Td className="text-xs">{humanize(event.stageCode)}</Td>
                            <Td className="text-xs">
                              {humanize(event.scanType)}
                              {event.overrideReason && <div className="mt-0.5 text-[10px] text-warn">Override: {event.overrideReason}</div>}
                            </Td>
                            <Td>
                              <Badge tone={statusTone(event.status)}>{humanize(event.status)}</Badge>
                            </Td>
                            <Td className="font-mono text-[10px] text-muted">{event.deviceId ?? "—"}</Td>
                          </Tr>
                        ))}
                      </TBody>
                    </Table>
                  )}
                </div>
              </div>
            </div>
          )}
        </Card>
      )}
    </div>
  );
}

function InfoTile({ label, value, mono = false }: { label: string; value: string; mono?: boolean }) {
  return (
    <div className="rounded-md border border-line bg-paper/60 p-3">
      <div className="text-[10px] font-semibold uppercase tracking-wide text-muted">{label}</div>
      <div className={`mt-1 break-all text-xs text-ink ${mono ? "font-mono" : ""}`}>{value}</div>
    </div>
  );
}
