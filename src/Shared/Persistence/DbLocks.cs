using Microsoft.EntityFrameworkCore;

namespace Santechture.Shared.Persistence;

/// <summary>
/// Transaction-scoped PostgreSQL advisory locks used to serialise check-then-act operations on ERP documents and stock.
/// Callers must have an active transaction; locks are released automatically on commit/rollback.
/// </summary>
public static class DbLocks
{
    public static Task AcquireAsync(SantechtureDbContext db, string key, CancellationToken cancellationToken = default) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))",
            cancellationToken);

    public static string StockKey(Guid itemId) => $"stock:{itemId:N}";

    public static string SessionKey(Guid userId) => $"session:{userId:N}";

    public static string SalesOrderKey(Guid id) => $"sales_order:{id:N}";

    public static string DeliveryKey(Guid id) => $"delivery:{id:N}";

    public static string QuotationKey(Guid id) => $"quotation:{id:N}";

    public static string PurchaseOrderKey(Guid id) => $"purchase_order:{id:N}";

    public static string RequisitionKey(Guid id) => $"purchase_request:{id:N}";

    public static string PaymentProposalKey(Guid id) => $"payment_proposal:{id:N}";

    public static string VendorInvoiceKey(Guid id) => $"vendor_invoice:{id:N}";

    public static string CustomerReceiptsKey(Guid customerId) => $"customer_receipts:{customerId:N}";

    public static string CustomerCreditKey(Guid customerId) => $"customer_credit:{customerId:N}";

    public static string FixedAssetKey(Guid id) => $"fixed_asset:{id:N}";

    public static string FixedAssetRunKey(int year, int month) => $"fixed_asset_run:{year:D4}{month:D2}";

    public static string ProductionOrderKey(Guid id) => $"production_order:{id:N}";

    public static string TraceSerialKey(string serial) => $"trace_serial:{serial}";

    public static string TraceKeyKey(string idempotencyKey) => $"trace_key:{idempotencyKey}";
}
