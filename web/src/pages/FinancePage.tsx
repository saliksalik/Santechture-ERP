import { useQuery } from "@tanstack/react-query";
import { CalendarClock, HandCoins, Scale, Wallet } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";

import { KpiCard, type Kpi } from "../components/dashboard/KpiCard";
import { NoAccess } from "../components/PermissionGate";
import { Table, TBody, Td, Th, THead, Tr, EmptyRow } from "../components/Table";
import { Badge, Card, ErrorText, LoadingText, PageHeader, ProgressBar, TextInput } from "../components/ui";
import {
  api,
  errorMessage,
  unwrap,
  type ApReconciliationResponse,
  type BudgetResponse,
  type JournalResponse,
  type PeriodResponse,
  type TrialBalanceResponse,
} from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num, percent } from "../lib/ops";

export function FinancePage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("finance.gl.read")) {
    return <NoAccess permission="finance.gl.read" />;
  }
  return <FinanceOverview />;
}

function FinanceOverview() {
  const currentYear = new Date().getFullYear();
  const [year, setYear] = useState(String(currentYear));

  const trial = useQuery({
    queryKey: ["finance", "trial-balance", year],
    queryFn: () =>
      unwrap<TrialBalanceResponse>(
        api.GET("/api/v1/finance/trial-balance", { params: { query: { year: Number(year) || currentYear } } }),
      ),
  });
  const reconciliation = useQuery({
    queryKey: ["finance", "ap-reconciliation"],
    queryFn: () => unwrap<ApReconciliationResponse>(api.GET("/api/v1/finance/ap-reconciliation")),
  });
  const budgets = useQuery({
    queryKey: ["finance", "budgets", year],
    queryFn: () =>
      unwrap<BudgetResponse[]>(
        api.GET("/api/v1/finance/budget-vs-actual", { params: { query: { fiscalYear: Number(year) || currentYear } } }),
      ),
  });
  const periods = useQuery({
    queryKey: ["finance", "periods", year],
    queryFn: () =>
      unwrap<PeriodResponse[]>(api.GET("/api/v1/finance/periods", { params: { query: { year: Number(year) || currentYear } } })),
  });
  const journals = useQuery({
    queryKey: ["finance", "journals", "recent"],
    queryFn: () => unwrap<JournalResponse[]>(api.GET("/api/v1/finance/journals", { params: { query: { take: 6 } } })),
  });

  const totalBudget = (budgets.data ?? []).reduce((sum, item) => sum + num(item.amount), 0);
  const totalActual = (budgets.data ?? []).reduce((sum, item) => sum + num(item.actual), 0);
  const currentPeriod = periods.data?.find((period) => period.month === new Date().getMonth() + 1);
  const recon = reconciliation.data;

  const kpis: Kpi[] = [
    {
      label: "Trial balance",
      description: "Posted journal debits must equal credits for the fiscal year.",
      value: trial.data ? (trial.data.balanced ? "Balanced" : "Out of balance") : "-",
      hint: trial.data ? `Debit ${money(trial.data.totalDebit)} · Credit ${money(trial.data.totalCredit)}` : "Loading ledger…",
      hintTone: trial.data ? (trial.data.balanced ? "success" : "warn") : "muted",
      icon: Scale,
    },
    {
      label: "AP outstanding",
      description: "Released vendor invoices not yet paid, matched to GL AP Control account 2100.",
      value: recon ? money(recon.subledgerBalance) : "-",
      hint: recon ? `Difference to GL ${money(recon.difference)} · ${recon.invoiceCount} open invoice(s)` : "Loading subledger…",
      hintTone: recon ? (recon.difference === 0 ? "success" : "warn") : "muted",
      icon: HandCoins,
      to: "/procurement/payment-proposals",
    },
    {
      label: "Budget utilization",
      description: "Posted GL actuals against configured budgets for the selected fiscal year.",
      value: totalBudget > 0 ? percent((totalActual / totalBudget) * 100) : "-",
      hint: totalBudget > 0 ? `${money(totalActual)} of ${money(totalBudget)} consumed` : "No budgets configured",
      hintTone: totalBudget > 0 && totalActual > totalBudget ? "warn" : "muted",
      icon: Wallet,
      to: "/finance/budgets",
    },
    {
      label: "Current fiscal period",
      description: "Postings are only accepted while the current month is open.",
      value: currentPeriod ? humanize(currentPeriod.status) : "-",
      hint: currentPeriod ? `${currentPeriod.year}-${String(currentPeriod.month).padStart(2, "0")} · ${periods.data?.length ?? 0} periods configured` : "Loading periods…",
      hintTone: currentPeriod?.status === "open" ? "success" : "warn",
      icon: CalendarClock,
      to: "/finance/masters",
    },
  ];

  return (
    <div className="space-y-5">
      <PageHeader
        title="Finance Overview"
        subtitle="Trial balance, budget vs actual and AP reconciliation from the double-entry ledger"
        actions={
          <label className="flex items-center gap-2 text-sm text-ink-2">
            Fiscal year
            <TextInput
              type="number"
              value={year}
              onChange={(event) => setYear(event.target.value)}
              className="w-24"
              aria-label="Fiscal year"
            />
          </label>
        }
      />
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        {kpis.map((kpi) => (
          <KpiCard key={kpi.label} item={kpi} />
        ))}
      </div>

      <div className="grid gap-5 xl:grid-cols-[1.5fr_1fr]">
        <Card title="Trial balance">
          {trial.isLoading && <LoadingText />}
          {trial.isError && <ErrorText message={errorMessage(trial.error)} />}
          {trial.data && (
            <>
              <div className="mb-3 flex flex-wrap items-center gap-2 text-xs text-muted">
                <span>All posted journals in {trial.data.fiscalYear}</span>
                <Badge tone={trial.data.balanced ? "good" : "bad"}>{trial.data.balanced ? "Balanced" : "Out of balance"}</Badge>
              </div>
              <Table>
                <THead>
                  <Th>Account</Th>
                  <Th>Type</Th>
                  <Th className="text-right">Debit</Th>
                  <Th className="text-right">Credit</Th>
                  <Th className="text-right">Balance</Th>
                </THead>
                <TBody>
                  {trial.data.rows.length === 0 && <EmptyRow colSpan={5} message="No posted journals yet - post a goods receipt or invoice to see entries." />}
                  {trial.data.rows.map((row) => (
                    <Tr key={row.accountId}>
                      <Td>
                        <span className="font-mono text-xs text-muted">{row.accountCode}</span>{" "}
                        <span className="font-medium">{row.accountName}</span>
                      </Td>
                      <Td>
                        <Badge>{humanize(row.type)}</Badge>
                      </Td>
                      <Td className="text-right font-mono">{money(row.debit)}</Td>
                      <Td className="text-right font-mono">{money(row.credit)}</Td>
                      <Td className="text-right font-mono font-semibold">{money(row.balance)}</Td>
                    </Tr>
                  ))}
                </TBody>
              </Table>
              <div className="mt-3 flex flex-wrap justify-end gap-6 border-t border-line pt-3 text-sm font-semibold">
                <span>Total debit {money(trial.data.totalDebit)}</span>
                <span>Total credit {money(trial.data.totalCredit)}</span>
              </div>
            </>
          )}
        </Card>

        <div className="space-y-5">
          <Card title="AP reconciliation">
            {reconciliation.isLoading && <LoadingText />}
            {reconciliation.isError && <ErrorText message={errorMessage(reconciliation.error)} />}
            {recon && (
              <div className="space-y-3">
                <div className="flex items-center justify-between gap-2">
                  <span className="text-sm text-ink-2">GL account {recon.glAccountCode}</span>
                  <Badge tone={Math.abs(num(recon.difference)) < 0.005 ? "good" : "bad"}>
                    {Math.abs(num(recon.difference)) < 0.005 ? "Reconciled" : "Difference found"}
                  </Badge>
                </div>
                <dl className="space-y-2 text-sm">
                  <div className="flex justify-between">
                    <dt className="text-muted">GL AP Control balance</dt>
                    <dd className="font-mono font-semibold">{money(recon.glBalance)}</dd>
                  </div>
                  <div className="flex justify-between">
                    <dt className="text-muted">AP subledger (released invoices)</dt>
                    <dd className="font-mono font-semibold">{money(recon.subledgerBalance)}</dd>
                  </div>
                  <div className="flex justify-between border-t border-line pt-2">
                    <dt className="font-medium">Difference</dt>
                    <dd className={`font-mono font-semibold ${Math.abs(num(recon.difference)) < 0.005 ? "text-success" : "text-danger"}`}>
                      {money(recon.difference)}
                    </dd>
                  </div>
                </dl>
                <p className="text-xs text-muted">
                  {recon.invoiceCount} released unpaid invoice(s) · As of {formatDateTime(recon.asOf)}. Capturing an invoice posts to
                  2100 and paying a proposal clears it, so both sides must stay equal.
                </p>
              </div>
            )}
          </Card>

          <Card title="Recent journal activity">
            {journals.isLoading && <LoadingText />}
            {journals.isError && <ErrorText message={errorMessage(journals.error)} />}
            {journals.data && (
              <ul className="space-y-2.5">
                {journals.data.length === 0 && <li className="text-sm text-muted">No journals posted yet.</li>}
                {journals.data.map((journal) => (
                  <li key={journal.id} className="flex items-start justify-between gap-3 border-b border-line pb-2 last:border-0 last:pb-0">
                    <div className="min-w-0">
                      <div className="truncate text-sm font-medium text-ink">{journal.description}</div>
                      <div className="text-xs text-muted">
                        <span className="font-mono">{journal.journalNo}</span> · {humanize(journal.sourceType)} · {formatDateTime(journal.journalDate)}
                      </div>
                    </div>
                    <span className="shrink-0 font-mono text-sm font-semibold">{money(journal.totalDebit)}</span>
                  </li>
                ))}
              </ul>
            )}
            <Link to="/finance/journals" className="mt-3 inline-block text-xs font-semibold text-teal hover:text-teal-2">
              Open journal register
            </Link>
          </Card>
        </div>
      </div>

      <Card title="Budget vs actual">
        {budgets.isLoading && <LoadingText />}
        {budgets.isError && <ErrorText message={errorMessage(budgets.error)} />}
        {budgets.data && (
          <Table>
            <THead>
              <Th>Cost centre</Th>
              <Th>Account</Th>
              <Th className="text-right">Budget</Th>
              <Th className="text-right">Actual</Th>
              <Th className="text-right">Variance</Th>
              <Th>Utilization</Th>
            </THead>
            <TBody>
              {budgets.data.length === 0 && <EmptyRow colSpan={6} message="No budgets configured for this fiscal year." />}
              {budgets.data.map((budget) => {
                const variance = num(budget.variance);
                const utilization = num(budget.utilizationPercent);
                return (
                  <Tr key={budget.id}>
                    <Td className="font-mono text-xs font-semibold">{budget.costCentre}</Td>
                    <Td>
                      <span className="font-mono text-xs text-muted">{budget.accountCode}</span> {budget.accountName}
                    </Td>
                    <Td className="text-right font-mono">{money(budget.amount)}</Td>
                    <Td className="text-right font-mono">{money(budget.actual)}</Td>
                    <Td className={`text-right font-mono ${variance < 0 ? "text-danger" : ""}`}>{money(budget.variance)}</Td>
                    <Td className="w-44">
                      <div className="flex items-center gap-2">
                        <ProgressBar value={utilization} className="flex-1" />
                        <span className="w-12 text-right font-mono text-xs">{percent(utilization)}</span>
                      </div>
                    </Td>
                  </Tr>
                );
              })}
            </TBody>
          </Table>
        )}
      </Card>
    </div>
  );
}
