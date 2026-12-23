using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

/// <summary>AP subledger: released (posted, unpaid) vendor invoices must equal the GL AP control balance.</summary>
public sealed class ProcurementApSubledgerProvider(SantechtureDbContext db) : IApSubledgerProvider
{
    public async Task<ApSubledgerSnapshot> GetOutstandingAsync(CancellationToken cancellationToken = default)
    {
        var amounts = await db.Set<VendorInvoice>().AsNoTracking()
            .Where(invoice => invoice.Status == "released")
            .Select(invoice => invoice.TotalAmount)
            .ToListAsync(cancellationToken);
        return new ApSubledgerSnapshot(amounts.Sum(), amounts.Count);
    }
}
