using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Santechture.Modules.Audit.Entities;

namespace Santechture.Modules.Audit.Persistence;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages", "audit");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityByDefaultColumn();
        builder.Property(x => x.OccurredAt).HasDefaultValueSql("now()");
        builder.Property(x => x.Type).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Payload).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
        builder.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("pending");
        builder.Property(x => x.Attempts).HasDefaultValue(0);
        builder.Property(x => x.NextAttemptAt).HasDefaultValueSql("now()");
        builder.HasIndex(x => x.NextAttemptAt)
            .HasFilter("status = 'pending'")
            .HasDatabaseName("ix_outbox_messages_pending");
    }
}
