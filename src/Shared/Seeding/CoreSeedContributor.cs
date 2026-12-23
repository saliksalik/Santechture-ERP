using Microsoft.EntityFrameworkCore;
using Santechture.Shared.Core;
using Santechture.Shared.Persistence;

namespace Santechture.Shared.Seeding;

public sealed class CoreSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly Guid DemoCompanyId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public static readonly string[] DocumentTypes = ["PR", "PO", "GRN", "INV", "MO", "WO", "JE", "GRT", "TRF", "CNT", "PAY", "PP", "ISS", "LC"];

    public int Order => 0;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (!await db.Companies.AnyAsync(c => c.Id == DemoCompanyId, cancellationToken))
        {
            db.Companies.Add(new Company { Id = DemoCompanyId, Name = "Santechture Demo" });
        }

        var year = DateTimeOffset.UtcNow.Year;
        var existing = await db.DocumentSequences
            .Where(s => s.Year == year)
            .Select(s => s.DocType)
            .ToListAsync(cancellationToken);

        foreach (var docType in DocumentTypes.Except(existing))
        {
            db.DocumentSequences.Add(new DocumentSequence { DocType = docType, Year = year, LastNumber = 0 });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
