import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Button, Card, ErrorText, LoadingText, Modal, PageHeader, Select, SuccessText, TextArea, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type AccountResponse, type PeriodResponse, type TaxRuleResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, statusTone } from "../lib/ops";

const accountTypes = ["asset", "liability", "equity", "revenue", "expense"];

export function FinanceMastersPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("finance.gl.read") && !hasPermission("finance.coa.manage") && !hasPermission("finance.period.manage")) {
    return <NoAccess permission="finance.gl.read" />;
  }
  return <MastersContent />;
}

function MastersContent() {
  const { hasPermission } = useAuth();
  const canManageCoa = hasPermission("finance.coa.manage");
  const canManagePeriod = hasPermission("finance.period.manage");
  const queryClient = useQueryClient();
  const currentYear = new Date().getFullYear();
  const [year, setYear] = useState(String(currentYear));

  const accountsQuery = useQuery({
    queryKey: ["finance", "accounts"],
    queryFn: () => unwrap<AccountResponse[]>(api.GET("/api/v1/finance/accounts")),
  });
  const taxRulesQuery = useQuery({
    queryKey: ["finance", "tax-rules"],
    queryFn: () => unwrap<TaxRuleResponse[]>(api.GET("/api/v1/finance/tax-rules")),
  });
  const periodsQuery = useQuery({
    queryKey: ["finance", "periods", year],
    queryFn: () =>
      unwrap<PeriodResponse[]>(api.GET("/api/v1/finance/periods", { params: { query: { year: Number(year) || currentYear } } })),
  });

  const [accountCode, setAccountCode] = useState("");
  const [accountName, setAccountName] = useState("");
  const [accountType, setAccountType] = useState("expense");
  const [accountBusy, setAccountBusy] = useState(false);
  const [accountError, setAccountError] = useState<string | null>(null);
  const [accountSuccess, setAccountSuccess] = useState<string | null>(null);

  const [taxCode, setTaxCode] = useState("");
  const [taxName, setTaxName] = useState("");
  const [taxRate, setTaxRate] = useState("");
  const [taxBusy, setTaxBusy] = useState(false);
  const [taxError, setTaxError] = useState<string | null>(null);
  const [taxSuccess, setTaxSuccess] = useState<string | null>(null);

  const [periodAction, setPeriodAction] = useState<{ period: PeriodResponse; kind: "close" | "reopen" } | null>(null);
  const [periodReason, setPeriodReason] = useState("");
  const [periodBusy, setPeriodBusy] = useState(false);
  const [periodError, setPeriodError] = useState<string | null>(null);

  async function createAccount() {
    if (!accountCode.trim() || !accountName.trim()) {
      setAccountError("Code and name are required.");
      return;
    }
    setAccountBusy(true);
    setAccountError(null);
    setAccountSuccess(null);
    try {
      const created = await unwrap<AccountResponse>(
        api.POST("/api/v1/finance/accounts", {
          body: { code: accountCode.trim(), name: accountName.trim(), type: accountType },
        }),
      );
      setAccountSuccess(`Account ${created.code} · ${created.name} created.`);
      setAccountCode("");
      setAccountName("");
      void queryClient.invalidateQueries({ queryKey: ["finance", "accounts"] });
    } catch (caught) {
      setAccountError(errorMessage(caught));
    } finally {
      setAccountBusy(false);
    }
  }

  async function createTaxRule() {
    const rate = Number(taxRate);
    if (!taxCode.trim() || !taxName.trim() || !Number.isFinite(rate) || rate < 0 || rate > 100) {
      setTaxError("Code, name and a rate between 0 and 100 are required.");
      return;
    }
    setTaxBusy(true);
    setTaxError(null);
    setTaxSuccess(null);
    try {
      const created = await unwrap<TaxRuleResponse>(
        api.POST("/api/v1/finance/tax-rules", {
          body: { code: taxCode.trim(), name: taxName.trim(), ratePercent: rate },
        }),
      );
      setTaxSuccess(`Tax rule ${created.code} (${created.ratePercent}%) created.`);
      setTaxCode("");
      setTaxName("");
      setTaxRate("");
      void queryClient.invalidateQueries({ queryKey: ["finance", "tax-rules"] });
    } catch (caught) {
      setTaxError(errorMessage(caught));
    } finally {
      setTaxBusy(false);
    }
  }

  function openPeriodAction(period: PeriodResponse, kind: "close" | "reopen") {
    setPeriodAction({ period, kind });
    setPeriodReason("");
    setPeriodError(null);
  }

  async function submitPeriodAction() {
    if (!periodAction) {
      return;
    }
    if (!periodReason.trim()) {
      setPeriodError("A reason is required.");
      return;
    }
    setPeriodBusy(true);
    setPeriodError(null);
    try {
      if (periodAction.kind === "close") {
        await unwrap<PeriodResponse>(
          api.POST("/api/v1/finance/periods/{id}/close", {
            params: { path: { id: periodAction.period.id } },
            body: { reason: periodReason.trim() },
          }),
        );
      } else {
        await unwrap<PeriodResponse>(
          api.POST("/api/v1/finance/periods/{id}/reopen", {
            params: { path: { id: periodAction.period.id } },
            body: { reason: periodReason.trim() },
          }),
        );
      }
      setPeriodAction(null);
      void queryClient.invalidateQueries({ queryKey: ["finance", "periods"] });
      void queryClient.invalidateQueries({ queryKey: ["finance", "trial-balance"] });
    } catch (caught) {
      setPeriodError(errorMessage(caught));
    } finally {
      setPeriodBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Accounts & Fiscal Periods"
        subtitle="Chart of accounts, tax rules and period close control for the double-entry ledger"
      />

      <div className="grid gap-5 xl:grid-cols-2">
        <Card title="Chart of accounts">
          {accountsQuery.isLoading && <LoadingText />}
          {accountsQuery.isError && <ErrorText message={errorMessage(accountsQuery.error)} />}
          {accountsQuery.data && (
            <Table>
              <THead>
                <Th>Code</Th>
                <Th>Name</Th>
                <Th>Type</Th>
                <Th>Status</Th>
              </THead>
              <TBody>
                {accountsQuery.data.map((account) => (
                  <Tr key={account.id}>
                    <Td className="font-mono text-xs font-semibold">{account.code}</Td>
                    <Td>{account.name}</Td>
                    <Td>
                      <Badge>{humanize(account.type)}</Badge>
                    </Td>
                    <Td>
                      <Badge tone={account.isActive ? "good" : "neutral"}>{account.isActive ? "Active" : "Inactive"}</Badge>
                    </Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
          {canManageCoa && (
            <div className="mt-4 space-y-3 rounded-xl border border-line bg-paper/60 p-4">
              <div className="text-sm font-semibold">Add GL account</div>
              <div className="grid gap-2 sm:grid-cols-3">
                <TextInput value={accountCode} onChange={(event) => setAccountCode(event.target.value)} placeholder="Code e.g. 7200" aria-label="Account code" />
                <TextInput value={accountName} onChange={(event) => setAccountName(event.target.value)} placeholder="Account name" aria-label="Account name" />
                <Select value={accountType} onChange={(event) => setAccountType(event.target.value)} aria-label="Account type">
                  {accountTypes.map((type) => (
                    <option key={type} value={type}>
                      {humanize(type)}
                    </option>
                  ))}
                </Select>
              </div>
              <ErrorText message={accountError} />
              <SuccessText message={accountSuccess} />
              <Button size="sm" onClick={() => void createAccount()} disabled={accountBusy}>
                {accountBusy ? "Saving…" : "Add account"}
              </Button>
            </div>
          )}
        </Card>

        <Card title="Tax rules">
          {taxRulesQuery.isLoading && <LoadingText />}
          {taxRulesQuery.isError && <ErrorText message={errorMessage(taxRulesQuery.error)} />}
          {taxRulesQuery.data && (
            <Table>
              <THead>
                <Th>Code</Th>
                <Th>Name</Th>
                <Th className="text-right">Rate</Th>
                <Th>Status</Th>
              </THead>
              <TBody>
                {taxRulesQuery.data.length === 0 && <EmptyRow colSpan={4} message="No tax rules configured." />}
                {taxRulesQuery.data.map((rule) => (
                  <Tr key={rule.id}>
                    <Td className="font-mono text-xs font-semibold">{rule.code}</Td>
                    <Td>{rule.name}</Td>
                    <Td className="text-right font-mono">{rule.ratePercent}%</Td>
                    <Td>
                      <Badge tone={rule.isActive ? "good" : "neutral"}>{rule.isActive ? "Active" : "Inactive"}</Badge>
                    </Td>
                  </Tr>
                ))}
              </TBody>
            </Table>
          )}
          {canManageCoa && (
            <div className="mt-4 space-y-3 rounded-xl border border-line bg-paper/60 p-4">
              <div className="text-sm font-semibold">Add tax rule</div>
              <div className="grid gap-2 sm:grid-cols-3">
                <TextInput value={taxCode} onChange={(event) => setTaxCode(event.target.value.toUpperCase())} placeholder="Code e.g. VAT5" aria-label="Tax code" />
                <TextInput value={taxName} onChange={(event) => setTaxName(event.target.value)} placeholder="Tax name" aria-label="Tax name" />
                <TextInput type="number" min="0" max="100" step="0.01" value={taxRate} onChange={(event) => setTaxRate(event.target.value)} placeholder="Rate %" aria-label="Tax rate" />
              </div>
              <ErrorText message={taxError} />
              <SuccessText message={taxSuccess} />
              <Button size="sm" onClick={() => void createTaxRule()} disabled={taxBusy}>
                {taxBusy ? "Saving…" : "Add tax rule"}
              </Button>
            </div>
          )}
        </Card>
      </div>

      <Card title="Fiscal periods">
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <p className="text-xs text-muted">
            Posting into a closed period is blocked. Closing or reopening always requires a reason and is fully audited.
          </p>
          <label className="flex items-center gap-2 text-sm text-ink-2">
            Year
            <TextInput type="number" value={year} onChange={(event) => setYear(event.target.value)} className="w-24" aria-label="Period year" />
          </label>
        </div>
        {periodsQuery.isLoading && <LoadingText />}
        {periodsQuery.isError && <ErrorText message={errorMessage(periodsQuery.error)} />}
        {periodsQuery.data && (
          <Table>
            <THead>
              <Th>Period</Th>
              <Th>Status</Th>
              <Th>Closed at</Th>
              <Th>Reason</Th>
              <Th />
            </THead>
            <TBody>
              {periodsQuery.data.length === 0 && <EmptyRow colSpan={5} message="No periods configured for this year." />}
              {periodsQuery.data.map((period) => (
                <Tr key={period.id}>
                  <Td className="font-mono font-semibold">
                    {period.year}-{String(period.month).padStart(2, "0")}
                  </Td>
                  <Td>
                    <Badge tone={statusTone(period.status)}>{humanize(period.status)}</Badge>
                  </Td>
                  <Td className="text-xs">{formatDateTime(period.closedAt)}</Td>
                  <Td className="text-xs text-muted">{period.closeReason ?? "—"}</Td>
                  <Td>
                    {canManagePeriod && (
                      <Button
                        size="sm"
                        variant={period.status === "open" ? "danger" : "secondary"}
                        onClick={() => openPeriodAction(period, period.status === "open" ? "close" : "reopen")}
                      >
                        {period.status === "open" ? "Close period" : "Reopen period"}
                      </Button>
                    )}
                  </Td>
                </Tr>
              ))}
            </TBody>
          </Table>
        )}
      </Card>

      <Modal
        open={periodAction !== null}
        title={periodAction?.kind === "close" ? "Close fiscal period" : "Reopen fiscal period"}
        onClose={() => setPeriodAction(null)}
        footer={
          <>
            <Button variant="secondary" onClick={() => setPeriodAction(null)}>
              Cancel
            </Button>
            <Button variant={periodAction?.kind === "close" ? "danger" : "primary"} onClick={() => void submitPeriodAction()} disabled={periodBusy}>
              {periodBusy ? "Working…" : periodAction?.kind === "close" ? "Close period" : "Reopen period"}
            </Button>
          </>
        }
      >
        {periodAction && (
          <p className="text-sm text-ink-2">
            {periodAction.kind === "close"
              ? `Closing ${periodAction.period.year}-${String(periodAction.period.month).padStart(2, "0")} blocks all new stock, purchasing and payment postings dated in this month.`
              : `Reopening ${periodAction.period.year}-${String(periodAction.period.month).padStart(2, "0")} allows postings into this month again.`}
          </p>
        )}
        <label className="block text-sm">
          <span className="mb-1 block text-ink-2">Reason</span>
          <TextArea rows={3} value={periodReason} onChange={(event) => setPeriodReason(event.target.value)} placeholder="e.g. Month-end close after reconciliation" />
        </label>
        <ErrorText message={periodError} />
      </Modal>
    </div>
  );
}
