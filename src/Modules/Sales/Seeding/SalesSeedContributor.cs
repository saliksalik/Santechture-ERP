using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Sales.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Sales.Seeding;

public sealed class SalesSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly Guid CustomerNovaId = Guid.Parse("72000000-0000-0000-0000-000000000001");
    public static readonly Guid CustomerDesertId = Guid.Parse("72000000-0000-0000-0000-000000000002");
    public static readonly Guid CustomerCashId = Guid.Parse("72000000-0000-0000-0000-000000000003");

    public int Order => 100;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingCodes = (await db.Set<Customer>().Select(customer => customer.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        (Guid Id, string Code, string Name, string ContactName, string Email, string Phone, decimal CreditLimit, int Terms)[] customers =
        [
            (CustomerNovaId, "CUST-1001", "Nova Telecom LLC", "Layla Hassan", "purchasing@nova-telecom.local", "+971-4-555-1100", 250_000m, 30),
            (CustomerDesertId, "CUST-1002", "Desert Site Contractors", "Omar Khalid", "orders@desert-sites.local", "+971-4-555-1200", 8_000m, 30),
            (CustomerCashId, "CUST-1003", "Cash & Carry Trading", "Sara Nasser", "accounts@cashcarry.local", "+971-4-555-1300", 0m, 0)
        ];
        foreach (var customer in customers.Where(entry => !existingCodes.Contains(entry.Code)))
        {
            db.Set<Customer>().Add(new Customer
            {
                Id = customer.Id,
                Code = customer.Code,
                Name = customer.Name,
                ContactName = customer.ContactName,
                Email = customer.Email,
                Phone = customer.Phone,
                CreditLimit = customer.CreditLimit,
                PaymentTermsDays = customer.Terms,
                IsActive = true
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var items = await db.Set<Item>().AsNoTracking()
            .Where(item => item.Code == "ITM-7000" || item.Code == "ITM-2000" || item.Code == "ITM-3000")
            .ToDictionaryAsync(item => item.Code, cancellationToken);
        if (items.Count == 0)
        {
            return;
        }

        var year = DateTimeOffset.UtcNow.Year;
        var validFrom = new DateOnly(year, 1, 1);
        var validTo = new DateOnly(year + 1, 12, 31);
        var existingEntries = await db.Set<PriceListEntry>().AsNoTracking()
            .Select(entry => new { entry.CustomerId, entry.ItemId, entry.ValidFrom })
            .ToListAsync(cancellationToken);
        var existingKeys = existingEntries.Select(entry => (entry.CustomerId, entry.ItemId, entry.ValidFrom)).ToHashSet();
        (Guid CustomerId, string ItemCode, decimal Price)[] prices =
        [
            (CustomerNovaId, "ITM-7000", 1450m),
            (CustomerNovaId, "ITM-2000", 620m),
            (CustomerNovaId, "ITM-3000", 450m),
            (CustomerDesertId, "ITM-7000", 1450m),
            (CustomerDesertId, "ITM-2000", 640m),
            (CustomerCashId, "ITM-7000", 1400m)
        ];
        foreach (var price in prices)
        {
            if (!items.TryGetValue(price.ItemCode, out var item) || existingKeys.Contains((price.CustomerId, item.Id, validFrom)))
            {
                continue;
            }

            db.Set<PriceListEntry>().Add(new PriceListEntry
            {
                CustomerId = price.CustomerId,
                ItemId = item.Id,
                UnitPrice = price.Price,
                ValidFrom = validFrom,
                ValidTo = validTo
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
