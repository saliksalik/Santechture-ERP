import { useQuery, useQueryClient } from "@tanstack/react-query";
import { QRCodeSVG } from "qrcode.react";
import { useState, type FormEvent } from "react";
import { useSearchParams } from "react-router";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, Select, SuccessText, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type LabelResponse,
  type ProductRouteResponse,
  type ReceiptResponse,
  type TraceUnitSummary,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, statusTone } from "../lib/ops";

export function TracePackingPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("trace.receipt.post") ||
    hasPermission("trace.label.print") ||
    hasPermission("trace.master.manage") ||
    hasPermission("trace.unit.read");
  if (!allowed) {
    return <NoAccess permission="trace.unit.read" />;
  }
  return <PackingContent />;
}

function PackingContent() {
  const { hasPermission } = useAuth();
  const canReceive = hasPermission("trace.receipt.post");
  const canCreate = hasPermission("trace.master.manage") || hasPermission("trace.receipt.post");
  const canPrint = hasPermission("trace.label.print");
  const queryClient = useQueryClient();
  const [searchParams] = useSearchParams();

  const [productCode, setProductCode] = useState("ITM-2000");
  const [declaredQuantity, setDeclaredQuantity] = useState("2");
  const [countedQuantity, setCountedQuantity] = useState("2");
  const [supplierName, setSupplierName] = useState("");
  const [location, setLocation] = useState("");
  const [receiveBusy, setReceiveBusy] = useState(false);
  const [receiveError, setReceiveError] = useState<string | null>(null);
  const [receipt, setReceipt] = useState<ReceiptResponse | null>(null);

  const [unitType, setUnitType] = useState("kit");
  const [unitProduct, setUnitProduct] = useState("ITM-7000");
  const [unitSerial, setUnitSerial] = useState("");
  const [unitChildren, setUnitChildren] = useState("");
  const [unitBusy, setUnitBusy] = useState(false);
  const [unitError, setUnitError] = useState<string | null>(null);
  const [unitSuccess, setUnitSuccess] = useState<string | null>(null);

  const [labelSerials, setLabelSerials] = useState(searchParams.get("serial") ?? "");
  const [labelReason, setLabelReason] = useState("");
  const [labelBusy, setLabelBusy] = useState(false);
  const [labelError, setLabelError] = useState<string | null>(null);
  const [labels, setLabels] = useState<LabelResponse[]>([]);

  const productRoutes = useQuery({
    queryKey: ["trace", "product-routes"],
    queryFn: () => unwrap<ProductRouteResponse[]>(api.GET("/api/v1/trace/product-routes")),
  });
  const units = useQuery({
    queryKey: ["trace", "units", "packing"],
    queryFn: () => unwrap<TraceUnitSummary[]>(api.GET("/api/v1/trace/units")),
    refetchInterval: 20_000,
  });

  const products = productRoutes.data ?? [];
  const unitList = units.data ?? [];

  function invalidate() {
    void queryClient.invalidateQueries({ queryKey: ["trace"] });
  }

  async function submitReceipt(event: FormEvent) {
    event.preventDefault();
    setReceiveBusy(true);
    setReceiveError(null);
    setReceipt(null);
    try {
      const created = await unwrap<ReceiptResponse>(
        api.POST("/api/v1/trace/receipts", {
          body: {
            cartonSerial: null,
            productCode,
            declaredQuantity: Number(declaredQuantity),
            countedQuantity: Number(countedQuantity),
            supplierName: supplierName.trim() || null,
            location: location.trim() || null,
            year: null,
          },
        }),
      );
      setReceipt(created);
      setLabelSerials(created.children.map((child) => child.serial).join(", "));
      invalidate();
    } catch (caught) {
      setReceiveError(errorMessage(caught));
    } finally {
      setReceiveBusy(false);
    }
  }

  async function submitUnit(event: FormEvent) {
    event.preventDefault();
    setUnitBusy(true);
    setUnitError(null);
    setUnitSuccess(null);
    try {
      const children = unitChildren
        .split(",")
        .map((item) => item.trim().toUpperCase())
        .filter((item) => item.length > 0);
      const created = await unwrap<TraceUnitSummary>(
        api.POST("/api/v1/trace/units", {
          body: {
            unitType,
            serial: unitSerial.trim() || null,
            productCode: unitProduct || null,
            year: null,
            childSerials: children.length > 0 ? children : null,
          },
        }),
      );
      setUnitSuccess(
        `${humanize(created.unitType)} ${created.serial} created at ${humanize(created.stageCode)} (${statusTone(created.status) === "good" ? "ready" : humanize(created.status)}).`,
      );
      setUnitSerial("");
      setUnitChildren("");
      invalidate();
    } catch (caught) {
      setUnitError(errorMessage(caught));
    } finally {
      setUnitBusy(false);
    }
  }

  async function submitLabels(event: FormEvent) {
    event.preventDefault();
    const serials = labelSerials
      .split(",")
      .map((item) => item.trim().toUpperCase())
      .filter((item) => item.length > 0);
    if (serials.length === 0) {
      setLabelError("Enter at least one serial.");
      return;
    }
    setLabelBusy(true);
    setLabelError(null);
    setLabels([]);
    try {
      const printed = await unwrap<LabelResponse[]>(
        api.POST("/api/v1/trace/labels", {
          body: { serials, reason: labelReason.trim() || null },
        }),
      );
      setLabels(printed);
      setLabelReason("");
      invalidate();
    } catch (caught) {
      setLabelError(errorMessage(caught));
    } finally {
      setLabelBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Serials & Packing"
        subtitle="Receive supplier cartons, provision serialised units, pack child serials and print QR labels (T1|type|year|seq|check)"
      />

      <div className="grid gap-5 xl:grid-cols-2">
        {canReceive && (
          <Card title="Receive supplier carton">
            <p className="mb-3 text-xs text-muted">
              Generates a carton serial (CTN) with counted device children (DV) at RECEIVING. A declared vs counted mismatch raises an open quantity_mismatch exception.
            </p>
            <form className="grid gap-3 sm:grid-cols-2" onSubmit={submitReceipt}>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Product</span>
                <Select value={productCode} onChange={(event) => setProductCode(event.target.value)}>
                  {products.length === 0 && <option value="ITM-2000">ITM-2000</option>}
                  {products.map((link) => (
                    <option key={link.id} value={link.productCode}>
                      {link.productCode} · {link.productName}
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Supplier</span>
                <TextInput value={supplierName} onChange={(event) => setSupplierName(event.target.value)} placeholder="Supplier name (optional)" />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Declared quantity</span>
                <TextInput type="number" min="1" step="1" value={declaredQuantity} onChange={(event) => setDeclaredQuantity(event.target.value)} />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Counted quantity</span>
                <TextInput type="number" min="0" step="1" value={countedQuantity} onChange={(event) => setCountedQuantity(event.target.value)} />
              </label>
              <label className="block text-sm sm:col-span-2">
                <span className="mb-1 block text-ink-2">Location</span>
                <TextInput value={location} onChange={(event) => setLocation(event.target.value)} placeholder="Dock / receiving bay" />
              </label>
              <div className="sm:col-span-2">
                <Button type="submit" disabled={receiveBusy}>
                  {receiveBusy ? "Receiving…" : "Receive carton"}
                </Button>
              </div>
            </form>
            <div className="mt-3 space-y-3">
              <ErrorText message={receiveError} />
              {receipt && (
                <div className="rounded-md border border-line bg-paper/60 p-3 text-xs">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="font-mono text-sm font-semibold text-ink">{receipt.cartonSerial}</span>
                    <Badge tone={receipt.hasDiscrepancy ? "bad" : "good"}>
                      {receipt.hasDiscrepancy ? `Discrepancy · ${receipt.exceptionNo}` : "Count matches"}
                    </Badge>
                    <Badge tone="neutral">{humanize(receipt.stageCode)}</Badge>
                  </div>
                  <p className="mt-1.5 text-[11px] text-muted">
                    {receipt.productCode} {receipt.productName ? `· ${receipt.productName}` : ""} · declared {receipt.declaredQuantity}, counted {receipt.countedQuantity} · payload{" "}
                    <span className="font-mono text-ink-2">{receipt.cartonPayload}</span>
                  </p>
                  <div className="mt-2">
                    <Table>
                      <THead>
                        <Th>Child serial</Th>
                        <Th>Payload</Th>
                        <Th>Status</Th>
                        <Th>Label</Th>
                      </THead>
                      <TBody>
                        {receipt.children.map((child) => (
                          <Tr key={child.id}>
                            <Td className="font-mono text-[11px] font-semibold text-ink">{child.serial}</Td>
                            <Td className="font-mono text-[10px] text-muted">{child.serialPayload}</Td>
                            <Td>
                              <Badge tone={statusTone(child.status)}>{humanize(child.status)}</Badge>
                            </Td>
                            <Td>
                              <Button size="sm" variant="ghost" onClick={() => setLabelSerials(child.serial)}>
                                Use serial
                              </Button>
                            </Td>
                          </Tr>
                        ))}
                      </TBody>
                    </Table>
                  </div>
                </div>
              )}
            </div>
          </Card>
        )}

        {canCreate && (
          <Card title="Provision a unit">
            <p className="mb-3 text-xs text-muted">
              Creates a serialised kit, crate, carton, pallet or device at the first route stage. Optionally pack existing child serials at the same stage.
            </p>
            <form className="grid gap-3 sm:grid-cols-2" onSubmit={submitUnit}>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Unit type</span>
                <Select value={unitType} onChange={(event) => setUnitType(event.target.value)}>
                  <option value="kit">Kit</option>
                  <option value="device">Device</option>
                  <option value="carton">Carton</option>
                  <option value="crate">Crate</option>
                  <option value="pallet_out">Pallet out</option>
                  <option value="pallet_in">Pallet in</option>
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Product</span>
                <Select value={unitProduct} onChange={(event) => setUnitProduct(event.target.value)}>
                  <option value="">No product (container)</option>
                  {products.map((link) => (
                    <option key={link.id} value={link.productCode}>
                      {link.productCode} · {link.productName}
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Serial (optional)</span>
                <TextInput value={unitSerial} onChange={(event) => setUnitSerial(event.target.value)} placeholder="Auto-generated when blank" />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Pack child serials (optional)</span>
                <TextInput value={unitChildren} onChange={(event) => setUnitChildren(event.target.value)} placeholder="DV-2026-000001, DV-2026-000002" />
              </label>
              <div className="sm:col-span-2">
                <Button type="submit" disabled={unitBusy}>
                  {unitBusy ? "Creating…" : "Create unit"}
                </Button>
              </div>
            </form>
            <div className="mt-3 space-y-2">
              <ErrorText message={unitError} />
              <SuccessText message={unitSuccess} />
            </div>
          </Card>
        )}
      </div>

      <Card title="Label & QR print">
        {!canPrint && (
          <p className="mb-3 rounded-md border border-warn/30 bg-warn-soft px-3 py-2 text-xs text-warn">
            Your role can view serials but needs trace.label.print to print labels.
          </p>
        )}
        <form className="grid gap-3 sm:grid-cols-[2fr_1fr_auto]" onSubmit={submitLabels}>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Serials (comma separated)</span>
            <TextInput value={labelSerials} onChange={(event) => setLabelSerials(event.target.value)} placeholder="DV-2026-000001, CTN-2026-000001" />
          </label>
          <label className="block text-sm">
            <span className="mb-1 block text-ink-2">Reprint reason (required for reprints)</span>
            <TextInput value={labelReason} onChange={(event) => setLabelReason(event.target.value)} placeholder="e.g. Label damaged" />
          </label>
          <div className="flex items-end">
            <Button type="submit" disabled={labelBusy || !canPrint}>
              {labelBusy ? "Printing…" : "Print labels"}
            </Button>
          </div>
        </form>
        <div className="mt-3 space-y-2">
          <ErrorText message={labelError} />
        </div>
        {labels.length > 0 && (
          <div className="mt-4 grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
            {labels.map((label) => (
              <div key={label.serial} className="rounded-lg border border-line bg-paper/50 p-4">
                <div className="flex items-start justify-between gap-2">
                  <div>
                    <div className="font-mono text-sm font-semibold text-ink">{label.serial}</div>
                    <div className="mt-0.5 text-[11px] text-muted">
                      {humanize(label.unitType)} · {label.unitName}
                    </div>
                  </div>
                  <div className="flex flex-col items-end gap-1">
                    <Badge tone={label.isReprint ? "warn" : "good"}>{label.isReprint ? `Reprint #${label.printCount}` : "Printed"}</Badge>
                  </div>
                </div>
                <div className="mt-3 flex items-center gap-3">
                  <div className="rounded-md bg-white p-2 shadow-sm">
                    <QRCodeSVG value={label.qrText} size={104} level="M" />
                  </div>
                  <div className="min-w-0 text-[11px] text-muted">
                    <div className="font-semibold text-ink-2">QR payload</div>
                    <div className="mt-1 break-all font-mono text-[10px] text-ink-2">{label.payload}</div>
                    <div className="mt-1.5">{formatDateTime(label.printedAt)}</div>
                  </div>
                </div>
              </div>
            ))}
          </div>
        )}
      </Card>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Serialised units</h2>
            <p className="mt-0.5 text-xs text-muted">Latest 300 units across cartons, devices, kits, crates and pallets</p>
          </div>
          <Badge>{unitList.length} units</Badge>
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
              <Th className="text-right">Labels</Th>
            </THead>
            <TBody>
              {unitList.length === 0 && <EmptyRow colSpan={7} message="No units yet — receive a carton or provision a unit." />}
              {unitList.slice(0, 60).map((unit) => (
                <Tr key={unit.id}>
                  <Td>
                    <div className="font-mono text-xs font-semibold text-ink">{unit.serial}</div>
                    <div className="mt-0.5 text-[10px] text-muted">{formatDateTime(unit.stageEnteredAt)}</div>
                  </Td>
                  <Td className="text-xs">
                    <div>{humanize(unit.unitType)}</div>
                    <div className="mt-0.5 text-[11px] text-muted">{unit.productName ?? unit.productCode ?? "—"}</div>
                  </Td>
                  <Td className="text-xs">{humanize(unit.stageCode)}</Td>
                  <Td>
                    <Badge tone={statusTone(unit.status)}>{humanize(unit.status)}</Badge>
                  </Td>
                  <Td className="font-mono text-[11px] text-ink-2">{unit.parentSerial ?? "—"}</Td>
                  <Td className="font-mono text-[11px] text-ink-2">{unit.assetTag ?? "—"}</Td>
                  <Td className="text-right text-xs">{unit.labelPrintCount}</Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>
    </div>
  );
}
