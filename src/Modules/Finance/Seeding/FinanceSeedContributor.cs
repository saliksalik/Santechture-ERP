using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Entities;
using Santechture.Shared.Persistence;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Finance.Seeding;

public sealed class FinanceSeedContributor(SantechtureDbContext db) : ISeedContributor
{
    public static readonly (Guid Id, string Code, string Name, string Type)[] Accounts =
    [
        (Guid.Parse("40000000-0000-0000-0000-000000000001"), "1000", "Cash & Bank", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000002"), "1300", "Inventory", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000003"), "1400", "Tax Input", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000004"), "2100", "AP Control", "liability"),
        (Guid.Parse("40000000-0000-0000-0000-000000000005"), "2150", "GRN Accrual", "liability"),
        (Guid.Parse("40000000-0000-0000-0000-000000000006"), "2160", "Landed Cost Clearing", "liability"),
        (Guid.Parse("40000000-0000-0000-0000-000000000007"), "5100", "Cost of Goods / Consumption", "expense"),
        (Guid.Parse("40000000-0000-0000-0000-000000000008"), "5200", "Inventory Adjustments", "expense"),
        (Guid.Parse("40000000-0000-0000-0000-000000000009"), "6100", "Operating Expenses", "expense"),
        (Guid.Parse("40000000-0000-0000-0000-000000000010"), "1310", "Finished Goods", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000011"), "1410", "Work in Process", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000012"), "2190", "Labour & Overhead Applied", "liability"),
        (Guid.Parse("40000000-0000-0000-0000-000000000013"), "1200", "Accounts Receivable", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000014"), "1450", "WHT Receivable", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000015"), "1500", "Property, Plant & Equipment", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000016"), "1590", "Accumulated Depreciation", "asset"),
        (Guid.Parse("40000000-0000-0000-0000-000000000017"), "2200", "Sales Tax Payable", "liability"),
        (Guid.Parse("40000000-0000-0000-0000-000000000018"), "2300", "Customer Advances", "liability"),
        (Guid.Parse("40000000-0000-0000-0000-000000000019"), "4100", "Sales Revenue", "revenue"),
        (Guid.Parse("40000000-0000-0000-0000-000000000020"), "4950", "Gain/Loss on Asset Disposal", "revenue"),
        (Guid.Parse("40000000-0000-0000-0000-000000000021"), "5300", "Depreciation Expense", "expense")
    ];

    private static readonly (string CostCentre, string AccountCode, decimal Amount)[] DefaultBudgets =
    [
        ("CC-OPS", "6100", 1_000_000m),
        ("CC-IT", "6100", 500_000m),
        ("CC-OPS", "1300", 800_000m)
    ];

    public int Order => 30;

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var existingCodes = (await db.Set<Account>().Select(account => account.Code).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        foreach (var account in Accounts)
        {
            if (!existingCodes.Contains(account.Code))
            {
                db.Set<Account>().Add(new Account { Id = account.Id, Code = account.Code, Name = account.Name, Type = account.Type, IsActive = true });
            }
        }

        var year = DateTimeOffset.UtcNow.Year;
        var existingMonths = (await db.Set<FiscalPeriod>().Where(period => period.Year == year).Select(period => period.Month).ToListAsync(cancellationToken)).ToHashSet();
        for (var month = 1; month <= 12; month++)
        {
            if (!existingMonths.Contains(month))
            {
                db.Set<FiscalPeriod>().Add(new FiscalPeriod { Year = year, Month = month, Status = "open" });
            }
        }

        if (!await db.Set<TaxRule>().AnyAsync(rule => rule.Code == "VAT15", cancellationToken))
        {
            db.Set<TaxRule>().Add(new TaxRule { Code = "VAT15", Name = "Standard VAT 15%", RatePercent = 15m, IsActive = true });
        }

        if (!await db.Set<TaxRule>().AnyAsync(rule => rule.Code == "WHT1", cancellationToken))
        {
            db.Set<TaxRule>().Add(new TaxRule { Code = "WHT1", Name = "Withholding Tax 1%", RatePercent = 1m, IsActive = true });
        }

        await db.SaveChangesAsync(cancellationToken);

        var accountIds = await db.Set<Account>().ToDictionaryAsync(account => account.Code, account => account.Id, cancellationToken);
        var existingBudgets = (await db.Set<Budget>()
            .Where(budget => budget.FiscalYear == year)
            .Select(budget => new { budget.CostCentre, budget.AccountId })
            .ToListAsync(cancellationToken))
            .Select(item => $"{item.CostCentre}|{item.AccountId}")
            .ToHashSet(StringComparer.Ordinal);
        foreach (var (costCentre, accountCode, amount) in DefaultBudgets)
        {
            if (!accountIds.TryGetValue(accountCode, out var accountId) || existingBudgets.Contains($"{costCentre}|{accountId}"))
            {
                continue;
            }

            db.Set<Budget>().Add(new Budget { FiscalYear = year, CostCentre = costCentre, AccountId = accountId, Amount = amount });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
