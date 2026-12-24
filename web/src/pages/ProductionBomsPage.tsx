import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type BomResponse,
  type CostRollupResponse,
  type ItemResponse,
  type WorkCentreResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, qty } from "../lib/ops";

export function ProductionBomsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("production.bom.manage") || hasPermission("production.order.read") || hasPermission("production.order.manage");
  if (!allowed) {
    return <NoAccess permission="production.bom.manage" />;
  }
  return <BomsContent />;
}

function BomsContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("production.bom.manage");
  const queryClient = useQueryClient();
  const [selectedBomId, setSelectedBomId] = useState("");
  const [rollups, setRollups] = useState<Record<string, CostRollupResponse>>({});
  const [rollingId, setRollingId] = useState<string | null>(null);
  const [newBomOpen, setNewBomOpen] = useState(false);
  const [newCentreOpen, setNewCentreOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const boms = useQuery({
    queryKey: ["production", "boms"],
    queryFn: () => unwrap<BomResponse[]>(api.GET("/api/v1/production/boms")),
  });
  const centres = useQuery({
    queryKey: ["production", "work-centres"],
    queryFn: () => unwrap<WorkCentreResponse[]>(api.GET("/api/v1/production/work-centres")),
  });
  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });

  const bomList = boms.data ?? [];
  const selectedBom = bomList.find((bom) => bom.id === selectedBomId) ?? bomList[0];
  const selectedRollup = selectedBom ? rollups[selectedBom.id] : undefined;

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["production"] });
  }

  async function rollUp(bom: BomResponse) {
    setRollingId(bom.id);
    setError(null);
    setSuccess(null);
    try {
      const rollup = await unwrap<CostRollupResponse>(
        api.POST("/api/v1/production/boms/{id}/roll-up", { params: { path: { id: bom.id } } }),
      );
      setRollups((previous) => ({ ...previous, [bom.id]: rollup }));
      setSelectedBomId(bom.id);
      setSuccess(
        `Cost rolled up for ${rollup.bomCode}: material ${money(rollup.materialCost)}, labour ${money(rollup.labourCost)}, overhead ${money(rollup.overheadCost)}, total ${money(rollup.totalCost)} per unit.`,
      );
      invalidate();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setRollingId(null);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="BOM & Routing"
        subtitle="Multi-level bills of material, work-centre routings and recursive standard cost roll-up"
        actions={
          canManage ? (
            <>
              <Button variant="secondary" onClick={() => setNewCentreOpen(true)}>
                New work centre
              </Button>
              <Button onClick={() => setNewBomOpen(true)}>New BOM</Button>
            </>
          ) : undefined
        }
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-5 xl:grid-cols-3">
        <Card className="xl:col-span-2">
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Bills of material</h2>
              <p className="mt-0.5 text-xs text-muted">Sub-assembly BOMs roll their standard cost into parent BOMs</p>
            </div>
            <Badge>{bomList.length} BOM{bomList.length === 1 ? "" : "s"}</Badge>
          </div>
          {boms.isLoading && <LoadingText />}
          {boms.isError && <ErrorText message={errorMessage(boms.error)} />}
          {boms.data && (
            <Table>
              <THead>
                <Th>BOM</Th>
                <Th>Product</Th>
                <Th>Route / project</Th>
                <Th>Scrap</Th>
                <Th>Standard cost / unit</Th>
                <Th>Rolled up</Th>
                <Th>Actions</Th>
              </THead>
              <TBody>
                {bomList.length === 0 && <EmptyRow colSpan={7} message="No bills of material yet." />}
                {bomList.map((bom) => {
                  const isSelected = selectedBom?.id === bom.id;
                  const rolling = rollingId === bom.id;
                  return (
                    <Tr key={bom.id}>
                      <Td>
                        <button
                          type="button"
                          onClick={() => setSelectedBomId(bom.id)}
                          className={`font-mono text-xs font-semibold hover:text-teal ${isSelected ? "text-teal" : "text-ink"}`}
                        >
                          {bom.code}
                        </button>
                        <div className="mt-0.5 text-[11px] text-muted">{bom.name}</div>
                      </Td>
                      <Td>
                        <div className="font-medium text-ink">{bom.productItemName}</div>
                        <div className="mt-0.5 font-mono text-[11px] text-muted">{bom.productItemCode}</div>
                      </Td>
                      <Td className="text-xs text-ink-2">
                        <div>{bom.route}</div>
                        <div className="mt-0.5 text-[11px] text-muted">{humanize(bom.projectType)}</div>
                      </Td>
                      <Td className="whitespace-nowrap text-xs">{qty(bom.scrapPercent)}%</Td>
                      <Td className="whitespace-nowrap text-xs">
                        <div className="font-semibold text-ink">{money(bom.standardTotalCost)}</div>
                        <div className="mt-0.5 text-[11px] text-muted">
                          Mat {money(bom.standardMaterialCost)} · Lab {money(bom.standardLabourCost)} · OH {money(bom.standardOverheadCost)}
                        </div>
                      </Td>
                      <Td className="whitespace-nowrap text-[11px] text-muted">{bom.rolledUpAt ? formatDateTime(bom.rolledUpAt) : "Not rolled up"}</Td>
                      <Td>
                        <div className="flex flex-wrap items-center gap-1.5">
                          <Button size="sm" variant="secondary" onClick={() => setSelectedBomId(bom.id)}>
                            View
                          </Button>
                          {canManage && (
                            <Button size="sm" disabled={rolling} onClick={() => void rollUp(bom)}>
                              {rolling ? "Rolling…" : "Roll up"}
                            </Button>
                          )}
                        </div>
                      </Td>
                    </Tr>
                  );
                })}
              </TBody>
            </Table>
          )}
        </Card>

        <Card>
          <div className="mb-3 flex items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Work centres</h2>
              <p className="mt-0.5 text-xs text-muted">Labour and overhead absorption rates per hour</p>
            </div>
            <Badge>{(centres.data ?? []).length}</Badge>
          </div>
          {centres.isLoading && <LoadingText />}
          {centres.isError && <ErrorText message={errorMessage(centres.error)} />}
          {centres.data && (
            <Table>
              <THead>
                <Th>Code</Th>
                <Th>Name</Th>
                <Th className="text-right">Rate / hr</Th>
                <Th className="text-right">OH / hr</Th>
                <Th>Status</Th>
              </THead>
              <TBody>
                {(centres.data ?? []).length === 0 && <EmptyRow colSpan={5} message="No work centres yet." />}
                {(centres.data ?? []).map((centre) => (
                  <Tr key={centre.id}>
                    <Td className="font-mono text-xs font-semibold">{centre.code}</Td>
                    <Td className="text-xs">{centre.name}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{money(centre.hourlyRate)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{money(centre.overheadRatePerHour)}</Td>
                    <Td>
                      <Badge tone={centre.isActive ? "good" : "neutral"}>{centre.isActive ? "Active" : "Inactive"}</Badge>
                    </Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
        </Card>
      </div>

      {selectedBom && (
        <div className="grid gap-5 xl:grid-cols-2">
          <Card>
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-[15px] font-semibold text-ink">
                  Components - {selectedBom.code} · {selectedBom.name}
                </h2>
                <p className="mt-0.5 text-xs text-muted">
                  {selectedBom.productItemCode} · {selectedBom.route} · {humanize(selectedBom.projectType)} · scrap allowance {qty(selectedBom.scrapPercent)}%
                </p>
              </div>
              <Badge>{selectedBom.lines.length} line{selectedBom.lines.length === 1 ? "" : "s"}</Badge>
            </div>
            <Table>
              <THead>
                <Th>Item</Th>
                <Th className="text-right">Qty / unit</Th>
                <Th className="text-right">Scrap ×</Th>
                <Th className="text-right">Unit cost</Th>
                <Th className="text-right">Line std cost</Th>
              </THead>
              <TBody>
                {selectedBom.lines.length === 0 && <EmptyRow colSpan={5} message="No component lines on this BOM." />}
                {selectedBom.lines.map((line) => (
                  <Tr key={line.id}>
                    <Td>
                      <div className="text-xs font-medium text-ink">{line.itemName}</div>
                      <div className="mt-0.5 font-mono text-[11px] text-muted">{line.itemCode}</div>
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs">
                      {qty(line.quantity)} {line.uom}
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs text-muted">{qty(line.scrapMultiplier)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{money(line.standardUnitCost)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs font-semibold text-ink">{money(line.lineStandardCost)}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>

            <h3 className="mb-2 mt-5 text-[13px] font-semibold text-ink">Routing operations</h3>
            <Table>
              <THead>
                <Th>Seq</Th>
                <Th>Operation</Th>
                <Th>Work centre</Th>
                <Th className="text-right">Std min</Th>
                <Th className="text-right">Labour</Th>
                <Th className="text-right">Overhead</Th>
              </THead>
              <TBody>
                {selectedBom.operations.length === 0 && <EmptyRow colSpan={6} message="No routing operations on this BOM." />}
                {selectedBom.operations.map((operation) => (
                  <Tr key={operation.id}>
                    <Td className="text-xs text-muted">{operation.sequence}</Td>
                    <Td className="text-xs font-medium text-ink">{operation.name}</Td>
                    <Td className="font-mono text-[11px] text-ink-2">{operation.workCentreCode}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{qty(operation.standardMinutes)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{money(operation.labourCost)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{money(operation.overheadCost)}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          </Card>

          <Card>
            <div className="mb-3">
              <h2 className="text-[15px] font-semibold text-ink">Cost roll-up result{selectedRollup ? ` - ${selectedRollup.bomCode}` : ""}</h2>
              <p className="mt-0.5 text-xs text-muted">Recursive valuation: sub-assemblies are costed from their own BOM, other components at standard cost</p>
            </div>
            {!selectedRollup && (
              <p className="text-sm text-muted">
                Run <span className="font-medium text-ink-2">Roll up</span> to compute and persist the standard cost breakdown for this BOM.
              </p>
            )}
            {selectedRollup && (
              <div className="space-y-4">
                <div className="grid gap-3 sm:grid-cols-4">
                  <RollupTile label="Material" value={money(selectedRollup.materialCost)} />
                  <RollupTile label="Labour" value={money(selectedRollup.labourCost)} />
                  <RollupTile label="Overhead" value={money(selectedRollup.overheadCost)} />
                  <RollupTile label="Total / unit" value={money(selectedRollup.totalCost)} emphasised />
                </div>
                <Table>
                  <THead>
                    <Th>Component</Th>
                    <Th className="text-right">Qty</Th>
                    <Th className="text-right">Scrap ×</Th>
                    <Th className="text-right">Unit cost</Th>
                    <Th className="text-right">Extended</Th>
                    <Th>Source</Th>
                  </THead>
                  <TBody>
                    {selectedRollup.lines.length === 0 && <EmptyRow colSpan={6} message="No rolled-up component lines." />}
                    {selectedRollup.lines.map((line) => (
                      <Tr key={line.itemId}>
                        <Td>
                          <div className="text-xs font-medium text-ink">{line.itemName}</div>
                          <div className="mt-0.5 font-mono text-[11px] text-muted">{line.itemCode}</div>
                        </Td>
                        <Td className="whitespace-nowrap text-right text-xs">{qty(line.quantity)}</Td>
                        <Td className="whitespace-nowrap text-right text-xs text-muted">{qty(line.scrapMultiplier)}</Td>
                        <Td className="whitespace-nowrap text-right text-xs">{money(line.unitCost)}</Td>
                        <Td className="whitespace-nowrap text-right text-xs font-semibold text-ink">{money(line.extendedCost)}</Td>
                        <Td>
                          <Badge tone={line.fromSubAssembly ? "warn" : "neutral"}>{line.fromSubAssembly ? "Sub-assembly" : "Stock item"}</Badge>
                        </Td>
                      </Tr>
                    ))}
                  </TBody>
                </Table>
                <p className="text-xs text-muted">
                  Rolled up {formatDateTime(selectedRollup.rolledUpAt)} · scrap allowance {qty(selectedRollup.scrapPercent)}% over{" "}
                  {selectedRollup.operations.length} operation{selectedRollup.operations.length === 1 ? "" : "s"}
                </p>
              </div>
            )}
          </Card>
        </div>
      )}

      {newBomOpen && (
        <NewBomModal
          items={items.data ?? []}
          centres={centres.data ?? []}
          onClose={() => setNewBomOpen(false)}
          onDone={(message, bomId) => {
            setNewBomOpen(false);
            setSelectedBomId(bomId);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
      {newCentreOpen && (
        <NewWorkCentreModal
          onClose={() => setNewCentreOpen(false)}
          onDone={(message) => {
            setNewCentreOpen(false);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function RollupTile({ label, value, emphasised = false }: { label: string; value: string; emphasised?: boolean }) {
  return (
    <div className={`rounded-md border px-3 py-2.5 ${emphasised ? "border-teal/40 bg-teal-soft/60" : "border-line bg-paper/60"}`}>
      <div className="text-[11px] font-semibold uppercase tracking-wide text-muted">{label}</div>
      <div className={`mt-1 text-base font-bold ${emphasised ? "text-teal" : "text-ink"}`}>{value}</div>
    </div>
  );
}

type BomLineDraft = { key: number; itemId: string; quantity: string };
type BomOperationDraft = { key: number; sequence: string; name: string; workCentreId: string; standardMinutes: string };

function NewBomModal({
  items,
  centres,
  onClose,
  onDone,
}: {
  items: ItemResponse[];
  centres: WorkCentreResponse[];
  onClose: () => void;
  onDone: (message: string, bomId: string) => void;
}) {
  const activeItems = items.filter((item) => item.isActive);
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [productItemId, setProductItemId] = useState("");
  const [route, setRoute] = useState("cell-site-build");
  const [projectType, setProjectType] = useState("cell-site");
  const [scrapPercent, setScrapPercent] = useState("0");
  const [lines, setLines] = useState<BomLineDraft[]>([{ key: 1, itemId: "", quantity: "1" }]);
  const [operations, setOperations] = useState<BomOperationDraft[]>([
    { key: 1, sequence: "10", name: "", workCentreId: centres[0]?.id ?? "", standardMinutes: "30" },
  ]);
  const [nextKey, setNextKey] = useState(2);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  function updateLine(key: number, patch: Partial<BomLineDraft>) {
    setLines((previous) => previous.map((line) => (line.key === key ? { ...line, ...patch } : line)));
  }

  function updateOperation(key: number, patch: Partial<BomOperationDraft>) {
    setOperations((previous) => previous.map((operation) => (operation.key === key ? { ...operation, ...patch } : operation)));
  }

  async function submit() {
    if (!code.trim() || !name.trim() || !productItemId) {
      setError("Code, name and product item are required.");
      return;
    }
    const validLines = lines.filter((line) => line.itemId && Number(line.quantity) > 0);
    if (validLines.length === 0) {
      setError("Add at least one component line with an item and quantity.");
      return;
    }
    const validOperations = operations.filter(
      (operation) => operation.name.trim() && operation.workCentreId && Number(operation.standardMinutes) > 0,
    );
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<BomResponse>(
        api.POST("/api/v1/production/boms", {
          body: {
            code: code.trim().toUpperCase(),
            name: name.trim(),
            productItemId,
            route: route.trim() || null,
            projectType: projectType.trim() || null,
            scrapPercent: Number(scrapPercent || "0"),
            lines: validLines.map((line) => ({ itemId: line.itemId, quantity: Number(line.quantity) })),
            operations: validOperations.map((operation, index) => ({
              sequence: Number(operation.sequence) || (index + 1) * 10,
              name: operation.name.trim(),
              workCentreId: operation.workCentreId,
              standardMinutes: Number(operation.standardMinutes),
            })),
          },
        }),
      );
      onDone(`BOM ${created.code} created - standard cost ${money(created.standardTotalCost)} per unit.`, created.id);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New BOM"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Create BOM"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">BOM code</span>
          <TextInput value={code} onChange={(event) => setCode(event.target.value)} placeholder="e.g. BOM-FG2" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">BOM name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. Site kit variant" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Product item</span>
          <Select value={productItemId} onChange={(event) => setProductItemId(event.target.value)}>
            <option value="">Select item…</option>
            {activeItems.map((item) => (
              <option key={item.id} value={item.id}>
                {item.code} · {item.name}
              </option>
            ))}
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Route</span>
          <TextInput value={route} onChange={(event) => setRoute(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Project type</span>
          <TextInput value={projectType} onChange={(event) => setProjectType(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Scrap allowance %</span>
          <TextInput type="number" min="0" step="0.1" value={scrapPercent} onChange={(event) => setScrapPercent(event.target.value)} />
        </label>
      </div>

      <div className="space-y-2 rounded-md border border-line bg-paper/50 p-3">
        <div className="flex items-center justify-between">
          <h3 className="text-sm font-semibold text-ink">Component lines</h3>
          <Button
            size="sm"
            variant="secondary"
            onClick={() => {
              setLines((previous) => [...previous, { key: nextKey, itemId: "", quantity: "1" }]);
              setNextKey((key) => key + 1);
            }}
          >
            Add line
          </Button>
        </div>
        {lines.map((line) => (
          <div key={line.key} className="grid gap-2 sm:grid-cols-[1fr_110px_auto]">
            <Select value={line.itemId} onChange={(event) => updateLine(line.key, { itemId: event.target.value })}>
              <option value="">Select component…</option>
              {activeItems.map((item) => (
                <option key={item.id} value={item.id}>
                  {item.code} · {item.name}
                </option>
              ))}
            </Select>
            <TextInput
              type="number"
              min="0"
              step="0.01"
              value={line.quantity}
              onChange={(event) => updateLine(line.key, { quantity: event.target.value })}
              aria-label="Component quantity"
            />
            <Button
              size="sm"
              variant="ghost"
              disabled={lines.length === 1}
              onClick={() => setLines((previous) => previous.filter((item) => item.key !== line.key))}
            >
              Remove
            </Button>
          </div>
        ))}
      </div>

      <div className="space-y-2 rounded-md border border-line bg-paper/50 p-3">
        <div className="flex items-center justify-between">
          <h3 className="text-sm font-semibold text-ink">Routing operations</h3>
          <Button
            size="sm"
            variant="secondary"
            onClick={() => {
              setOperations((previous) => [
                ...previous,
                {
                  key: nextKey,
                  sequence: String((previous.length + 1) * 10),
                  name: "",
                  workCentreId: centres[0]?.id ?? "",
                  standardMinutes: "30",
                },
              ]);
              setNextKey((key) => key + 1);
            }}
          >
            Add operation
          </Button>
        </div>
        {operations.map((operation) => (
          <div key={operation.key} className="grid gap-2 sm:grid-cols-[64px_1fr_120px_88px_auto]">
            <TextInput
              type="number"
              min="0"
              step="10"
              value={operation.sequence}
              onChange={(event) => updateOperation(operation.key, { sequence: event.target.value })}
              aria-label="Operation sequence"
            />
            <TextInput
              value={operation.name}
              onChange={(event) => updateOperation(operation.key, { name: event.target.value })}
              placeholder="Operation name"
              aria-label="Operation name"
            />
            <Select
              value={operation.workCentreId}
              onChange={(event) => updateOperation(operation.key, { workCentreId: event.target.value })}
              aria-label="Operation work centre"
            >
              {centres.length === 0 && <option value="">No work centres</option>}
              {centres.map((centre) => (
                <option key={centre.id} value={centre.id}>
                  {centre.code}
                </option>
              ))}
            </Select>
            <TextInput
              type="number"
              min="0"
              step="1"
              value={operation.standardMinutes}
              onChange={(event) => updateOperation(operation.key, { standardMinutes: event.target.value })}
              aria-label="Operation standard minutes"
            />
            <Button
              size="sm"
              variant="ghost"
              disabled={operations.length === 1}
              onClick={() => setOperations((previous) => previous.filter((item) => item.key !== operation.key))}
            >
              Remove
            </Button>
          </div>
        ))}
      </div>

      <ErrorText message={error} />
    </Modal>
  );
}

function NewWorkCentreModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [hourlyRate, setHourlyRate] = useState("45");
  const [overheadRate, setOverheadRate] = useState("15");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!code.trim() || !name.trim()) {
      setError("Code and name are required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<WorkCentreResponse>(
        api.POST("/api/v1/production/work-centres", {
          body: {
            code: code.trim().toUpperCase(),
            name: name.trim(),
            hourlyRate: Number(hourlyRate || "0"),
            overheadRatePerHour: Number(overheadRate || "0"),
          },
        }),
      );
      onDone(`Work centre ${created.code} created.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New work centre"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Create work centre"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Work centre code</span>
          <TextInput value={code} onChange={(event) => setCode(event.target.value)} placeholder="e.g. WC-PACK" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Work centre name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. Packing line" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Labour rate per hour</span>
          <TextInput type="number" min="0" step="0.01" value={hourlyRate} onChange={(event) => setHourlyRate(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Overhead rate per hour</span>
          <TextInput type="number" min="0" step="0.01" value={overheadRate} onChange={(event) => setOverheadRate(event.target.value)} />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}
