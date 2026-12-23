import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type ItemResponse, type WarehouseNode } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { flattenLocations } from "../lib/inventory";
import { humanize, money, qty } from "../lib/ops";

export function InventoryMastersPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("inventory.master.manage")) {
    return <NoAccess permission="inventory.master.manage" />;
  }
  return <MastersContent />;
}

function MastersContent() {
  const queryClient = useQueryClient();
  const [itemOpen, setItemOpen] = useState(false);
  const [notice, setNotice] = useState<string | null>(null);

  const items = useQuery({
    queryKey: ["inventory", "items"],
    queryFn: () => unwrap<ItemResponse[]>(api.GET("/api/v1/inventory/items")),
  });
  const locations = useQuery({
    queryKey: ["inventory", "locations"],
    queryFn: () => unwrap<WarehouseNode[]>(api.GET("/api/v1/inventory/locations")),
  });

  // Location form
  const [kind, setKind] = useState<"warehouse" | "store" | "bin">("warehouse");
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [warehouseId, setWarehouseId] = useState("");
  const [storeId, setStoreId] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const warehouses = locations.data ?? [];
  const { stores, bins } = flattenLocations(locations.data);

  function refresh() {
    void queryClient.invalidateQueries({ queryKey: ["inventory", "items"] });
    void queryClient.invalidateQueries({ queryKey: ["inventory", "locations"] });
  }

  async function createLocation() {
    if (!code.trim() || !name.trim()) {
      setError("Code and name are required.");
      return;
    }
    if (kind === "store" && !warehouseId) {
      setError("Select a warehouse for the new store.");
      return;
    }
    if (kind === "bin" && !storeId) {
      setError("Select a store for the new bin.");
      return;
    }
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      if (kind === "warehouse") {
        await unwrap(api.POST("/api/v1/inventory/warehouses", { body: { code: code.trim(), name: name.trim() } }));
      } else if (kind === "store") {
        await unwrap(api.POST("/api/v1/inventory/stores", { body: { warehouseId, code: code.trim(), name: name.trim() } }));
      } else {
        await unwrap(api.POST("/api/v1/inventory/bins", { body: { storeId, code: code.trim(), name: name.trim() } }));
      }
      setNotice(`${humanize(kind)} ${code.trim().toUpperCase()} created.`);
      setCode("");
      setName("");
      refresh();
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Item & Location Masters"
        subtitle="Items with UOM conversion and three-way match tolerances, plus warehouses, stores and bins"
        actions={<Button onClick={() => setItemOpen(true)}>New item</Button>}
      />
      {notice && <SuccessText message={notice} />}

      <Card title="Items">
        {items.isLoading && <LoadingText />}
        {items.isError && <ErrorText message={errorMessage(items.error)} />}
        {items.data && (
          <Table>
            <THead>
              <Th>Item</Th>
              <Th>Category</Th>
              <Th>UOM</Th>
              <Th className="text-right">Std cost</Th>
              <Th>Tolerances</Th>
              <Th className="text-right">Min / Safety / Max</Th>
              <Th>Status</Th>
            </THead>
            <TBody>
              {items.data.length === 0 && <EmptyRow colSpan={7} message="No items defined yet." />}
              {items.data.map((item) => (
                <Tr key={item.id}>
                  <Td>
                    <div className="font-mono text-xs font-semibold">{item.code}</div>
                    <div className="font-medium">{item.name}</div>
                  </Td>
                  <Td>
                    <Badge>{humanize(item.category)}</Badge>
                  </Td>
                  <Td className="text-xs">
                    <div>{item.uom}</div>
                    <div className="text-muted">
                      Buy {item.purchaseUom} × {qty(item.uomConversion)}
                    </div>
                  </Td>
                  <Td className="text-right font-mono">{money(item.standardCost)}</Td>
                  <Td className="text-xs">
                    <div>Price ±{item.priceTolerancePercent}%</div>
                    <div className="text-muted">Qty ±{item.quantityTolerancePercent}%</div>
                  </Td>
                  <Td className="text-right font-mono text-xs">
                    {qty(item.minStock)} / {qty(item.safetyStock)} / {qty(item.maxStock)}
                  </Td>
                  <Td>
                    <Badge tone={item.isActive ? "good" : "neutral"}>{item.isActive ? "Active" : "Inactive"}</Badge>
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      <div className="grid gap-5 xl:grid-cols-[1fr_340px]">
        <Card title="Warehouses, stores & bins">
          {locations.isLoading && <LoadingText />}
          {locations.isError && <ErrorText message={errorMessage(locations.error)} />}
          {locations.data && (
            <div className="space-y-4">
              {warehouses.length === 0 && <p className="text-sm text-muted">No warehouses configured yet.</p>}
              {warehouses.map((warehouse) => (
                <div key={warehouse.id} className="rounded-xl border border-line p-4">
                  <div className="flex items-center gap-2">
                    <span className="font-mono text-xs font-semibold">{warehouse.code}</span>
                    <span className="font-medium">{warehouse.name}</span>
                    <Badge>Warehouse</Badge>
                  </div>
                  <div className="mt-3 grid gap-3 sm:grid-cols-2">
                    {warehouse.stores.map((store) => (
                      <div key={store.id} className="rounded-lg border border-line bg-paper/60 p-3">
                        <div className="flex items-center gap-2 text-sm">
                          <span className="font-mono text-xs font-semibold">{store.code}</span>
                          <span>{store.name}</span>
                        </div>
                        <div className="mt-2 flex flex-wrap gap-1.5">
                          {store.bins.length === 0 && <span className="text-xs text-muted">No bins yet</span>}
                          {store.bins.map((bin) => (
                            <span key={bin.id} className="rounded-md border border-line bg-card px-2 py-0.5 font-mono text-[11px]" title={bin.name}>
                              {bin.code}
                            </span>
                          ))}
                        </div>
                      </div>
                    ))}
                  </div>
                </div>
              ))}
              <p className="text-xs text-muted">
                {stores.length} store(s) and {bins.length} bin(s) across {warehouses.length} warehouse(s).
              </p>
            </div>
          )}
        </Card>

        <Card title="Add location">
          <div className="space-y-3">
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Type</span>
              <Select value={kind} onChange={(event) => setKind(event.target.value as "warehouse" | "store" | "bin")}>
                <option value="warehouse">Warehouse</option>
                <option value="store">Store</option>
                <option value="bin">Bin</option>
              </Select>
            </label>
            {kind === "store" && (
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Warehouse</span>
                <Select value={warehouseId} onChange={(event) => setWarehouseId(event.target.value)}>
                  <option value="">Select warehouse…</option>
                  {warehouses.map((warehouse) => (
                    <option key={warehouse.id} value={warehouse.id}>
                      {warehouse.code} · {warehouse.name}
                    </option>
                  ))}
                </Select>
              </label>
            )}
            {kind === "bin" && (
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Store</span>
                <Select value={storeId} onChange={(event) => setStoreId(event.target.value)}>
                  <option value="">Select store…</option>
                  {stores.map((store) => (
                    <option key={store.id} value={store.id}>
                      {store.code} · {store.name}
                    </option>
                  ))}
                </Select>
              </label>
            )}
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Code</span>
              <TextInput value={code} onChange={(event) => setCode(event.target.value.toUpperCase())} placeholder="e.g. BIN-A3" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Name</span>
              <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. Rack A3" />
            </label>
            <ErrorText message={error} />
            <Button onClick={() => void createLocation()} disabled={busy} className="w-full">
              {busy ? "Saving…" : `Add ${kind}`}
            </Button>
          </div>
        </Card>
      </div>

      {itemOpen && (
        <NewItemModal
          onClose={() => setItemOpen(false)}
          onDone={(message) => {
            setItemOpen(false);
            setNotice(message);
            refresh();
          }}
        />
      )}
    </div>
  );
}

function NewItemModal({ onClose, onDone }: { onClose: () => void; onDone: (message: string) => void }) {
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [category, setCategory] = useState("general");
  const [uom, setUom] = useState("EA");
  const [purchaseUom, setPurchaseUom] = useState("");
  const [uomConversion, setUomConversion] = useState("1");
  const [standardCost, setStandardCost] = useState("");
  const [priceTolerance, setPriceTolerance] = useState("2");
  const [quantityTolerance, setQuantityTolerance] = useState("0");
  const [minStock, setMinStock] = useState("0");
  const [maxStock, setMaxStock] = useState("0");
  const [safetyStock, setSafetyStock] = useState("0");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit() {
    if (!code.trim() || !name.trim()) {
      setError("Code and name are required.");
      return;
    }
    const parsedCost = Number(standardCost);
    if (!Number.isFinite(parsedCost) || parsedCost < 0) {
      setError("Standard cost must be a non-negative number.");
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const created = await unwrap<ItemResponse>(
        api.POST("/api/v1/inventory/items", {
          body: {
            code: code.trim(),
            name: name.trim(),
            category: category.trim() || "general",
            uom: uom.trim() || "EA",
            purchaseUom: purchaseUom.trim() || uom.trim() || "EA",
            uomConversion: Number(uomConversion) || 1,
            standardCost: parsedCost,
            priceTolerancePercent: Number(priceTolerance) || 0,
            quantityTolerancePercent: Number(quantityTolerance) || 0,
            minStock: Number(minStock) || 0,
            maxStock: Number(maxStock) || 0,
            safetyStock: Number(safetyStock) || 0,
          },
        }),
      );
      onDone(`Item ${created.code} · ${created.name} created.`);
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal
      open
      title="New item"
      onClose={onClose}
      footer={
        <>
          <Button variant="secondary" onClick={onClose}>
            Cancel
          </Button>
          <Button onClick={() => void submit()} disabled={busy}>
            {busy ? "Saving…" : "Create item"}
          </Button>
        </>
      }
    >
      <div className="grid gap-3 sm:grid-cols-2">
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Item code</span>
          <TextInput value={code} onChange={(event) => setCode(event.target.value.toUpperCase())} placeholder="ITM-7000" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Category</span>
          <TextInput value={category} onChange={(event) => setCategory(event.target.value)} placeholder="equipment" />
        </label>
        <label className="block text-sm sm:col-span-2">
          <span className="mb-1 block text-ink-2">Name</span>
          <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="Item description" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Base UOM</span>
          <TextInput value={uom} onChange={(event) => setUom(event.target.value.toUpperCase())} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Purchase UOM</span>
          <TextInput value={purchaseUom} onChange={(event) => setPurchaseUom(event.target.value.toUpperCase())} placeholder="Same as base" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">UOM conversion</span>
          <TextInput type="number" min="0.0001" step="0.01" value={uomConversion} onChange={(event) => setUomConversion(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Standard cost</span>
          <TextInput type="number" min="0" step="0.01" value={standardCost} onChange={(event) => setStandardCost(event.target.value)} placeholder="0.00" />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Price tolerance %</span>
          <TextInput type="number" min="0" step="0.1" value={priceTolerance} onChange={(event) => setPriceTolerance(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Quantity tolerance %</span>
          <TextInput type="number" min="0" step="0.1" value={quantityTolerance} onChange={(event) => setQuantityTolerance(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Minimum stock</span>
          <TextInput type="number" min="0" step="0.01" value={minStock} onChange={(event) => setMinStock(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Maximum stock</span>
          <TextInput type="number" min="0" step="0.01" value={maxStock} onChange={(event) => setMaxStock(event.target.value)} />
        </label>
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Safety stock</span>
          <TextInput type="number" min="0" step="0.01" value={safetyStock} onChange={(event) => setSafetyStock(event.target.value)} />
        </label>
      </div>
      <p className="text-xs text-muted">Price and quantity tolerances drive the three-way match hold rules for invoices on this item.</p>
      <ErrorText message={error} />
    </Modal>
  );
}
