import { useQuery } from "@tanstack/react-query";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Card, ErrorText, LoadingText, PageHeader, StatCard } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type ReliabilityResponse,
  type SensorReadingResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, qty, statusTone } from "../lib/ops";

export function MachineHealthPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("maintenance.workorder.read") ||
    hasPermission("maintenance.workorder.manage") ||
    hasPermission("maintenance.asset.manage");
  if (!allowed) {
    return <NoAccess permission="maintenance.workorder.read" />;
  }
  return <HealthContent />;
}

function HealthContent() {
  const reliability = useQuery({
    queryKey: ["maintenance", "reliability"],
    queryFn: () => unwrap<ReliabilityResponse>(api.GET("/api/v1/maintenance/reliability")),
    refetchInterval: 20_000,
  });
  const readings = useQuery({
    queryKey: ["maintenance", "sensor-readings"],
    queryFn: () => unwrap<SensorReadingResponse[]>(api.GET("/api/v1/maintenance/sensor-readings")),
    refetchInterval: 20_000,
  });

  const r = reliability.data;
  const assetRows = r?.assets ?? [];
  const readingRows = readings.data ?? [];
  const breachedCount = readingRows.filter((reading) => reading.breached).length;

  return (
    <div className="space-y-5">
      <PageHeader
        title="Machine Health"
        subtitle="Reliability metrics (MTBF, MTTR, availability, PM compliance) and CBM-lite sensor telemetry with automatic work-order escalation"
      />

      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">
        <StatCard
          label="Average availability"
          value={r ? `${num(r.averageAvailabilityPercent).toFixed(1)}%` : "-"}
          hint="Across equipment and components"
          hintTone={r && num(r.averageAvailabilityPercent) < 95 ? "warn" : "good"}
        />
        <StatCard
          label="PM compliance"
          value={r ? `${num(r.preventiveCompliancePercent).toFixed(1)}%` : "-"}
          hint="Preventive work orders completed on time"
          hintTone={r && num(r.preventiveCompliancePercent) < 90 ? "warn" : "good"}
        />
        <StatCard
          label="Open work orders"
          value={r ? String(r.openWorkOrders) : "-"}
          hint="Open or in progress"
          hintTone={r && num(r.openWorkOrders) > 0 ? "warn" : "good"}
        />
        <StatCard
          label="Total breakdowns"
          value={r ? String(r.totalBreakdowns) : "-"}
          hint="All recorded breakdown work orders"
          hintTone={r && num(r.totalBreakdowns) > 0 ? "warn" : "good"}
        />
        <StatCard label="Maintenance cost" value={r ? money(r.totalMaintenanceCost) : "-"} hint="Parts issued + labour captured" />
      </div>

      <Card>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-[15px] font-semibold text-ink">Asset reliability</h2>
            <p className="mt-0.5 text-xs text-muted">
              MTBF = operating hours / breakdowns · MTTR = downtime hours / breakdowns · availability = MTBF / (MTBF + MTTR)
            </p>
          </div>
          <Badge>{assetRows.length} asset{assetRows.length === 1 ? "" : "s"}</Badge>
        </div>
        {reliability.isLoading && <LoadingText />}
        {reliability.isError && <ErrorText message={errorMessage(reliability.error)} />}
        {r && (
          <Table>
            <THead>
              <Th>Asset</Th>
              <Th>Type / criticality</Th>
              <Th>Status</Th>
              <Th className="text-right">Operating hrs</Th>
              <Th className="text-right">Breakdowns</Th>
              <Th className="text-right">Downtime hrs</Th>
              <Th className="text-right">MTBF</Th>
              <Th className="text-right">MTTR</Th>
              <Th className="text-right">Availability</Th>
              <Th className="text-right">PM compliance</Th>
              <Th className="text-right">Maint. cost</Th>
              <Th className="text-right">Open WOs</Th>
            </THead>
            <TBody>
              {assetRows.length === 0 && <EmptyRow colSpan={12} message="No assets registered yet." />}
              {assetRows.map((row) => {
                const availability = num(row.availabilityPercent);
                const compliance = num(row.preventiveCompliancePercent);
                return (
                  <Tr key={row.assetId}>
                    <Td>
                      <div className="text-xs font-semibold text-ink">{row.assetName}</div>
                      <div className="mt-0.5 font-mono text-[11px] text-muted">{row.assetCode}</div>
                    </Td>
                    <Td className="text-xs text-ink-2">
                      <div>{humanize(row.type)}</div>
                      <div className="mt-0.5 text-[11px] text-muted">{humanize(row.criticality)} criticality</div>
                    </Td>
                    <Td>
                      <Badge tone={statusTone(row.status)}>{humanize(row.status)}</Badge>
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs">{qty(row.operatingHours)}</Td>
                    <Td className={`whitespace-nowrap text-right text-xs font-semibold ${num(row.breakdowns) > 0 ? "text-danger" : "text-ink"}`}>
                      {row.breakdowns}
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs">{qty(row.downtimeHours)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{row.mtbfHours === null ? "-" : `${qty(row.mtbfHours)} h`}</Td>
                    <Td className="whitespace-nowrap text-right text-xs">{qty(row.mttrHours)} h</Td>
                    <Td className={`whitespace-nowrap text-right text-xs font-semibold ${availability >= 99 ? "text-success" : availability >= 95 ? "text-warn" : "text-danger"}`}>
                      {availability.toFixed(1)}%
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs">
                      <span className={compliance >= 90 ? "text-ink" : "text-warn"}>{compliance.toFixed(1)}%</span>
                      <div className="mt-0.5 text-[11px] text-muted">
                        {row.preventiveOnTime}/{row.preventiveTotal} on time
                      </div>
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs">{money(row.maintenanceCost)}</Td>
                    <Td className="whitespace-nowrap text-right text-xs font-semibold">{row.openWorkOrders}</Td>
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
      </Card>

      <div className="grid gap-5 xl:grid-cols-3">
        <Card className="xl:col-span-2">
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Condition-based monitoring readings</h2>
              <p className="mt-0.5 text-xs text-muted">Threshold breaches automatically raise a high-priority corrective work order</p>
            </div>
            <Badge tone={breachedCount > 0 ? "bad" : "neutral"}>{breachedCount} breach{breachedCount === 1 ? "" : "es"}</Badge>
          </div>
          {readings.isLoading && <LoadingText />}
          {readings.isError && <ErrorText message={errorMessage(readings.error)} />}
          {readings.data && (
            <Table>
              <THead>
                <Th>Asset</Th>
                <Th>Metric</Th>
                <Th className="text-right">Reading</Th>
                <Th className="text-right">Threshold</Th>
                <Th>Status</Th>
                <Th>Work order</Th>
                <Th>Recorded</Th>
              </THead>
              <TBody>
                {readingRows.length === 0 && <EmptyRow colSpan={7} message="No sensor readings received yet." />}
                {readingRows.map((reading) => (
                  <Tr key={reading.id}>
                    <Td>
                      <div className="text-xs font-medium text-ink">{reading.assetName}</div>
                      <div className="mt-0.5 font-mono text-[11px] text-muted">{reading.assetCode}</div>
                    </Td>
                    <Td className="font-mono text-xs">{reading.metric}</Td>
                    <Td className={`whitespace-nowrap text-right text-xs font-semibold ${reading.breached ? "text-danger" : "text-ink"}`}>
                      {qty(reading.value)}
                      {reading.unit ? ` ${reading.unit}` : ""}
                    </Td>
                    <Td className="whitespace-nowrap text-right text-xs text-muted">
                      {reading.threshold === null
                        ? "-"
                        : `${reading.direction === "below" ? "<" : ">"} ${qty(reading.threshold)}`}
                    </Td>
                    <Td>
                      <Badge tone={reading.breached ? "bad" : "good"}>{reading.breached ? "Breached" : "Normal"}</Badge>
                    </Td>
                    <Td className="font-mono text-[11px] text-ink-2">{reading.workOrderNo ?? "-"}</Td>
                    <Td className="whitespace-nowrap text-[11px] text-muted">{formatDateTime(reading.recordedAt)}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
        </Card>

        <Card>
          <h2 className="text-[15px] font-semibold text-ink">CBM device ingestion</h2>
          <p className="mt-0.5 text-xs text-muted">Lite sensor gateway endpoint for IoT devices and edge gateways</p>
          <div className="mt-3 space-y-2 rounded-md border border-line bg-paper/60 p-3 font-mono text-[11px] leading-relaxed text-ink-2">
            <div>
              <span className="font-semibold text-teal">POST</span> /api/v1/maintenance/sensor-readings
            </div>
            <div>X-Api-Key: &lt;device key with scope maintenance.sensor&gt;</div>
            <div className="text-muted">
              {`{ "assetCode": "EQ-GNB-42", "metric": "temperature", "value": 82, "unit": "C" }`}
            </div>
          </div>
          <ul className="mt-3 space-y-1.5 text-xs text-muted">
            <li>The asset must match on assetCode or assetId.</li>
            <li>A reading breaches when its metric equals the asset's monitored metric and crosses the alert threshold in the configured direction.</li>
            <li>Each breach raises a high-priority corrective work order sourced from the sensor with failure code CBM.</li>
          </ul>
        </Card>
      </div>
    </div>
  );
}
