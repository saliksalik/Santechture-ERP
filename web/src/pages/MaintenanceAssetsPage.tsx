import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type AssetResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { humanize, qty, statusTone } from "../lib/ops";

type OrderedAsset = { asset: AssetResponse; depth: number };

function buildHierarchy(assets: AssetResponse[]): OrderedAsset[] {
  const byId = new Map(assets.map((asset) => [asset.id, asset]));
  const children = new Map<string, AssetResponse[]>();
  const roots: AssetResponse[] = [];
  for (const asset of assets) {
    if (asset.parentId && byId.has(asset.parentId)) {
      const bucket = children.get(asset.parentId) ?? [];
      bucket.push(asset);
      children.set(asset.parentId, bucket);
    } else {
      roots.push(asset);
    }
  }
  const sortByCode = (list: AssetResponse[]) => [...list].sort((a, b) => a.code.localeCompare(b.code));
  const ordered: OrderedAsset[] = [];
  const visited = new Set<string>();
  function walk(asset: AssetResponse, depth: number) {
    if (visited.has(asset.id)) {
      return;
    }
    visited.add(asset.id);
    ordered.push({ asset, depth });
    for (const child of sortByCode(children.get(asset.id) ?? [])) {
      walk(child, depth + 1);
    }
  }
  for (const root of sortByCode(roots)) {
    walk(root, 0);
  }
  for (const asset of sortByCode(assets)) {
    if (!visited.has(asset.id)) {
      walk(asset, 0);
    }
  }
  return ordered;
}

export function MaintenanceAssetsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("maintenance.asset.manage") ||
    hasPermission("maintenance.workorder.read") ||
    hasPermission("maintenance.workorder.manage");
  if (!allowed) {
    return <NoAccess permission="maintenance.asset.manage" />;
  }
  return <AssetsContent />;
}

function AssetsContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("maintenance.asset.manage");
  const queryClient = useQueryClient();
  const [newOpen, setNewOpen] = useState(false);
  const [editAsset, setEditAsset] = useState<AssetResponse | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const assets = useQuery({
    queryKey: ["maintenance", "assets"],
    queryFn: () => unwrap<AssetResponse[]>(api.GET("/api/v1/maintenance/assets")),
  });

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["maintenance"] });
  }

  const assetList = assets.data ?? [];
  const ordered = buildHierarchy(assetList);
  const componentCount = assetList.filter((asset) => asset.type === "equipment" || asset.type === "component").length;

  return (
    <div className="space-y-5">
      <PageHeader
        title="Asset Register"
        subtitle="Hierarchical asset registry from region and site down to equipment and components, with CBM alert thresholds"
        actions={canManage ? <Button onClick={() => setNewOpen(true)}>New asset</Button> : undefined}
      />
      <ErrorText message={error} />
      <SuccessText message={success} />

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Asset hierarchy</h2>
            <p className="mt-0.5 text-xs text-muted">
              {assetList.length} asset{assetList.length === 1 ? "" : "s"} · {componentCount} machine{componentCount === 1 ? "" : "s"} tracked for reliability and CBM
            </p>
          </div>
          <Badge>{assetList.length} registered</Badge>
        </div>
        {assets.isLoading && <LoadingText />}
        {assets.isError && <ErrorText message={errorMessage(assets.error)} />}
        {assets.data && (
          <Table>
            <THead>
              <Th>Asset</Th>
              <Th>Type</Th>
              <Th>Criticality</Th>
              <Th>Status</Th>
              <Th>Parent</Th>
              <Th>Make / model / serial</Th>
              <Th className="text-right">Operating hrs</Th>
              <Th>CBM alert</Th>
              {canManage && <Th>Actions</Th>}
            </THead>
            <TBody>
              {ordered.length === 0 && <EmptyRow colSpan={canManage ? 9 : 8} message="No assets registered yet." />}
              {ordered.map(({ asset, depth }) => {
                const makeParts = [asset.manufacturer, asset.model, asset.serialNo].filter(Boolean);
                const cbm = asset.monitoredMetric
                  ? `${asset.monitoredMetric} ${asset.thresholdDirection === "below" ? "<" : ">"} ${qty(asset.alertThreshold ?? 0)}`
                  : "—";
                return (
                  <Tr key={asset.id}>
                    <Td>
                      <div style={{ paddingLeft: `${depth * 18}px` }}>
                        <div className="text-xs font-semibold text-ink">
                          {depth > 0 && <span className="mr-1 text-muted">└</span>}
                          <span className="font-mono">{asset.code}</span>
                        </div>
                        <div className="mt-0.5 text-[11px] text-muted">{asset.name}</div>
                      </div>
                    </Td>
                    <Td className="text-xs">{humanize(asset.type)}</Td>
                    <Td>
                      <Badge tone={asset.criticality === "high" ? "bad" : asset.criticality === "medium" ? "warn" : "neutral"}>
                        {humanize(asset.criticality)}
                      </Badge>
                    </Td>
                    <Td>
                      <Badge tone={statusTone(asset.status)}>{humanize(asset.status)}</Badge>
                    </Td>
                    <Td className="font-mono text-[11px] text-muted">{asset.parentCode ?? "—"}</Td>
                    <Td className="max-w-[200px] text-[11px] text-muted">{makeParts.length > 0 ? makeParts.join(" · ") : "—"}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{qty(asset.operatingHours)}</Td>
                    <Td className="whitespace-nowrap font-mono text-[11px] text-ink-2">{cbm}</Td>
                    {canManage && (
                      <Td>
                        <Button size="sm" variant="secondary" onClick={() => setEditAsset(asset)}>
                          Edit
                        </Button>
                      </Td>
                    )}
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
      </Card>

      {newOpen && (
        <AssetModal
          assets={assetList}
          onClose={() => setNewOpen(false)}
          onDone={(message) => {
            setNewOpen(false);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
      {editAsset && (
        <AssetModal
          assets={assetList}
          asset={editAsset}
          onClose={() => setEditAsset(null)}
          onDone={(message) => {
            setEditAsset(null);
            setSuccess(message);
            setError(null);
            invalidate();
          }}
        />
      )}
    </div>
  );
}

function AssetModal({
  assets,
  asset,
  onClose,
  onDone,
}: {
  assets: AssetResponse[];
  asset?: AssetResponse;
  onClose: () => void;
  onDone: (message: string) => void;
}) {
  const editing = Boolean(asset);
  const [code, setCode] = useState(asset?.code ?? "");
  const [name, setName] = useState(asset?.name ?? "");
  const [type, setType] = useState(asset?.type ?? "equipment");
  const [parentId, setParentId] = useState(asset?.parentId ?? "");
  const [criticality, setCriticality] = useState(asset?.criticality ?? "medium");
  const [status, setStatus] = useState(asset?.status ?? "operational");
  const [manufacturer, setManufacturer] = useState(asset?.manufacturer ?? "");
  const [model, setModel] = useState(asset?.model ?? "");
  const [serialNo, setSerialNo] = useState(asset?.serialNo ?? "");
  const [installedAt, setInstalledAt] = useState(asset?.installedAt?.slice(0, 10) ?? "");
  const [operatingHours, setOperatingHours] = useState(String(asset ? Number(asset.operatingHours) : 0));
  const [monitoredMetric, setMonitoredMetric] = useState(asset?.monitoredMetric ?? "");
  const [alertThreshold, setAlertThreshold] = useState(asset?.alertThreshold === null || asset?.alertThreshold === undefined ? "" : String(Number(asset.alertThreshold)));
  const [thresholdDirection, setThresholdDirection] = useState(asset?.thresholdDirection ?? "above");
  const [notes, setNotes] = useState(asset?.notes ?? "");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const parentOptions = assets.filter((item) => item.id !== asset?.id);
  const thresholdValue = alertThreshold.trim() === "" ? null : Number(alertThreshold);

  async function submit() {
    if (!editing && (!code.trim() || !name.trim())) {
      setError("Asset code and name are required.");
      return;
    }
    if (alertThreshold.trim() !== "" && !Number.isFinite(Number(alertThreshold))) {
      setError("Alert threshold must be a number.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      if (asset) {
        const updated = await unwrap<AssetResponse>(
          api.PATCH("/api/v1/maintenance/assets/{id}", {
            params: { path: { id: asset.id } },
            body: {
              criticality,
              status,
              operatingHours: Number(operatingHours || 0),
              monitoredMetric: monitoredMetric.trim() || null,
              alertThreshold: thresholdValue,
              thresholdDirection,
              notes: notes.trim() || null,
            },
          }),
        );
        onDone(`Asset ${updated.code} updated.`);
      } else {
        const created = await unwrap<AssetResponse>(
          api.POST("/api/v1/maintenance/assets", {
            body: {
              code: code.trim().toUpperCase(),
              name: name.trim(),
              type,
              parentId: parentId || null,
              criticality,
              status,
              manufacturer: manufacturer.trim() || null,
              model: model.trim() || null,
              serialNo: serialNo.trim() || null,
              installedAt: installedAt || null,
              operatingHours: Number(operatingHours || 0),
              monitoredMetric: monitoredMetric.trim() || null,
              alertThreshold: thresholdValue,
              thresholdDirection,
              notes: notes.trim() || null,
            },
          }),
        );
        onDone(`Asset ${created.code} created.`);
      }
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title={asset ? `Edit asset — ${asset.code}` : "New asset"}
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : asset ? "Save changes" : "Create asset"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        {!asset && (
          <>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Asset code</span>
              <TextInput value={code} onChange={(event) => setCode(event.target.value)} placeholder="e.g. EQ-TEST-01" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Asset name</span>
              <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. Test radio unit" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Asset type</span>
              <Select value={type} onChange={(event) => setType(event.target.value)}>
                <option value="region">Region</option>
                <option value="site">Site</option>
                <option value="tower">Tower</option>
                <option value="shelter">Shelter</option>
                <option value="equipment">Equipment</option>
                <option value="component">Component</option>
              </Select>
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Parent asset</span>
              <Select value={parentId} onChange={(event) => setParentId(event.target.value)}>
                <option value="">None (top-level)</option>
                {parentOptions.map((item) => (
                  <option key={item.id} value={item.id}>
                    {item.code} · {item.name}
                  </option>
                ))}
              </Select>
            </label>
          </>
        )}
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Criticality</span>
          <Select value={criticality} onChange={(event) => setCriticality(event.target.value)}>
            <option value="low">Low</option>
            <option value="medium">Medium</option>
            <option value="high">High</option>
          </Select>
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Asset status</span>
          <Select value={status} onChange={(event) => setStatus(event.target.value)}>
            <option value="operational">Operational</option>
            <option value="maintenance">Maintenance</option>
            <option value="down">Down</option>
            <option value="retired">Retired</option>
          </Select>
        </label>
        {!asset && (
          <>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Manufacturer</span>
              <TextInput value={manufacturer} onChange={(event) => setManufacturer(event.target.value)} />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Model</span>
              <TextInput value={model} onChange={(event) => setModel(event.target.value)} />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Serial number</span>
              <TextInput value={serialNo} onChange={(event) => setSerialNo(event.target.value)} />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Installed date</span>
              <TextInput type="date" value={installedAt} onChange={(event) => setInstalledAt(event.target.value)} />
            </label>
          </>
        )}
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Operating hours</span>
          <TextInput type="number" min="0" step="1" value={operatingHours} onChange={(event) => setOperatingHours(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Monitored metric</span>
          <TextInput value={monitoredMetric} onChange={(event) => setMonitoredMetric(event.target.value)} placeholder="e.g. temperature" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Alert threshold</span>
          <TextInput type="number" step="0.1" value={alertThreshold} onChange={(event) => setAlertThreshold(event.target.value)} placeholder="e.g. 75" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Threshold direction</span>
          <Select value={thresholdDirection} onChange={(event) => setThresholdDirection(event.target.value)}>
            <option value="above">Breach when above threshold</option>
            <option value="below">Breach when below threshold</option>
          </Select>
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Notes</span>
          <TextInput value={notes} onChange={(event) => setNotes(event.target.value)} placeholder="Optional asset notes" />
        </label>
      </div>
      <ErrorText message={error} />
    </Modal>
  );
}
