using Microsoft.EntityFrameworkCore;
using Santechture.Shared.Core;
using Santechture.Shared.Modules;

namespace Santechture.Shared.Persistence;

public sealed class SantechtureDbContext(
    DbContextOptions<SantechtureDbContext> options,
    IEnumerable<IModule>? modules = null) : DbContext(options)
{
    public DbSet<Company> Companies => Set<Company>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SantechtureDbContext).Assembly);
        if (modules is null)
        {
            return;
        }

        foreach (var module in modules)
        {
            var assembly = module.GetType().Assembly;
            var hasConfigurations = assembly.DefinedTypes.Any(type =>
                type is { IsAbstract: false, IsInterface: false } &&
                type.ImplementedInterfaces.Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)));
            if (hasConfigurations)
            {
                modelBuilder.ApplyConfigurationsFromAssembly(assembly);
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAuditFields();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAuditFields();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampAuditFields()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
    }
}
