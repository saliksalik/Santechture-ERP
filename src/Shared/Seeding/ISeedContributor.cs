namespace Santechture.Shared.Seeding;

public interface ISeedContributor
{
    int Order { get; }

    Task SeedAsync(CancellationToken cancellationToken);
}
