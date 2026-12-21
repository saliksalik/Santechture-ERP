using System.Text.Json;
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
        var exists = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
            db.Set<WorkflowDefinition>(),
            d => d.Name == SampleDefinitionName,
            cancellationToken);
        if (exists)
        {
            return;
        }

        WorkflowStepDefinition[] steps =
        [
            new("approval", "Approver sign-off", 1, "workflow.task.act", 24)
        ];

        db.Set<WorkflowDefinition>().Add(new WorkflowDefinition
        {
            Name = SampleDefinitionName,
            Version = 1,
            StepsJson = JsonSerializer.Serialize(steps),
            IsActive = true
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
