import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, ProgressBar, Select, StatCard, SuccessText, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type AccountResponse, type BudgetResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { money, num, percent } from "../lib/ops";

export function FinanceBudgetsPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("finance.gl.read") && !hasPermission("finance.budget.manage")) {
    return <NoAccess permission="finance.budget.manage" />;
  }
  return <BudgetsContent />;
}

function BudgetsContent() {
  const { hasPermission } = useAuth();
  const canManage = hasPermission("finance.budget.manage");
  const queryClient = useQueryClient();
  const currentYear = new Date().getFullYear();
  const [year, setYear] = useState(String(currentYear));
  const [costCentre, setCostCentre] = useState("CC-OPS");
  const [accountCode, setAccountCode] = useState("6100");
  const [amount, setAmount] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const budgets = useQuery({
    queryKey: ["finance", "budgets", year],
    queryFn: () =>
      unwrap<BudgetResponse[]>(
        api.GET("/api/v1/finance/budget-vs-actual", { params: { query: { fiscalYear: Number(year) || currentYear } } }),
      ),
  });
  const accounts = useQuery({
    queryKey: ["finance", "accounts"],
    enabled: canManage,
    queryFn: () => unwrap<AccountResponse[]>(api.GET("/api/v1/finance/accounts")),
  });

  const rows = budgets.data ?? [];
  const totalBudget = rows.reduce((sum, item) => sum + num(item.amount), 0);
  const totalActual = rows.reduce((sum, item) => sum + num(item.actual), 0);
  const totalVariance = totalBudget - totalActual;

  async function saveBudget() {
    const parsedYear = Number(year);
    const parsedAmount = Number(amount);
    if (!Number.isInteger(parsedYear) || !costCentre.trim() || !accountCode) {
      setError("Fiscal year, cost centre and account are required.");
      return;
    }
    if (!Number.isFinite(parsedAmount) || parsedAmount < 0) {
      setError("Amount must be a non-negative number.");
      return;
    }
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const saved = await unwrap<BudgetResponse>(
        api.POST("/api/v1/finance/budgets", {
          body: { fiscalYear: parsedYear, costCentre: costCentre.trim(), accountCode, amount: parsedAmount },
        }),
      );
      setSuccess(`Budget saved: ${saved.costCentre} / ${saved.accountCode} = ${money(saved.amount)}.`);
      setAmount("");
      void queryClient.invalidateQueries({ queryKey: ["finance", "budgets"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Budgets"
        subtitle="Budget vs posted GL actuals per cost centre and account — checks block requisitions and purchase order confirmation"
        actions={
          <label className="flex items-center gap-2 text-sm text-ink-2">
            Fiscal year
            <TextInput type="number" value={year} onChange={(event) => setYear(event.target.value)} className="w-24" aria-label="Fiscal year" />
          </label>
        }
      />

      <div className="grid gap-4 sm:grid-cols-3">
        <StatCard label="Total budget" value={money(totalBudget)} hint={`${rows.length} budget line(s)`} />
        <StatCard
          label="Posted actual"
          value={money(totalActual)}
          hint={totalBudget > 0 ? `${percent((totalActual / totalBudget) * 100)} utilized` : "No budgets"}
        />
        <StatCard
          label="Remaining variance"
          value={money(totalVariance)}
          valueClassName={totalVariance < 0 ? "text-danger" : ""}
          hint="Budget minus posted GL debit"
        />
      </div>

      <div className="grid gap-5 xl:grid-cols-[1fr_340px]">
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
                {rows.length === 0 && <EmptyRow colSpan={6} message="No budgets configured for this year yet." />}
                {rows.map((budget) => {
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
                      <Td className="w-48">
                        <div className="flex items-center gap-2">
                          <ProgressBar value={utilization} className="flex-1" />
                          <Badge tone={utilization > 100 ? "bad" : utilization > 85 ? "warn" : "good"}>{percent(utilization)}</Badge>
                        </div>
                      </Td>
                    </Tr>
                  );
                })}
              </TBody>
            </Table>
          )}
        </Card>

        {canManage && (
          <Card title="Add or update budget">
            <div className="space-y-3">
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Cost centre</span>
                <TextInput value={costCentre} onChange={(event) => setCostCentre(event.target.value.toUpperCase())} placeholder="CC-OPS" />
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">GL account</span>
                <Select value={accountCode} onChange={(event) => setAccountCode(event.target.value)}>
                  {(accounts.data ?? []).map((account) => (
                    <option key={account.id} value={account.code}>
                      {account.code} · {account.name}
                    </option>
                  ))}
                </Select>
              </label>
              <label className="block text-sm">
                <span className="mb-1 block text-ink-2">Amount</span>
                <TextInput type="number" min="0" step="0.01" value={amount} onChange={(event) => setAmount(event.target.value)} placeholder="500000" />
              </label>
              <p className="text-xs text-muted">
                Saving an existing cost centre / account pair for this year replaces its budget. Changes are recorded in the audit trail.
              </p>
              <ErrorText message={error} />
              <SuccessText message={success} />
              <Button onClick={() => void saveBudget()} disabled={busy} className="w-full">
                {busy ? "Saving…" : "Save budget"}
              </Button>
            </div>
          </Card>
        )}
      </div>
    </div>
  );
}
