using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Workflow.Entities;

namespace Santechture.Modules.Workflow.Persistence;

public sealed class WorkflowConfiguration :
    IEntityTypeConfiguration<WorkflowDefinition>,
    IEntityTypeConfiguration<WorkflowInstance>,
    IEntityTypeConfiguration<WorkflowTask>,
    IEntityTypeConfiguration<WorkflowDelegation>
{
    public void Configure(EntityTypeBuilder<WorkflowDefinition> builder)
    {
        builder.ToTable("workflow_definitions", "workflow");
        builder.Property(x => x.Name).HasMaxLength(100).IsRequired();
        builder.Property(x => x.StepsJson).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        builder.HasIndex(x => new { x.Name, x.Version }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<WorkflowInstance> builder)
    {
        builder.ToTable("workflow_instances", "workflow");
        builder.Property(x => x.DocumentType).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DocumentNo).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(200).IsRequired();
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("pending");
        builder.HasIndex(x => x.DocumentNo).IsUnique();
        builder.HasIndex(x => new { x.Status, x.RequestedBy });
        builder.HasOne<WorkflowDefinition>().WithMany().HasForeignKey(x => x.DefinitionId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WorkflowTask> builder)
    {
        builder.ToTable("workflow_tasks", "workflow");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.StepId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.StepName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.ApproverPermission).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("open");
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => x.InstanceId);
        builder.HasIndex(x => new { x.AssigneeUserId, x.DueAt })
            .HasFilter("status = 'open'")
            .HasDatabaseName("ix_workflow_tasks_open_assignee_due");
        builder.HasOne<WorkflowInstance>().WithMany().HasForeignKey(x => x.InstanceId).OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<WorkflowDelegation> builder)
    {
        builder.ToTable("workflow_delegations", "workflow");
        builder.HasKey(x => x.Id);
        builder.HasIndex(x => new { x.TaskId, x.ToUserId });
        builder.HasOne<WorkflowTask>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
    }
}
