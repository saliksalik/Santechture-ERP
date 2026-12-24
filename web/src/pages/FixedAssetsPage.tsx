import { useQuery, useQueryClient } from "@tanstack/react-query";
import { QRCodeSVG } from "qrcode.react";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, StatCard, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type DepreciationEntryResponse,
  type FixedAssetResponse,
  type RunDepreciationResponse,
} from "../lib/api/client";
import { hasAnyPermission, FIXED_ASSET_READ_PERMISSIONS } from "../lib/access";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { dateOnly, humanize, money, num, statusTone, todayIso } from "../lib/ops";

export function FixedAssetsPage() {
  const { hasPermission } = useAuth();
  if (!hasAnyPermission(hasPermission, FIXED_ASSET_READ_PERMISSIONS)) {
    return <NoAccess permission="finance.fixedasset.manage" />;
  }
  return <FixedAssetsContent />;
}

function FixedAssetsContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("finance.fixedasset.manage");
  const queryClient = useQueryClient();
  const [capitalizeOpen, setCapitalizeOpen] = useState(false);
  const [depreciationOpen, setDepreciationOpen] = useState(false);
  const [custodyAsset, setCustodyAsset] = useState<FixedAssetResponse | null>(null);
  const [disposeAsset, setDisposeAsset] = useState<FixedAssetResponse | null>(null);
  const [periodYear, setPeriodYear] = useState(String(new Date().getFullYear()));
  const [periodMonth, setPeriodMonth] = useState(String(new Date().getMonth() + 1));
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const assets = useQuery({
    queryKey: ["finance", "fixed-assets"],
    queryFn: () => unwrap<FixedAssetResponse[]>(api.GET("/api/v1/finance/fixed-assets")),
    refetchInterval: 30_000,
  });
  const entries = useQuery({
    queryKey: ["finance", "fixed-assets", "depreciation", periodYear, periodMonth],
    queryFn: () =>
      unwrap<DepreciationEntryResponse[]>(
        api.GET("/api/v1/finance/fixed-assets/depreciation", {
          params: { query: periodYear ? { year: Number(periodYear), month: Number(periodMonth) } : {} },
        }),
      ),
    refetchInterval: 30_000,
  });

  const list = assets.data ?? [];
  const active = list.filter((asset) => asset.status === "active");
  const totalCost = active.reduce((total, asset) => total + num(asset.purchaseCost), 0);
  const totalAccumulated = active.reduce((total, asset) => total + num(asset.accumulatedDepreciation), 0);
  const totalNbv = active.reduce((total, asset) => total + num(asset.netBookValue), 0);
  const entryList = entries.data ?? [];

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["finance"] });
    void queryClient.invalidateQueries({ queryKey: ["reporting"] });
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Fixed Assets"
        subtitle="Asset capitalisation, custodian assignment with QR asset tags, straight-line depreciation posting and disposal gain/loss"
        actions={
          canManage ? (
            <>
              <Button variant="secondary" onClick={() => setDepreciationOpen(true)}>
                Run depreciation
              </Button>
              <Button onClick={() => setCapitalizeOpen(true)}>Capitalize asset</Button>
            </>
          ) : undefined
        }
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <StatCard label="Active assets" value={String(active.length)} hint={`${list.length - active.length} disposed`} />
        <StatCard label="Purchase cost" value={money(totalCost)} hint="Original capitalised cost" />
        <StatCard label="Accumulated depreciation" value={money(totalAccumulated)} hint="Posted to GL 1590" />
        <StatCard label="Net book value" value={money(totalNbv)} hint="Cost less accumulated depreciation" hintTone="good" />
      </div>

      {assets.isLoading && <LoadingText />}
      {assets.isError && <ErrorText message={errorMessage(assets.error)} />}
      {assets.data && list.length === 0 && (
        <Card>
          <p className="text-sm text-muted">No fixed assets registered yet. Capitalize an asset from a goods receipt or purchase order line.</p>
        </Card>
      )}

      <div className="grid gap-5 xl:grid-cols-2">
        {list.map((asset) => (
          <Card key={asset.id}>
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-2">
                  <span className="font-mono text-sm font-semibold text-ink">{asset.assetNo}</span>
                  <Badge tone={statusTone(asset.status)}>{humanize(asset.status)}</Badge>
                  <Badge>{asset.category}</Badge>
                </div>
                <h3 className="mt-1.5 text-sm font-semibold text-ink">{asset.name}</h3>
                <p className="mt-1 text-[11px] text-muted">
                  Acquired {dateOnly(asset.acquisitionDate)}
                  {asset.sourceGrnNo ? ` · GRN ${asset.sourceGrnNo}` : ""}
                  {asset.sourcePoNo ? ` · PO ${asset.sourcePoNo}` : ""}
                  {asset.custodian ? ` · custodian ${asset.custodian}` : ""}
                  {asset.location ? ` · ${asset.location}` : ""}
                </p>
              </div>
              <div className="shrink-0 rounded-md bg-white p-2 shadow-sm" aria-label={`QR tag ${asset.qrTag}`}>
                <QRCodeSVG value={asset.qrPayload} size={76} level="M" />
              </div>
            </div>

            <div className="mt-3 grid grid-cols-2 gap-2 text-xs sm:grid-cols-4">
              <div className="rounded-md border border-line bg-paper/50 p-2">
                <div className="text-[10px] uppercase tracking-wide text-muted">Cost</div>
                <div className="font-semibold text-ink">{money(asset.purchaseCost)}</div>
              </div>
              <div className="rounded-md border border-line bg-paper/50 p-2">
                <div className="text-[10px] uppercase tracking-wide text-muted">Life</div>
                <div className="font-semibold text-ink">{asset.usefulLifeMonths} mo</div>
              </div>
              <div className="rounded-md border border-line bg-paper/50 p-2">
                <div className="text-[10px] uppercase tracking-wide text-muted">Monthly</div>
                <div className="font-semibold text-ink">{money(asset.monthlyDepreciation)}</div>
              </div>
              <div className="rounded-md border border-line bg-paper/50 p-2">
                <div className="text-[10px] uppercase tracking-wide text-muted">NBV</div>
                <div className="font-semibold text-ink">{money(asset.netBookValue)}</div>
              </div>
            </div>
            <p className="mt-2 text-[11px] text-muted">
              Salvage {money(asset.salvageValue)} · QR tag <span className="font-mono">{asset.qrTag}</span> · payload{" "}
              <span className="font-mono">{asset.qrPayload}</span>
            </p>

            {asset.status === "disposed" && (
              <div className="mt-2 rounded-md border border-line bg-paper/50 p-2 text-xs">
                <div className="flex flex-wrap items-center gap-2">
                  <Badge tone={num(asset.gainLoss) >= 0 ? "good" : "bad"}>
                    {num(asset.gainLoss) >= 0 ? "Gain" : "Loss"} {money(Math.abs(num(asset.gainLoss)))}
                  </Badge>
                  <span className="text-muted">
                    Disposed {dateOnly(asset.disposalDate)} for {money(asset.disposalProceeds ?? 0)}
                  </span>
                </div>
                {asset.disposalReason && <p className="mt-1 text-[11px] text-muted">{asset.disposalReason}</p>}
              </div>
            )}

            {asset.depreciations.length > 0 && (
              <div className="mt-3">
                <div className="mb-1 text-[11px] font-semibold uppercase tracking-wide text-muted">
                  Depreciation history ({asset.depreciations.length} entries · {money(asset.accumulatedDepreciation)} accumulated)
                </div>
                <Table>
                  <THead>
                    <Th>Period</Th>
                    <Th className="text-right">Amount</Th>
                    <Th>Posted</Th>
                  </THead>
                  <TBody>
                    {[...asset.depreciations].reverse().slice(0, 6).map((entry) => (
                      <Tr key={entry.id}>
                        <Td className="font-mono text-[11px]">
                          {entry.year}-{String(entry.month).padStart(2, "0")}
                        </Td>
                        <Td className="text-right text-xs">{money(entry.amount)}</Td>
                        <Td className="text-[11px] text-muted">{formatDateTime(entry.postedAt)}</Td>
                      </Tr>
                    ))}
                  </TBody>
                </Table>
              </div>
            )}

            {canManage && asset.status === "active" && (
              <div className="mt-3 flex flex-wrap gap-2">
                <Button size="sm" variant="secondary" onClick={() => setCustodyAsset(asset)}>
                  Assign custody
                </Button>
                <Button size="sm" variant="danger" onClick={() => setDisposeAsset(asset)}>
                  Dispose
                </Button>
              </div>
            )}
          </Card>
        ))}
      </div>

      <Card>
        <div className="mb-3 flex flex-wrap items-end justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Depreciation register</h2>
            <p className="mt-0.5 text-xs text-muted">Monthly straight-line entries posted to depreciation expense (5300) and accumulated depreciation (1590)</p>
          </div>
          <div className="flex items-end gap-2">
            <label className="block text-xs">
              <span className="mb-1 block text-ink-2">Year</span>
              <TextInput type="number" min="2000" max="2100" step="1" value={periodYear} onChange={(event) => setPeriodYear(event.target.value)} className="w-24" />
            </label>
            <label className="block text-xs">
              <span className="mb-1 block text-ink-2">Month</span>
              <TextInput type="number" min="1" max="12" step="1" value={periodMonth} onChange={(event) => setPeriodMonth(event.target.value)} className="w-20" />
            </label>
          </div>
        </div>
        {entries.isLoading && <LoadingText />}
        {entries.isError && <ErrorText message={errorMessage(entries.error)} />}
        {entries.data && (
          <Table>
            <THead>
              <Th>Asset</Th>
              <Th>Period</Th>
              <Th className="text-right">Amount</Th>
              <Th>Journal</Th>
              <Th>Posted</Th>
            </THead>
            <TBody>
              {entryList.length === 0 && <EmptyRow colSpan={5} message="No depreciation entries for the selected period." />}
              {entryList.map((entry) => (
                <Tr key={entry.id}>
                  <Td className="text-xs">
                    <span className="font-mono text-[11px] font-semibold text-ink">{entry.assetNo}</span> · {entry.assetName}
                  </Td>
                  <Td className="font-mono text-[11px]">
                    {entry.year}-{String(entry.month).padStart(2, "0")}
                  </Td>
                  <Td className="text-right text-xs font-semibold">{money(entry.amount)}</Td>
                  <Td className="font-mono text-[11px]">{entry.journalId ? entry.journalId.slice(0, 8) : "—"}</Td>
                  <Td className="text-[11px] text-muted">{formatDateTime(entry.postedAt)}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      {capitalizeOpen && (
        <CapitalizeModal
          onClose={() => setCapitalizeOpen(false)}
          onDone={(message) => {
            setCapitalizeOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {depreciationOpen && (
        <RunDepreciationModal
          onClose={() => setDepreciationOpen(false)}
          onDone={(message) => {
            setDepreciationOpen(false);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {custodyAsset && (
        <CustodyModal
          asset={custodyAsset}
          onClose={() => setCustodyAsset(null)}
          onDone={(message) => {
            setCustodyAsset(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
      {disposeAsset && (
        <DisposeModal
          asset={disposeAsset}
          onClose={() => setDisposeAsset(null)}
          onDone={(message) => {
            setDisposeAsset(null);
            setError(null);
            setSuccess(message);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function CapitalizeModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [name, setName] = useState("");
  const [category, setCategory] = useState("IT Equipment");
  const [purchaseCost, setPurchaseCost] = useState("");
  const [usefulLifeMonths, setUsefulLifeMonths] = useState("60");
  const [salvageValue, setSalvageValue] = useState("0");
  const [acquisitionDate, setAcquisitionDate] = useState(todayIso());
  const [sourceGrnNo, setSourceGrnNo] = useState("");
  const [sourcePoNo, setSourcePoNo] = useState("");
  const [custodian, setCustodian] = useState("");
  const [location, setLocation] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent) {
    event.preventDefault();
    if (!name.trim() || Number(purchaseCost) <= 0 || Number(usefulLifeMonths) <= 0) {
      setError("Name, a positive purchase cost and a positive useful life are required.");
      return;
    }
    if (Number(salvageValue) < 0 || Number(salvageValue) >= Number(purchaseCost)) {
      setError("Salvage value must be non-negative and less than the purchase cost.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<FixedAssetResponse>(
        api.POST("/api/v1/finance/fixed-assets", {
          body: {
            name: name.trim(),
            category: category.trim() || null,
            sourceGrnNo: sourceGrnNo.trim() || null,
            sourcePoNo: sourcePoNo.trim() || null,
            itemId: null,
            purchaseCost: Number(purchaseCost),
            usefulLifeMonths: Number(usefulLifeMonths),
            salvageValue: Number(salvageValue) || 0,
            acquisitionDate,
            custodian: custodian.trim() || null,
            location: location.trim() || null,
          },
        }),
      );
      onDone(`Asset ${created.assetNo} capitalised at ${money(created.purchaseCost)} (monthly ${money(created.monthlyDepreciation)}).`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="Capitalize fixed asset"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button type="submit" form="capitalize-asset-form" disabled={busy}>
            {busy ? "Saving…" : "Capitalize asset"}
          </Button>
        </>
      }
    >
      <form id="capitalize-asset-form" className="grid gap-3 sm:grid-cols-2" onSubmit={submit}>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Asset name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. Network Analyser" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Category</span>
          <TextInput value={category} onChange={(event) => setCategory(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Acquisition date</span>
          <TextInput type="date" value={acquisitionDate} onChange={(event) => setAcquisitionDate(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Purchase cost</span>
          <TextInput type="number" min="0.01" step="0.01" value={purchaseCost} onChange={(event) => setPurchaseCost(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Salvage value</span>
          <TextInput type="number" min="0" step="0.01" value={salvageValue} onChange={(event) => setSalvageValue(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Useful life (months)</span>
          <TextInput type="number" min="1" step="1" value={usefulLifeMonths} onChange={(event) => setUsefulLifeMonths(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Source GRN (optional)</span>
          <TextInput value={sourceGrnNo} onChange={(event) => setSourceGrnNo(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Source PO (optional)</span>
          <TextInput value={sourcePoNo} onChange={(event) => setSourcePoNo(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Custodian</span>
          <TextInput value={custodian} onChange={(event) => setCustodian(event.target.value)} placeholder="Responsible team or person" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Location</span>
          <TextInput value={location} onChange={(event) => setLocation(event.target.value)} placeholder="Room / site" />
        </label>
      </form>
      <ErrorText message={error} />
    </Modal>
  );
}

function RunDepreciationModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [year, setYear] = useState(String(new Date().getFullYear()));
  const [month, setMonth] = useState(String(new Date().getMonth() + 1));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    setBusy(true);
    setError(null);
    try {
      const result = await unwrap<RunDepreciationResponse>(
        api.POST("/api/v1/finance/fixed-assets/depreciation/run", {
          body: { year: Number(year), month: Number(month) },
        }),
      );
      onDone(
        num(result.assetsProcessed) === 0
          ? `Depreciation for ${result.year}-${String(result.month).padStart(2, "0")} already posted — no new entries.`
          : `Depreciation run ${result.runNo} posted ${money(result.totalDepreciation)} across ${result.assetsProcessed} asset(s) for ${result.year}-${String(result.month).padStart(2, "0")}.`,
      );
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="Run monthly depreciation"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Posting…" : "Post depreciation"}
          </Button>
        </>
      }
    >
      <div className="grid grid-cols-2 gap-3">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Year</span>
          <TextInput type="number" min="2000" max="2100" step="1" value={year} onChange={(event) => setYear(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Month</span>
          <TextInput type="number" min="1" max="12" step="1" value={month} onChange={(event) => setMonth(event.target.value)} />
        </label>
      </div>
      <p className="text-xs text-muted">
        Straight-line depreciation is calculated per active asset (cost less salvage over useful life) and is idempotent per asset and period.
      </p>
      <ErrorText message={error} />
    </Modal>
  );
}

function CustodyModal({ asset, onClose, onDone }: { asset: FixedAssetResponse; onClose: () => void; onDone: (message: string) => void }) {
  const [custodian, setCustodian] = useState(asset.custodian ?? "");
  const [location, setLocation] = useState(asset.location ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!custodian.trim()) {
      setError("Custodian is required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const updated = await unwrap<FixedAssetResponse>(
        api.PATCH("/api/v1/finance/fixed-assets/{id}/custody", {
          params: { path: { id: asset.id } },
          body: { custodian: custodian.trim(), location: location.trim() || null },
        }),
      );
      onDone(`Custody of ${updated.assetNo} assigned to ${updated.custodian ?? "—"}${updated.location ? ` (${updated.location})` : ""}.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Assign custody — ${asset.assetNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Assign custody"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">{asset.name}</p>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Custodian</span>
        <TextInput value={custodian} onChange={(event) => setCustodian(event.target.value)} placeholder="Responsible team or person" />
      </label>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Location</span>
        <TextInput value={location} onChange={(event) => setLocation(event.target.value)} placeholder="Room / site" />
      </label>
      <ErrorText message={error} />
    </Modal>
  );
}

function DisposeModal({ asset, onClose, onDone }: { asset: FixedAssetResponse; onClose: () => void; onDone: (message: string) => void }) {
  const [proceeds, setProceeds] = useState("");
  const [reason, setReason] = useState("");
  const [disposalDate, setDisposalDate] = useState(todayIso());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!reason.trim()) {
      setError("Disposal reason is required.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const disposed = await unwrap<FixedAssetResponse>(
        api.POST("/api/v1/finance/fixed-assets/{id}/dispose", {
          params: { path: { id: asset.id } },
          body: { proceeds: Number(proceeds) || 0, reason: reason.trim(), disposalDate },
        }),
      );
      const gainLoss = num(disposed.gainLoss);
      onDone(
        `Asset ${disposed.assetNo} disposed for ${money(disposed.disposalProceeds ?? 0)} — ${gainLoss >= 0 ? "gain" : "loss"} ${money(Math.abs(gainLoss))}.`,
      );
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={`Dispose asset — ${asset.assetNo}`}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button variant="danger" onClick={() => void submit()} disabled={busy}>
            {busy ? "Disposing…" : "Dispose asset"}
          </Button>
        </>
      }
    >
      <p className="text-sm text-ink-2">
        {asset.name} · cost {money(asset.purchaseCost)} · NBV {money(asset.netBookValue)}
      </p>
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Proceeds</span>
          <TextInput type="number" min="0" step="0.01" value={proceeds} onChange={(event) => setProceeds(event.target.value)} placeholder="0.00" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Disposal date</span>
          <TextInput type="date" value={disposalDate} onChange={(event) => setDisposalDate(event.target.value)} />
        </label>
      </div>
      <label className="block text-sm">
        <span className="mb-1 block text-ink-2">Reason</span>
        <TextInput value={reason} onChange={(event) => setReason(event.target.value)} placeholder="Sale, scrap, trade-in…" />
      </label>
      <p className="text-xs text-muted">Disposal removes cost and accumulated depreciation from the GL and posts the gain or loss on disposal.</p>
      <ErrorText message={error} />
    </Modal>
  );
}
