import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

import { NoAccess } from "../components/PermissionGate";
import { Badge, Button, Card, ErrorText, LoadingText, PageHeader, SuccessText, TextArea, TextInput } from "../components/ui";
import { api, errorMessage, unwrap, type WorkflowDefinitionResponse, type WorkflowStepDefinition } from "../lib/api/client";
import { useAuth } from "../lib/auth/AuthContext";
import { formatDateTime } from "../lib/format";

const sampleSteps = `[
  {"id": "manager", "name": "Manager review", "order": 1, "approverPermission": "workflow.task.act", "slaHours": 24},
  {"id": "finance", "name": "Finance review", "order": 2, "approverPermission": "workflow.task.act", "slaHours": 48, "condition": {"field": "amount", "operator": "gte", "value": "1000"}}
]`;

export function WorkflowPage() {
  const { hasPermission } = useAuth();
  if (!hasPermission("workflow.definition.manage")) {
    return <NoAccess permission="workflow.definition.manage" />;
  }
  return <WorkflowContent />;
}

function WorkflowContent() {
  const queryClient = useQueryClient();
  const [name, setName] = useState("");
  const [stepsJson, setStepsJson] = useState(sampleSteps);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);

  const definitions = useQuery({
    queryKey: ["workflow-definitions"],
    queryFn: () => unwrap<WorkflowDefinitionResponse[]>(api.GET("/api/v1/workflow-definitions")),
  });

  async function publish() {
    if (!name.trim()) {
      setError("Definition name is required.");
      return;
    }
    let parsed: unknown;
    try {
      parsed = JSON.parse(stepsJson);
    } catch {
      setError("Steps must be valid JSON.");
      return;
    }
    if (!Array.isArray(parsed) || parsed.length === 0) {
      setError("Steps must be a non-empty JSON array.");
      return;
    }
    setBusy(true);
    setError(null);
    setSuccess(null);
    try {
      const created = await unwrap<WorkflowDefinitionResponse>(
        api.POST("/api/v1/workflow-definitions", {
          body: { name: name.trim(), steps: parsed as WorkflowStepDefinition[] },
        }),
      );
      setSuccess(`Published ${created.name} v${created.version}.`);
      setName("");
      void queryClient.invalidateQueries({ queryKey: ["workflow-definitions"] });
    } catch (caught) {
      setError(errorMessage(caught));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-5">
      <PageHeader
        title="Workflow Definitions Monitor"
        subtitle="Versioned approval flows with sequential, parallel and conditional steps"
      />
      <div className="grid gap-5 lg:grid-cols-[380px_1fr]">
        <Card title="Publish new version">
          <div className="space-y-3">
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Definition name</span>
              <TextInput value={name} onChange={(event) => setName(event.target.value)} placeholder="e.g. purchase-order" />
            </label>
            <label className="block text-sm">
              <span className="mb-1 block text-ink-2">Steps (JSON array)</span>
              <TextArea rows={12} value={stepsJson} onChange={(event) => setStepsJson(event.target.value)} spellCheck={false} />
            </label>
            <p className="text-xs text-muted">
              Same name publishes the next version and deactivates the old one. Operators: eq, ne, gt, gte, lt, lte.
            </p>
            <ErrorText message={error} />
            <SuccessText message={success} />
            <Button onClick={() => void publish()} disabled={busy}>
              {busy ? "Publishing…" : "Publish definition"}
            </Button>
          </div>
        </Card>
        <div className="space-y-3">
          {definitions.isLoading && <LoadingText />}
          {definitions.isError && <ErrorText message={errorMessage(definitions.error)} />}
          {definitions.data?.map((definition) => (
            <Card key={definition.id}>
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div>
                  <div className="font-mono text-sm font-semibold">{definition.name}</div>
                  <div className="text-xs text-muted">Created {formatDateTime(definition.createdAt)}</div>
                </div>
                <div className="flex items-center gap-1.5">
                  <Badge tone={definition.isActive ? "good" : "neutral"}>v{definition.version}</Badge>
                  {definition.isActive ? <Badge tone="good">Active</Badge> : <Badge>Inactive</Badge>}
                </div>
              </div>
              <div className="mt-3 overflow-x-auto">
                <table className="w-full text-left text-xs">
                  <thead className="text-muted">
                    <tr>
                      <th className="py-1 pr-3">Order</th>
                      <th className="py-1 pr-3">Step</th>
                      <th className="py-1 pr-3">Approver permission</th>
                      <th className="py-1 pr-3">SLA</th>
                      <th className="py-1">Condition</th>
                    </tr>
                  </thead>
                  <tbody>
                    {[...definition.steps]
                      .sort((left, right) => Number(left.order) - Number(right.order))
                      .map((step) => (
                        <tr key={step.id} className="border-t border-line">
                          <td className="py-1.5 pr-3 font-mono">{step.order}</td>
                          <td className="py-1.5 pr-3">
                            <span className="font-medium">{step.name}</span>
                            <span className="ml-1 text-muted">({step.id})</span>
                          </td>
                          <td className="py-1.5 pr-3 font-mono">{step.approverPermission}</td>
                          <td className="py-1.5 pr-3">{step.slaHours}h</td>
                          <td className="py-1.5 font-mono">
                            {step.condition ? `${step.condition.field} ${step.condition.operator} ${step.condition.value}` : "always"}
                          </td>
                        </tr>
                      ))}
                  </tbody>
                </table>
              </div>
            </Card>
          ))}
        </div>
      </div>
    </div>
  );
}
