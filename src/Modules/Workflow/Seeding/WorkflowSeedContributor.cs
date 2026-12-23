using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Workflow.Seeding;

public sealed class WorkflowSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public const string SampleDefinitionName = "sample-document";

    public int Order => 20;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existing = (await db.Set<WorkflowDefinition>().Select(definition => definition.Name).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);
        var definitions = new List<WorkflowDefinition>();
        AddIfMissing(definitions, existing, SampleDefinitionName,
        [
            new WorkflowStepDefinition("approval", "Approver sign-off", 1, "workflow.task.act", 24)
        ]);
        AddIfMissing(definitions, existing, "purchase-requisition",
        [
            new WorkflowStepDefinition("manager-approval", "Manager approval", 1, "workflow.task.act", 24),
            new WorkflowStepDefinition("finance-approval", "Finance approval", 2, "workflow.task.act", 48, new WorkflowCondition("amount", "gte", "10000"))
        ]);
        AddIfMissing(definitions, existing, "purchase-order",
        [
            new WorkflowStepDefinition("po-approval", "Purchase order approval", 1, "workflow.task.act", 24)
        ]);
        AddIfMissing(definitions, existing, "payment-proposal",
        [
            new WorkflowStepDefinition("payment-approval", "Payment proposal approval", 1, "workflow.task.act", 24)
        ]);

        if (definitions.Count == 0)
        {
            return;
        }

        db.Set<WorkflowDefinition>().AddRange(definitions);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static void AddIfMissing(
        List<WorkflowDefinition> definitions,
        HashSet<string> existing,
        string name,
        WorkflowStepDefinition[] steps)
    {
        if (existing.Contains(name))
        {
            return;
        }

        existing.Add(name);
        definitions.Add(new WorkflowDefinition
        {
            Name = name,
            Version = 1,
            StepsJson = JsonSerializer.Serialize(steps),
            IsActive = true
        });
    }
}
