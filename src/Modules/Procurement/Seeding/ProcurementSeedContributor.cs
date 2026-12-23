using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Procurement.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Procurement.Seeding;

public sealed class ProcurementSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly (Guid Id, string Code, string Name, string Category, string TaxNumber, string Email, string Phone)[] Vendors =
    [
        (Guid.Parse("70000000-0000-0000-0000-000000000001"), "V-1000", "Etisalat Wholesale Supplies", "materials", "TRN-100400112233", "sales@etisalat-supplies.local", "+971-4-555-0100"),
        (Guid.Parse("70000000-0000-0000-0000-000000000002"), "V-2000", "Nokia Network Partners", "equipment", "TRN-100200445566", "orders@nokia-partners.local", "+971-4-555-0200"),
        (Guid.Parse("70000000-0000-0000-0000-000000000003"), "V-3000", "Gulf Office Trading", "facilities", "TRN-100300778899", "billing@gulf-office.local", "+971-4-555-0300")
    ];

    public int Order => 50;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingCodes = (await db.Set<Vendor>().Select(vendor => vendor.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in Vendors.Where(entry => !existingCodes.Contains(entry.Code)))
        {
            db.Set<Vendor>().Add(new Vendor
            {
                Id = entry.Id,
                Code = entry.Code,
                Name = entry.Name,
                Category = entry.Category,
                TaxNumber = entry.TaxNumber,
                Email = entry.Email,
                Phone = entry.Phone,
                IsActive = true
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
