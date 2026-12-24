using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Maintenance.Contracts;
using Santechture.Modules.Maintenance.Services;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Production.Entities;
using Santechture.Modules.Quality.Contracts;
using Santechture.Modules.Quality.Services;
using Santechture.Modules.Reporting.Contracts;
using Santechture.Modules.Reporting.Entities;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Sales.Entities;
using Santechture.Modules.Sales.Services;
using Santechture.Modules.Trace.Contracts;
using Santechture.Modules.Trace.Services;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Reporting.Services;

/// <summary>Read-optimised reporting aggregates and materialised executive snapshot refreshed by the worker.</summary>
public sealed class ReportingService(
    SantechtureDbContext db,
    SalesService sales,
    QualityService quality,
    MaintenanceService maintenance,
    TraceService trace)
{
    private const string ExecutiveKey = "executive";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ExecutiveDashboardResponse> GetExecutiveAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = await db.Set<ReportingSnapshot>().AsNoTracking().SingleOrDefaultAsync(item => item.Key == ExecutiveKey, cancellationToken);
        if (snapshot is null)
        {
            return await RefreshAsync(cancellationToken);
        }

        var metrics = JsonSerializer.Deserialize<ExecutiveMetricsResponse>(snapshot.Payload, JsonOptions)
            ?? throw new InvalidOperationException("Executive snapshot payload is invalid.");
        return new ExecutiveDashboardResponse(snapshot.RefreshedAt, metrics);
    }

    public async Task<ExecutiveDashboardResponse> RefreshAsync(CancellationToken cancellationToken = default)
    {
        var metrics = await ComputeExecutiveAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var payload = JsonSerializer.Serialize(metrics, JsonOptions);
        var id = Guid.CreateVersion7();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO reporting.snapshots (id, created_at, updated_at, key, payload, refreshed_at)
            VALUES ({id}, {now}, {now}, {ExecutiveKey}, CAST({payload} AS jsonb), {now})
            ON CONFLICT (key) DO UPDATE
            SET payload = EXCLUDED.payload, refreshed_at = EXCLUDED.refreshed_at, updated_at = EXCLUDED.updated_at
            """,
            cancellationToken);
        return new ExecutiveDashboardResponse(now, metrics);
    }

    public async Task<ProcurementReportResponse> GetProcurementReportAsync(CancellationToken cancellationToken = default)
    {
        var orders = await db.Set<PurchaseOrder>().AsNoTracking()
            .Include(order => order.Lines)
            .Where(order => order.Status != "draft" && order.Status != "cancelled" && order.Status != "submitted")
            .OrderByDescending(order => order.OrderDate)
            .Take(2000)
            .ToListAsync(cancellationToken);
        var vendorIds = orders.Select(order => order.VendorId).Distinct().ToList();
        var itemIds = orders.SelectMany(order => order.Lines).Select(line => line.ItemId).Distinct().ToList();
        var vendors = vendorIds.Count == 0
            ? new Dictionary<Guid, Vendor>()
            : await db.Set<Vendor>().AsNoTracking().Where(vendor => vendorIds.Contains(vendor.Id)).ToDictionaryAsync(vendor => vendor.Id, cancellationToken);
        var items = itemIds.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var categorySpend = orders
            .SelectMany(order => order.Lines.Select(line => new
            {
                Category = line.ItemId is var itemId && items.TryGetValue(itemId, out var item) ? item.Category : "general",
                Amount = line.Quantity * line.UnitPrice
            }))
            .GroupBy(entry => entry.Category)
            .Select(group => new SpendByCategoryRow(group.Key, decimal.Round(group.Sum(entry => entry.Amount), 2)))
            .OrderByDescending(row => row.Amount)
            .ToList();
        var vendorSpend = orders
            .GroupBy(order => order.VendorId)
            .Select(group =>
            {
                vendors.TryGetValue(group.Key, out var vendor);
                return new VendorSpendRow(
                    group.Key,
                    vendor?.Code ?? "?",
                    vendor?.Name ?? "?",
                    decimal.Round(group.Sum(order => order.TotalAmount), 2),
                    group.Count());
            })
            .OrderByDescending(row => row.TotalSpend)
            .Take(10)
            .ToList();

        var prToPoDays = await (
            from order in db.Set<PurchaseOrder>().AsNoTracking()
            join request in db.Set<PurchaseRequest>().AsNoTracking() on order.PrId equals request.Id
            select new { order.OrderDate, request.CreatedAt }
        ).Take(5000).ToListAsync(cancellationToken);
        var dayValues = prToPoDays
            .Select(row => (decimal)Math.Round(Math.Max(0, (row.OrderDate - row.CreatedAt).TotalDays), 1))
            .OrderBy(value => value)
            .ToList();
        decimal? averageDays = dayValues.Count > 0 ? decimal.Round(dayValues.Average(), 1) : null;
        decimal? medianDays = dayValues.Count > 0
            ? dayValues.Count % 2 == 1
                ? dayValues[dayValues.Count / 2]
                : decimal.Round((dayValues[dayValues.Count / 2 - 1] + dayValues[dayValues.Count / 2]) / 2m, 1)
            : null;

        var invoices = await db.Set<VendorInvoice>().AsNoTracking()
            .Where(invoice => invoice.Status != "paid")
            .Select(invoice => new { invoice.HoldReason, invoice.MatchResult, invoice.TotalAmount })
            .Take(5000)
            .ToListAsync(cancellationToken);
        var matchExceptions = invoices
            .GroupBy(invoice => string.IsNullOrWhiteSpace(invoice.HoldReason) ? invoice.MatchResult : invoice.HoldReason!)
            .Select(group => new MatchExceptionRow(group.Key, group.Count(), decimal.Round(group.Sum(invoice => invoice.TotalAmount), 2)))
            .OrderByDescending(row => row.Count)
            .Take(50)
            .ToList();

        var rows = orders.Select(order =>
        {
            vendors.TryGetValue(order.VendorId, out var vendor);
            return new PurchaseOrderRow(order.PoNo, vendor?.Name ?? "?", order.Status, order.TotalAmount, order.OrderDate);
        }).ToList();
        return new ProcurementReportResponse(
            DateTimeOffset.UtcNow,
            decimal.Round(orders.Sum(order => order.TotalAmount), 2),
            orders.Count,
            averageDays,
            medianDays,
            categorySpend,
            vendorSpend,
            matchExceptions,
            rows);
    }

    public async Task<InventoryReportResponse> GetInventoryReportAsync(CancellationToken cancellationToken = default)
    {
        var items = await db.Set<Item>().AsNoTracking().OrderBy(item => item.Code).Take(2000).ToListAsync(cancellationToken);
        var itemIds = items.Select(item => item.Id).ToList();
        var balances = await db.Set<StockLedgerEntry>().AsNoTracking()
            .Where(entry => itemIds.Contains(entry.ItemId))
            .GroupBy(entry => entry.ItemId)
            .Select(group => new
            {
                ItemId = group.Key,
                Quantity = group.Sum(entry => entry.Quantity),
                Value = group.Sum(entry => entry.Quantity * entry.UnitCost + entry.ValueAdjustment)
            })
            .Take(5000)
            .ToListAsync(cancellationToken);
        var balanceByItem = balances.ToDictionary(balance => balance.ItemId);
        var rows = items.Select(item =>
        {
            balanceByItem.TryGetValue(item.Id, out var balance);
            var onHand = decimal.Round(balance?.Quantity ?? 0m, 4);
            var value = decimal.Round(balance?.Value ?? 0m, 2);
            return new InventoryItemRow(
                item.Id,
                item.Code,
                item.Name,
                item.Category,
                onHand,
                value,
                item.MinStock,
                item.MinStock > 0 && onHand < item.MinStock);
        }).ToList();

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var horizon = today.AddDays(30);
        var batchQuantities = await db.Set<StockLedgerEntry>().AsNoTracking()
            .Where(entry => entry.BatchId != null)
            .GroupBy(entry => entry.BatchId!.Value)
            .Select(group => new { BatchId = group.Key, Quantity = group.Sum(entry => entry.Quantity) })
            .Take(5000)
            .ToListAsync(cancellationToken);
        var positiveQuantities = batchQuantities.Where(row => row.Quantity > 0).ToDictionary(row => row.BatchId, row => row.Quantity);
        var batchIds = positiveQuantities.Keys.ToList();
        var batches = batchIds.Count == 0
            ? []
            : await db.Set<Batch>().AsNoTracking()
                .Where(batch => batchIds.Contains(batch.Id) && batch.ExpiryDate != null && batch.ExpiryDate <= horizon)
                .Take(1000)
                .ToListAsync(cancellationToken);
        var itemById = items.ToDictionary(item => item.Id);
        var expiring = new List<ExpiringBatchRow>();
        var expiredCount = 0;
        var expiringSoonCount = 0;
        foreach (var batch in batches)
        {
            var expiry = batch.ExpiryDate!.Value;
            if (expiry < today)
            {
                expiredCount++;
            }
            else
            {
                expiringSoonCount++;
            }

            itemById.TryGetValue(batch.ItemId, out var item);
            expiring.Add(new ExpiringBatchRow(batch.ItemId, item?.Code ?? "?", item?.Name ?? "?", batch.BatchNo, expiry, decimal.Round(positiveQuantities[batch.Id], 4)));
        }

        return new InventoryReportResponse(
            DateTimeOffset.UtcNow,
            decimal.Round(rows.Sum(row => row.Value), 2),
            rows.Count(row => row.OnHand > 0),
            rows.Count(row => row.LowStock),
            expiringSoonCount,
            expiredCount,
            rows,
            expiring.OrderBy(row => row.ExpiryDate).ToList());
    }

    public async Task<ProductionReportResponse> GetProductionReportAsync(CancellationToken cancellationToken = default)
    {
        var orders = await db.Set<ProductionOrder>().AsNoTracking()
            .Where(order => order.Status == "received" || order.Status == "closed")
            .OrderByDescending(order => order.ReceivedAt)
            .Take(100)
            .ToListAsync(cancellationToken);
        var itemIds = orders.Select(order => order.ItemId).Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var rows = orders.Select(order =>
        {
            items.TryGetValue(order.ItemId, out var item);
            return new ProductionYieldRow(
                order.Id,
                order.OrderNo,
                item?.Code ?? "?",
                item?.Name ?? "?",
                order.QuantityPlanned,
                order.QuantityGood,
                order.QuantityScrap,
                YieldPercent(order.QuantityGood, order.QuantityScrap),
                order.StandardTotalCost,
                order.ActualTotalCost,
                order.Status,
                order.ReceivedAt);
        }).ToList();
        var averageYield = YieldPercent(orders.Sum(order => order.QuantityGood), orders.Sum(order => order.QuantityScrap));
        return new ProductionReportResponse(DateTimeOffset.UtcNow, averageYield, orders.Count, rows);
    }

    public Task<QualityAnalyticsResponse> GetQualityReportAsync(CancellationToken cancellationToken = default) =>
        quality.GetAnalyticsAsync(cancellationToken);

    public Task<ReliabilityResponse> GetMaintenanceReportAsync(CancellationToken cancellationToken = default) =>
        maintenance.GetReliabilityAsync(cancellationToken);

    public Task<ControlTowerResponse> GetTraceReportAsync(CancellationToken cancellationToken = default) =>
        trace.GetControlTowerAsync(null, cancellationToken);

    public Task<ArAgeingResponse> GetArAgeingReportAsync(CancellationToken cancellationToken = default) =>
        sales.GetArAgeingAsync(cancellationToken);

    private static decimal YieldPercent(decimal quantityGood, decimal quantityScrap)
    {
        var output = quantityGood + quantityScrap;
        return output > 0 ? decimal.Round(quantityGood / output * 100m, 1) : 0m;
    }

    private async Task<ExecutiveMetricsResponse> ComputeExecutiveAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var yearStart = new DateTimeOffset(now.Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var revenueYtd = await db.Set<SalesInvoice>().AsNoTracking()
            .Where(invoice => invoice.InvoiceDate >= yearStart)
            .SumAsync(invoice => invoice.Subtotal, cancellationToken);
        var invoiceOutstanding = await db.Set<SalesInvoice>().AsNoTracking()
            .Where(invoice => invoice.OutstandingAmount > 0)
            .SumAsync(invoice => invoice.OutstandingAmount, cancellationToken);
        var openOrders = await db.Set<SalesOrder>().AsNoTracking()
            .CountAsync(order => SalesService.OpenOrderStatuses.Contains(order.Status), cancellationToken);
        var creditHeld = await db.Set<SalesOrder>().AsNoTracking().CountAsync(order => order.Status == "credit_hold", cancellationToken);

        var procuredOrders = db.Set<PurchaseOrder>().AsNoTracking()
            .Where(order => order.Status != "draft" && order.Status != "cancelled" && order.Status != "submitted");
        var procurementSpend = await procuredOrders.SumAsync(order => order.TotalAmount, cancellationToken);
        var openPurchaseOrders = await db.Set<PurchaseOrder>().AsNoTracking()
            .CountAsync(order => order.Status == "confirmed" || order.Status == "partially_received", cancellationToken);
        var pendingMatch = await db.Set<VendorInvoice>().AsNoTracking()
            .CountAsync(invoice => invoice.Status == "hold" || invoice.Status == "blocked", cancellationToken);

        var itemBalances = await db.Set<StockLedgerEntry>().AsNoTracking()
            .GroupBy(entry => entry.ItemId)
            .Select(group => new
            {
                ItemId = group.Key,
                Quantity = group.Sum(entry => entry.Quantity),
                Value = group.Sum(entry => entry.Quantity * entry.UnitCost + entry.ValueAdjustment)
            })
            .ToListAsync(cancellationToken);
        var inventoryValue = decimal.Round(itemBalances.Sum(balance => decimal.Round(balance.Value, 2)), 2);
        var onHandByItem = itemBalances.ToDictionary(balance => balance.ItemId, balance => decimal.Round(balance.Quantity, 4));
        var minStocks = await db.Set<Item>().AsNoTracking()
            .Where(item => item.MinStock > 0)
            .Select(item => new { item.Id, item.MinStock })
            .ToListAsync(cancellationToken);
        var lowStockItems = minStocks.Count(item => !onHandByItem.TryGetValue(item.Id, out var onHand) || onHand < item.MinStock);
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var horizon = today.AddDays(30);
        var batchTotals = await db.Set<StockLedgerEntry>().AsNoTracking()
            .Where(entry => entry.BatchId != null)
            .GroupBy(entry => entry.BatchId!.Value)
            .Select(group => new { BatchId = group.Key, Quantity = group.Sum(entry => entry.Quantity) })
            .ToListAsync(cancellationToken);
        var positiveBatchIds = batchTotals.Where(row => row.Quantity > 0).Select(row => row.BatchId).ToList();
        var expiringSoonBatches = positiveBatchIds.Count == 0
            ? 0
            : await db.Set<Batch>().AsNoTracking()
                .CountAsync(
                    batch => positiveBatchIds.Contains(batch.Id) && batch.ExpiryDate != null && batch.ExpiryDate >= today && batch.ExpiryDate <= horizon,
                    cancellationToken);

        var producedOrders = await db.Set<ProductionOrder>().AsNoTracking()
            .Where(order => order.Status == "received" || order.Status == "closed")
            .Select(order => new { order.QuantityGood, order.QuantityScrap })
            .ToListAsync(cancellationToken);
        var averageYield = YieldPercent(producedOrders.Sum(order => order.QuantityGood), producedOrders.Sum(order => order.QuantityScrap));
        var openProduction = await db.Set<ProductionOrder>().AsNoTracking()
            .CountAsync(order => order.Status == "released" || order.Status == "in_progress", cancellationToken);

        var reliability = await maintenance.GetReliabilityAsync(cancellationToken);
        var qualityAnalytics = await quality.GetAnalyticsAsync(cancellationToken);
        var tower = await trace.GetControlTowerAsync(null, cancellationToken);

        return new ExecutiveMetricsResponse(
            decimal.Round(revenueYtd, 2),
            decimal.Round(invoiceOutstanding, 2),
            openOrders,
            creditHeld,
            decimal.Round(procurementSpend, 2),
            openPurchaseOrders,
            pendingMatch,
            inventoryValue,
            lowStockItems,
            expiringSoonBatches,
            averageYield,
            openProduction,
            reliability.AverageAvailabilityPercent,
            reliability.OpenWorkOrders,
            qualityAnalytics.PassRatePercent,
            qualityAnalytics.OpenNcms,
            qualityAnalytics.CapaClosureRatePercent,
            tower.Kpis.TotalUnits,
            tower.Kpis.WipUnits,
            tower.Kpis.OpenExceptions,
            tower.Kpis.ScansToday,
            tower.Kpis.DuplicateRejections);
    }
}
