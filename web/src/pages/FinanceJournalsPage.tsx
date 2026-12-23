import { useQuery } from "@tanstack/react-query";
import { Fragment, useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { EmptyRow, Table, TBody, Td, Th, THead, Tr } from "../components/Table";
import { Badge, Card, ErrorText, LoadingText, PageHeader, Select } from "../components/ui";
import { api, errorMessage, unwrap, type JournalResponse } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";
import { humanize, money, num } from "../lib/ops";

const sourceTypes = [
  "grn_accrual",
  "vendor_invoice",
  "payment",
  "landed_cost",
  "stock_issue",
  "inventory_adjustment",
  "goods_return",
];

export function FinanceJournalsPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("finance.gl.read")) {
    return <NoAccess permission="finance.gl.read" />;
  }
  return <JournalsContent />;
}

function JournalsContent() {
  const [sourceType, setSourceType] = useState("");
  const [expandedId, setExpandedId] = useState<string | null>(null);

  const journals = useQuery({
    queryKey: ["finance", "journals", sourceType],
    queryFn: () =>
      unwrap<JournalResponse[]>(
        api.GET("/api/v1/finance/journals", {
          params: { query: sourceType ? { take: 200, sourceType } : { take: 200 } },
        }),
      ),
  });

  return (
    <div className="space-y-5">
      <PageHeader
        title="Journal Register"
        subtitle="Every stock movement, receipt, invoice, landed cost and payment posts a balanced double-entry journal"
        actions={
          <Select value={sourceType} onChange={(event) => setSourceType(event.target.value)} aria-label="Source type filter" className="w-52">
            <option value="">All source types</option>
            {sourceTypes.map((type) => (
              <option key={type} value={type}>
                {humanize(type)}
              </option>
            ))}
          </Select>
        }
      />
      <Card>
        {journals.isLoading && <LoadingText />}
        {journals.isError && <ErrorText message={errorMessage(journals.error)} />}
        {journals.data && (
          <Table>
            <THead>
              <Th>Journal</Th>
              <Th>Date</Th>
              <Th>Source</Th>
              <Th>Description</Th>
              <Th className="text-right">Debit</Th>
              <Th className="text-right">Credit</Th>
              <Th />
            </THead>
            <TBody>
              {journals.data.length === 0 && <EmptyRow colSpan={7} message="No journals match this filter." />}
              {journals.data.map((journal) => (
                <Fragment key={journal.id}>
                  <Tr>
                    <Td className="font-mono text-xs font-semibold">{journal.journalNo}</Td>
                    <Td className="whitespace-nowrap text-xs">{formatDateTime(journal.journalDate)}</Td>
                    <Td>
                      <div className="text-xs font-medium">{humanize(journal.sourceType)}</div>
                      <div className="font-mono text-[11px] text-muted">{journal.sourceNo}</div>
                    </Td>
                    <Td>{journal.description}</Td>
                    <Td className="text-right font-mono">{money(journal.totalDebit)}</Td>
                    <Td className="text-right font-mono">{money(journal.totalCredit)}</Td>
                    <Td>
                      <button
                        type="button"
                        onClick={() => setExpandedId(expandedId === journal.id ? null : journal.id)}
                        className="text-xs font-semibold text-teal hover:text-teal-2"
                      >
                        {expandedId === journal.id ? "Hide lines" : "View lines"}
                      </button>
                    </Td>
                  </Tr>
                  {expandedId === journal.id && (
                    <tr className="bg-paper/60">
                      <td colSpan={7} className="px-3 py-3">
                        <div className="overflow-x-auto rounded-xl border border-line bg-card">
                          <table className="w-full text-left text-xs">
                            <thead className="text-muted">
                              <tr>
                                <th className="px-3 py-2">Account</th>
                                <th className="px-3 py-2">Cost centre</th>
                                <th className="px-3 py-2">Description</th>
                                <th className="px-3 py-2 text-right">Debit</th>
                                <th className="px-3 py-2 text-right">Credit</th>
                              </tr>
                            </thead>
                            <tbody>
                              {journal.lines.map((line) => (
                                <tr key={line.id} className="border-t border-line">
                                  <td className="px-3 py-2">
                                    <span className="font-mono text-muted">{line.accountCode}</span> {line.accountName}
                                  </td>
                                  <td className="px-3 py-2 font-mono">{line.costCentre ?? "—"}</td>
                                  <td className="px-3 py-2">{line.description}</td>
                                  <td className="px-3 py-2 text-right font-mono">{num(line.debit) > 0 ? money(line.debit) : "—"}</td>
                                  <td className="px-3 py-2 text-right font-mono">{num(line.credit) > 0 ? money(line.credit) : "—"}</td>
                                </tr>
                              ))}
                            </tbody>
                          </table>
                        </div>
                      </td>
                    </tr>
                  )}
                </Fragment>
              ))}
            </TBody>
          </Table>
        )}
      </Card>
      <p className="flex items-center gap-2 text-xs text-muted">
        <Badge>Double-entry</Badge>
        Unbalanced journals and postings into closed fiscal periods are rejected by the ledger engine.
      </p>
    </div>
  );
}
