import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, PageHeader, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type BomResponse,
  type MrpResponse,
  type PurchaseRequestResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { money, num, qty } from "../lib/ops";

export function ProductionMrpPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("production.order.read") || hasPermission("production.bom.manage") || hasPermission("production.order.manage");
  if (!allowed) {
    return <NoAccess permission="production.order.read" />;
  }
  return <MrpContent />;
}

function MrpContent() {
  const { hasPermission } = useAuth();
  const canDraftPr = hasPermission("production.order.manage");
  const queryClient = useQueryClient();
  const [bomId, setBomId] = useState("");
  const [quantity, setQuantity] = useState("10");
  const [horizonDays, setHorizonDays] = useState("30");
  const [costCentre, setCostCentre] = useState("CC-OPS");
  const [accountCode, setAccountCode] = useState("6100");
  const [result, setResult] = useState<MrpResponse | null>(null);
  const [draftPr, setDraftPr] = useState<PurchaseRequestResponse | null>(null);
  const [running, setRunning] = useState(false);
  const [drafting, setDrafting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const boms = useQuery({
    queryKey: ["production", "boms"],
    queryFn: () => unwrap<BomResponse[]>(api.GET("/api/v1/production/boms")),
  });
  const activeBoms = (boms.data ?? []).filter((bom) => bom.isActive);
  const effectiveBomId = bomId || activeBoms[0]?.id || "";

  async function runMrp() {
    if (!effectiveBomId) {
      setError("Select a BOM first.");
      return;
    }
    if (!(Number(quantity) > 0)) {
      setError("Quantity must be greater than zero.");
      return;
    }
    setRunning(true);
    setError(null);
    setSuccess(null);
    setDraftPr(null);
    try {
      const mrp = await unwrap<MrpResponse>(
        api.GET("/api/v1/production/mrp", {
          params: {
            query: {
              bomId: effectiveBomId,
              quantity: Number(quantity),
              horizonDays: Number(horizonDays) || 30,
            },
          },
        }),
      );
      setResult(mrp);
      const shortages = mrp.lines.filter((line) => num(line.shortageQuantity) > 0).length;
      setSuccess(
        `MRP exploded ${mrp.lines.length} leaf item(s) for ${mrp.productItemCode} × ${qty(mrp.quantity)} — ${shortages} shortage(s) worth ${money(mrp.estimatedShortageCost)}.`,
      );
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setRunning(false);
    }
  }

  async function createDraftPr() {
    if (!result) {
      return;
    }
    setDrafting(true);
    setError(null);
    try {
      const pr = await unwrap<PurchaseRequestResponse>(
        api.POST("/api/v1/production/mrp/draft-pr", {
          body: {
            bomId: result.bomId,
            quantity: num(result.quantity),
            costCentre: costCentre.trim() || null,
            accountCode: accountCode.trim() || null,
          },
        }),
      );
      setDraftPr(pr);
      setSuccess(`Draft requisition ${pr.prNo} created with ${pr.lines.length} line(s).`);
      void queryClient.invalidateQueries({ queryKey: ["procurement"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setDrafting(false);
    }
  }

  const lines = result?.lines ?? [];
  const shortageLines = lines.filter((line) => num(line.shortageQuantity) > 0);

  return (
    <div className="space-y-5">
      <PageHeader
        title="MRP & Shortages"
        subtitle="Multi-level BOM explosion netted against on-hand stock and open purchase orders, with one-click draft purchase requisition"
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-[2fr_1fr_1fr_1fr_1fr_auto] xl:items-end">
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">BOM</span>
            <Select value={effectiveBomId} onChange={(event) => setBomId(event.target.value)}>
              {activeBoms.length === 0 && <option value="">No active BOMs</option>}
              {activeBoms.map((bom) => (
                <option key={bom.id} value={bom.id}>
                  {bom.code} · {bom.productItemName} ({bom.route})
                </option>
              ))}
            </Select>
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Build quantity</span>
            <TextInput type="number" min="0" step="0.01" value={quantity} onChange={(event) => setQuantity(event.target.value)} />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Horizon days</span>
            <TextInput type="number" min="1" step="1" value={horizonDays} onChange={(event) => setHorizonDays(event.target.value)} />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Cost centre</span>
            <TextInput value={costCentre} onChange={(event) => setCostCentre(event.target.value)} />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Account code</span>
            <TextInput value={accountCode} onChange={(event) => setAccountCode(event.target.value)} />
          </label>
          <Button onClick={() => void runMrp()} disabled={running || activeBoms.length === 0}>
            {running ? "Running…" : "Run MRP"}
          </Button>
        </div>
        <p className="mt-3 text-xs text-muted">
          Sub-assemblies are exploded to their leaf materials. Shortage = required − on hand − open PO quantity expected within the horizon.
        </p>
      </Card>

      {result && (
        <>
          <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
            <StatCard label="Product" value={result.productItemCode} hint={result.productItemName} />
            <StatCard label="Build quantity" value={qty(result.quantity)} hint={`${result.bomCode} · ${result.horizonDays}-day horizon`} />
            <StatCard
              label="Items short"
              value={`${shortageLines.length} / ${lines.length}`}
              hint={shortageLines.length > 0 ? "Open shortage to cover" : "All requirements covered"}
              hintTone={shortageLines.length > 0 ? "warn" : "good"}
            />
            <StatCard
              label="Estimated shortage cost"
              value={money(result.estimatedShortageCost)}
              hint="At item standard cost"
              valueClassName={num(result.estimatedShortageCost) > 0 ? "text-warn" : "text-success"}
            />
          </div>

          <Card>
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <div>
                <h2 className="text-[15px] font-semibold text-ink">Exploded material requirements</h2>
                <p className="mt-0.5 text-xs text-muted">
                  Requirements for {result.productItemCode} × {qty(result.quantity)} netted against store balances
                </p>
              </div>
              {canDraftPr && (
                <Button onClick={() => void createDraftPr()} disabled={drafting || shortageLines.length === 0}>
                  {drafting ? "Creating…" : "Create draft PR"}
                </Button>
              )}
            </div>
            <Table>
              <THead>
                <Th>Item</Th>
                <Th className="text-right">Qty / unit</Th>
                <Th className="text-right">Required</Th>
                <Th className="text-right">On hand</Th>
                <Th className="text-right">Open POs</Th>
                <Th className="text-right">Shortage</Th>
                <Th className="text-right">Std cost</Th>
                <Th className="text-right">Est. purchase</Th>
                <Th>Status</Th>
              </THead>
              <TBody>
                {lines.length === 0 && <EmptyRow colSpan={9} message="No material requirements returned." />}
                {lines.map((line) => {
                  const short = num(line.shortageQuantity) > 0;
                  return (
                    <Tr key={line.itemId}>
                      <Td>
                        <div className="text-xs font-medium text-ink">{line.itemName}</div>
                        <div className="mt-0.5 font-mono text-[11px] text-muted">{line.itemCode}</div>
                      </Td>
                      <Td className="whitespace-nowrap text-right text-xs">{qty(line.quantityPerUnit)}</Td>
                      <Td className="whitespace-nowrap text-right text-xs font-medium text-ink">
                        {qty(line.requiredQuantity)} {line.uom}
                      </Td>
                      <Td className="whitespace-nowrap text-right text-xs">{qty(line.onHandQuantity)}</Td>
                      <Td className="whitespace-nowrap text-right text-xs">{qty(line.openPoQuantity)}</Td>
                      <Td className={`whitespace-nowrap text-right text-xs font-semibold ${short ? "text-danger" : "text-muted"}`}>
                        {qty(line.shortageQuantity)}
                      </Td>
                      <Td className="whitespace-nowrap text-right text-xs">{money(line.standardCost)}</Td>
                      <Td className="whitespace-nowrap text-right text-xs font-semibold text-ink">{money(line.estimatedPurchaseCost)}</Td>
                      <Td>
                        <Badge tone={short ? "bad" : "good"}>{short ? "Short" : "Covered"}</Badge>
                      </Td>
                    </Tr>
                  );
                })}
              </TBody>
            </Table>
            {draftPr && (
              <div className="mt-3 flex flex-wrap items-center justify-between gap-2 rounded-md border border-line bg-paper/60 px-3 py-2 text-xs">
                <span className="text-ink-2">
                  Draft PR <span className="font-mono font-semibold text-ink">{draftPr.prNo}</span> · {draftPr.lines.length} line(s) ·{" "}
                  {money(draftPr.totalAmount)} · {draftPr.status}
                </span>
                <Link to="/procurement/requisitions" className="font-semibold text-teal hover:underline">
                  Open requisitions
                </Link>
              </div>
            )}
          </Card>
        </>
      )}

      {!result && !running && (
        <Card>
          <p className="text-sm text-muted">
            Select a BOM, set the build quantity and horizon, then run MRP to explode requirements and net them against stock and
            inbound purchase orders.
          </p>
        </Card>
      )}
    </div>
  );
}
