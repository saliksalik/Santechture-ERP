import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, StatCard, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type QualityAnalyticsResponse,
  type SampleSizeResponse,
  type SamplingPlanResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { num, percent } from "../lib/ops";

export function QualityAnalyticsPage() {
  const { hasPermission } = useAuth();
  const allowed =
    hasPermission("quality.analytics.read") ||
    hasPermission("quality.ncm.manage") ||
    hasPermission("quality.inspection.record") ||
    hasPermission("quality.master.manage");
  if (!allowed) {
    return <NoAccess permission="quality.analytics.read" />;
  }
  return <AnalyticsContent />;
}

function AnalyticsContent() {
  const [lotSize, setLotSize] = useState("120");
  const [sampleLookup, setSampleLookup] = useState<SampleSizeResponse | null>(null);
  const [lookupBusy, setLookupBusy] = useState(false);
  const [lookupError, setLookupError] = useState<string | null>(null);

  const analytics = useQuery({
    queryKey: ["quality", "analytics"],
    queryFn: () => unwrap<QualityAnalyticsResponse>(api.GET("/api/v1/quality/analytics")),
    refetchInterval: 30_000,
  });
  const plans = useQuery({
    queryKey: ["quality", "sampling-plans"],
    queryFn: () => unwrap<SamplingPlanResponse[]>(api.GET("/api/v1/quality/sampling-plans")),
  });

  async function lookupSampleSize(event: FormEvent) {
    event.preventDefault();
    setLookupBusy(true);
    setLookupError(null);
    setSampleLookup(null);
    try {
      const result = await unwrap<SampleSizeResponse>(
        api.GET("/api/v1/quality/sampling-plans/sample-size", { params: { query: { lotSize: Number(lotSize) } } }),
      );
      setSampleLookup(result);
    } catch (caught) {
      setLookupError(errorMessage(caught));
    } finally {
      setLookupBusy(false);
    }
  }

  const data = analytics.data;
  const pareto = data?.pareto ?? [];
  const trend = data?.trend ?? [];
  const maxPareto = Math.max(1, ...pareto.map((row) => num(row.count)));
  const maxTrend = Math.max(1, ...trend.map((row) => Math.max(num(row.inspections), num(row.failed), num(row.ncms))));
  const planList = plans.data ?? [];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Quality Analytics"
        subtitle="Inspection pass rate, NCM/CAPA closure, defect Pareto and 14-day quality trend"
      />

      {analytics.isLoading && <LoadingText />}
      {analytics.isError && <ErrorText message={errorMessage(analytics.error)} />}

      {data && (
        <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
          <StatCard label="Inspections" value={String(data.inspectionsTotal)} hint={`${data.inspectionsPassed} accepted`} />
          <StatCard
            label="Pass rate"
            value={percent(data.passRatePercent)}
            hint="Accepted dispositions / all inspections"
            hintTone={num(data.passRatePercent) >= 90 ? "good" : "warn"}
          />
          <StatCard
            label="Open NCMs"
            value={String(data.openNcms)}
            hint="Non-conformances not yet closed"
            hintTone={num(data.openNcms) > 0 ? "bad" : "good"}
          />
          <StatCard
            label="CAPA closure rate"
            value={percent(data.capaClosureRatePercent)}
            hint={`${data.capasClosed}/${data.capasTotal} actions closed`}
            hintTone={num(data.capaClosureRatePercent) >= 80 ? "good" : "warn"}
          />
        </div>
      )}

      <div className="grid gap-5 xl:grid-cols-2">
        <Card>
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Defect Pareto</h2>
              <p className="mt-0.5 text-xs text-muted">NCMs grouped by defect code with cumulative share (80/20 focus)</p>
            </div>
            <Badge>{pareto.reduce((total, row) => total + num(row.count), 0)} NCMs</Badge>
          </div>
          {data && pareto.length === 0 && <p className="text-xs text-muted">No NCMs recorded yet — Pareto appears after the first non-conformance.</p>}
          {pareto.length > 0 && (
            <>
              <div className="space-y-2.5">
                {pareto.map((row) => (
                  <div key={row.defectCode}>
                    <div className="flex items-center justify-between gap-2 text-xs">
                      <span className="font-medium text-ink">
                        {row.defectCode} · {row.defectName}
                      </span>
                      <span className="text-muted">
                        {row.count} · {percent(row.percent)} · cum {percent(row.cumulativePercent)}
                      </span>
                    </div>
                    <div className="mt-1 h-2.5 overflow-hidden rounded-full bg-paper">
                      <div
                        className={`h-full rounded-full ${num(row.cumulativePercent) > 80 ? "bg-warn" : "bg-teal"}`}
                        style={{ width: `${(num(row.count) / maxPareto) * 100}%` }}
                      />
                    </div>
                  </div>
                ))}
              </div>
              <div className="mt-4">
                <Table>
                  <THead>
                    <Th>Defect</Th>
                    <Th>Name</Th>
                    <Th className="text-right">Count</Th>
                    <Th className="text-right">Share</Th>
                    <Th className="text-right">Cumulative</Th>
                  </THead>
                  <TBody>
                    {pareto.map((row) => (
                      <Tr key={row.defectCode}>
                        <Td className="font-mono text-[11px] font-semibold text-ink">{row.defectCode}</Td>
                        <Td className="text-xs">{row.defectName}</Td>
                        <Td className="text-right text-xs">{row.count}</Td>
                        <Td className="text-right text-xs">{percent(row.percent)}</Td>
                        <Td className="text-right text-xs">{percent(row.cumulativePercent)}</Td>
                      </Tr>
                    ))}
                  </TBody>
                </Table>
              </div>
            </>
          )}
        </Card>

        <Card>
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">14-day quality trend</h2>
              <p className="mt-0.5 text-xs text-muted">Inspections (teal), failed dispositions (red) and NCMs raised (amber)</p>
            </div>
            <div className="flex items-center gap-3 text-[10px] text-muted">
              <span className="flex items-center gap-1">
                <span className="inline-block h-2 w-2 rounded-sm bg-teal" /> Inspections
              </span>
              <span className="flex items-center gap-1">
                <span className="inline-block h-2 w-2 rounded-sm bg-danger" /> Failed
              </span>
              <span className="flex items-center gap-1">
                <span className="inline-block h-2 w-2 rounded-sm bg-warn" /> NCMs
              </span>
            </div>
          </div>
          {trend.length === 0 ? (
            <p className="text-xs text-muted">No trend data yet.</p>
          ) : (
            <div className="flex h-52 items-end gap-1.5">
              {trend.map((row) => (
                <div key={row.date} className="flex min-w-0 flex-1 flex-col items-center justify-end gap-1" title={`${row.date}: ${row.inspections} inspections, ${row.failed} failed, ${row.ncms} NCMs`}>
                  <div className="flex h-40 w-full items-end justify-center gap-0.5">
                    <div className="w-1/3 rounded-t bg-teal/80" style={{ height: `${(num(row.inspections) / maxTrend) * 100}%`, minHeight: num(row.inspections) > 0 ? 3 : 0 }} />
                    <div className="w-1/3 rounded-t bg-danger/75" style={{ height: `${(num(row.failed) / maxTrend) * 100}%`, minHeight: num(row.failed) > 0 ? 3 : 0 }} />
                    <div className="w-1/3 rounded-t bg-warn/75" style={{ height: `${(num(row.ncms) / maxTrend) * 100}%`, minHeight: num(row.ncms) > 0 ? 3 : 0 }} />
                  </div>
                  <div className="w-full truncate text-center text-[9px] text-muted">{row.date.slice(5)}</div>
                </div>
              ))}
            </div>
          )}
        </Card>
      </div>

      <div className="grid gap-5 xl:grid-cols-[1fr_1.4fr]">
        <Card>
          <h2 className="mb-1 text-[15px] font-semibold text-ink">Sampling plan lookup</h2>
          <p className="mb-3 text-xs text-muted">Find the sample size and accept/reject numbers for a lot size</p>
          <form className="flex flex-wrap items-end gap-2" onSubmit={lookupSampleSize}>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Lot size</span>
              <TextInput type="number" min="1" step="1" value={lotSize} onChange={(event) => setLotSize(event.target.value)} className="w-36" />
            </label>
            <Button type="submit" disabled={lookupBusy}>
              {lookupBusy ? "Looking up…" : "Lookup sample size"}
            </Button>
          </form>
          <div className="mt-3 space-y-2">
            <ErrorText message={lookupError} />
            {sampleLookup && (
              <div className="rounded-md border border-line bg-paper/60 p-3 text-xs">
                <div className="flex flex-wrap items-center gap-2">
                  <Badge tone="good">{sampleLookup.planCode}</Badge>
                  <span className="font-semibold text-ink">{sampleLookup.planName}</span>
                </div>
                <p className="mt-1.5 text-ink-2">
                  Lot {sampleLookup.lotSize} → sample {sampleLookup.sampleSize} · accept {sampleLookup.acceptNumber} · reject {sampleLookup.rejectNumber}
                </p>
              </div>
            )}
          </div>
        </Card>

        <Card>
          <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
            <div>
              <h2 className="text-[15px] font-semibold text-ink">Sampling plans</h2>
              <p className="mt-0.5 text-xs text-muted">Incoming and stage lot sampling rules</p>
            </div>
            <Badge>{planList.length} plans</Badge>
          </div>
          {plans.isLoading && <LoadingText />}
          {plans.isError && <ErrorText message={errorMessage(plans.error)} />}
          {plans.data && (
            <Table>
              <THead>
                <Th>Code</Th>
                <Th>Name</Th>
                <Th className="text-right">Lot from</Th>
                <Th className="text-right">Lot to</Th>
                <Th className="text-right">Sample</Th>
                <Th className="text-right">Accept</Th>
                <Th className="text-right">Reject</Th>
              </THead>
              <TBody>
                {planList.length === 0 && <EmptyRow colSpan={7} message="No sampling plans defined." />}
                {planList.map((plan) => (
                  <Tr key={plan.id}>
                    <Td className="font-mono text-[11px] font-semibold text-ink">{plan.code}</Td>
                    <Td className="text-xs">{plan.name}</Td>
                    <Td className="text-right text-xs">{plan.lotSizeFrom}</Td>
                    <Td className="text-right text-xs">{plan.lotSizeTo}</Td>
                    <Td className="text-right text-xs font-semibold">{plan.sampleSize}</Td>
                    <Td className="text-right text-xs">{plan.acceptNumber}</Td>
                    <Td className="text-right text-xs">{plan.rejectNumber}</Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
        </Card>
      </div>
    </div>
  );
}
