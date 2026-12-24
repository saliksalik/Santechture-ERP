using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Inventory.Services;

/// <summary>Read models and master data for inventory: items, locations, derived on-hand, ledger, alerts and replenishment.</summary>
public sealed class InventoryService(SantechtureDbContext db)
{
    public Task<List<ItemResponse>> ListItemsAsync(CancellationToken cancellationToken = default) =>
        db.Set<Item>().AsNoTracking()
            .OrderBy(item => item.Code)
            .Take(1000)
            .Select(item => new ItemResponse(
                item.Id,
                item.Code,
                item.Name,
                item.Category,
                item.Uom,
                item.PurchaseUom,
                item.UomConversion,
                item.StandardCost,
                item.PriceTolerancePercent,
                item.QuantityTolerancePercent,
                item.MinStock,
                item.MaxStock,
                item.SafetyStock,
                item.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<ItemResponse> CreateItemAsync(CreateItemRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Item code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw AppException.Validation("Item name is required and must be 200 characters or fewer.");
        }

        if (request.StandardCost < 0 || request.MinStock < 0 || request.MaxStock < 0 || request.SafetyStock < 0)
        {
            throw AppException.Validation("Costs and stock thresholds cannot be negative.");
        }

        if ((request.PriceTolerancePercent ?? 0) < 0 || (request.QuantityTolerancePercent ?? 0) < 0)
        {
            throw AppException.Validation("Tolerances cannot be negative.");
        }

        if (await db.Set<Item>().AnyAsync(item => item.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Item '{code}' already exists.");
        }

        var uom = (string.IsNullOrWhiteSpace(request.Uom) ? "EA" : request.Uom.Trim().ToUpperInvariant()).Truncate(16) ?? "EA";
        var purchaseUom = string.IsNullOrWhiteSpace(request.PurchaseUom) ? uom : request.PurchaseUom.Trim().ToUpperInvariant().Truncate(16) ?? uom;
        var item = new Item
        {
            Code = code,
            Name = name,
            Category = request.Category?.Trim().Truncate(60) ?? "general",
            Uom = uom,
            PurchaseUom = purchaseUom,
            UomConversion = request.UomConversion is > 0 ? request.UomConversion.Value : 1m,
            StandardCost = decimal.Round(request.StandardCost, 4),
            PriceTolerancePercent = decimal.Round(request.PriceTolerancePercent ?? 2m, 2),
            QuantityTolerancePercent = decimal.Round(request.QuantityTolerancePercent ?? 0m, 2),
            MinStock = request.MinStock,
            MaxStock = request.MaxStock,
            SafetyStock = request.SafetyStock,
            IsActive = true
        };
        db.Set<Item>().Add(item);
        await db.SaveChangesAsync(cancellationToken);
        return new ItemResponse(
            item.Id,
            item.Code,
            item.Name,
            item.Category,
            item.Uom,
            item.PurchaseUom,
            item.UomConversion,
            item.StandardCost,
            item.PriceTolerancePercent,
            item.QuantityTolerancePercent,
            item.MinStock,
            item.MaxStock,
            item.SafetyStock,
            item.IsActive);
    }

    public async Task<List<WarehouseNode>> GetLocationTreeAsync(CancellationToken cancellationToken = default)
    {
        var warehouses = await db.Set<Warehouse>().AsNoTracking().OrderBy(item => item.Code).Take(200).ToListAsync(cancellationToken);
        var stores = await db.Set<Store>().AsNoTracking().OrderBy(item => item.Code).Take(1000).ToListAsync(cancellationToken);
        var bins = await db.Set<Bin>().AsNoTracking().OrderBy(item => item.Code).Take(5000).ToListAsync(cancellationToken);
        return warehouses
            .Select(warehouse => new WarehouseNode(
                warehouse.Id,
                warehouse.Code,
                warehouse.Name,
                stores.Where(store => store.WarehouseId == warehouse.Id)
                    .Select(store => new StoreNode(
                        store.Id,
                        store.WarehouseId,
                        store.Code,
                        store.Name,
                        bins.Where(bin => bin.StoreId == store.Id).Select(bin => new BinNode(bin.Id, bin.StoreId, bin.Code, bin.Name)).ToList()))
                    .ToList()))
            .ToList();
    }

    public async Task<WarehouseNode> CreateWarehouseAsync(CreateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        var code = RequireCode(request.Code, "Warehouse");
        var name = RequireName(request.Name, "Warehouse");
        if (await db.Set<Warehouse>().AnyAsync(item => item.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Warehouse '{code}' already exists.");
        }

        var warehouse = new Warehouse { Code = code, Name = name };
        db.Set<Warehouse>().Add(warehouse);
        await db.SaveChangesAsync(cancellationToken);
        return new WarehouseNode(warehouse.Id, warehouse.Code, warehouse.Name, []);
    }

    public async Task<StoreNode> CreateStoreAsync(CreateStoreRequest request, CancellationToken cancellationToken = default)
    {
        var code = RequireCode(request.Code, "Store");
        var name = RequireName(request.Name, "Store");
        if (!await db.Set<Warehouse>().AnyAsync(item => item.Id == request.WarehouseId, cancellationToken))
        {
            throw AppException.Validation("Warehouse not found.");
        }

        if (await db.Set<Store>().AnyAsync(item => item.WarehouseId == request.WarehouseId && item.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Store '{code}' already exists in this warehouse.");
        }

        var store = new Store { WarehouseId = request.WarehouseId, Code = code, Name = name };
        db.Set<Store>().Add(store);
        await db.SaveChangesAsync(cancellationToken);
        return new StoreNode(store.Id, store.WarehouseId, store.Code, store.Name, []);
    }

    public async Task<BinNode> CreateBinAsync(CreateBinRequest request, CancellationToken cancellationToken = default)
    {
        var code = RequireCode(request.Code, "Bin");
        var name = RequireName(request.Name, "Bin");
        if (!await db.Set<Store>().AnyAsync(item => item.Id == request.StoreId, cancellationToken))
        {
            throw AppException.Validation("Store not found.");
        }

        if (await db.Set<Bin>().AnyAsync(item => item.StoreId == request.StoreId && item.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Bin '{code}' already exists in this store.");
        }

        var bin = new Bin { StoreId = request.StoreId, Code = code, Name = name };
        db.Set<Bin>().Add(bin);
        await db.SaveChangesAsync(cancellationToken);
        return new BinNode(bin.Id, bin.StoreId, bin.Code, bin.Name);
    }

    public async Task<List<StockOnHandRow>> GetStockAsync(Guid? itemId, Guid? storeId, string? status, CancellationToken cancellationToken = default)
    {
        var query = db.Set<StockLedgerEntry>().AsNoTracking().AsQueryable();
        if (itemId is { } itemFilter)
        {
            query = query.Where(entry => entry.ItemId == itemFilter);
        }

        if (storeId is { } storeFilter)
        {
            query = query.Where(entry => entry.StoreId == storeFilter);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = status.Trim().ToLowerInvariant();
            query = query.Where(entry => entry.Status == normalized);
        }

        var groups = (await query
            .GroupBy(entry => new { entry.ItemId, entry.StoreId, entry.BinId, entry.BatchId, entry.BatchNo, entry.Status })
            .Select(group => new
            {
                group.Key.ItemId,
                group.Key.StoreId,
                group.Key.BinId,
                group.Key.BatchId,
                group.Key.BatchNo,
                group.Key.Status,
                Quantity = group.Sum(entry => entry.Quantity),
                Value = group.Sum(entry => entry.Quantity * entry.UnitCost + entry.ValueAdjustment)
            })
            .Take(5000)
            .ToListAsync(cancellationToken))
            .Where(group => group.Quantity != 0)
            .Take(2000)
            .ToList();
        if (groups.Count == 0)
        {
            return [];
        }

        var itemIds = groups.Select(group => group.ItemId).Distinct().ToList();
        var storeIds = groups.Select(group => group.StoreId).Distinct().ToList();
        var binIds = groups.Select(group => group.BinId).Distinct().ToList();
        var batchIds = groups.Where(group => group.BatchId is not null).Select(group => group.BatchId!.Value).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var stores = await db.Set<Store>().AsNoTracking().Where(store => storeIds.Contains(store.Id)).ToDictionaryAsync(store => store.Id, cancellationToken);
        var bins = await db.Set<Bin>().AsNoTracking().Where(bin => binIds.Contains(bin.Id)).ToDictionaryAsync(bin => bin.Id, cancellationToken);
        var batches = await db.Set<Batch>().AsNoTracking().Where(batch => batchIds.Contains(batch.Id)).ToDictionaryAsync(batch => batch.Id, cancellationToken);

        return groups
            .Select(group =>
            {
                items.TryGetValue(group.ItemId, out var item);
                stores.TryGetValue(group.StoreId, out var store);
                bins.TryGetValue(group.BinId, out var bin);
                DateOnly? expiry = group.BatchId is { } id && batches.TryGetValue(id, out var batch) ? batch.ExpiryDate : null;
                var value = decimal.Round(group.Value, 2);
                return new StockOnHandRow(
                    group.ItemId,
                    item?.Code ?? "?",
                    item?.Name ?? "?",
                    item?.Uom ?? "EA",
                    group.StoreId,
                    store?.Code ?? "?",
                    store?.Name ?? "?",
                    group.BinId,
                    bin?.Code ?? "?",
                    group.BatchId,
                    group.BatchNo,
                    expiry,
                    group.Status,
                    group.Quantity,
                    value,
                    group.Quantity > 0 ? Math.Round(value / group.Quantity, 4) : 0);
            })
            .OrderBy(row => row.ItemCode, StringComparer.Ordinal)
            .ThenBy(row => row.StoreCode, StringComparer.Ordinal)
            .ThenBy(row => row.BinCode, StringComparer.Ordinal)
            .ThenBy(row => row.BatchNo, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<StockLedgerPage> GetLedgerAsync(
        Guid? itemId,
        Guid? storeId,
        Guid? batchId,
        string? sourceType,
        int? page,
        int? pageSize,
        CancellationToken cancellationToken = default)
    {
        var pageNumber = Math.Max(1, page ?? 1);
        var size = Math.Clamp(pageSize ?? 50, 1, 200);
        var query = db.Set<StockLedgerEntry>().AsNoTracking().AsQueryable();
        if (itemId is { } itemFilter)
        {
            query = query.Where(entry => entry.ItemId == itemFilter);
        }

        if (storeId is { } storeFilter)
        {
            query = query.Where(entry => entry.StoreId == storeFilter);
        }

        if (batchId is { } batchFilter)
        {
            query = query.Where(entry => entry.BatchId == batchFilter);
        }

        if (!string.IsNullOrWhiteSpace(sourceType))
        {
            var normalized = sourceType.Trim().ToLowerInvariant();
            query = query.Where(entry => entry.SourceType == normalized);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var entries = await query
            .OrderByDescending(entry => entry.Id)
            .Skip((pageNumber - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);
        if (entries.Count == 0)
        {
            return new StockLedgerPage([], total, pageNumber, size);
        }

        var itemIds = entries.Select(entry => entry.ItemId).Distinct().ToList();
        var storeIds = entries.Select(entry => entry.StoreId).Distinct().ToList();
        var binIds = entries.Select(entry => entry.BinId).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var stores = await db.Set<Store>().AsNoTracking().Where(store => storeIds.Contains(store.Id)).ToDictionaryAsync(store => store.Id, cancellationToken);
        var bins = await db.Set<Bin>().AsNoTracking().Where(bin => binIds.Contains(bin.Id)).ToDictionaryAsync(bin => bin.Id, cancellationToken);
        var rows = entries.Select(entry =>
        {
            items.TryGetValue(entry.ItemId, out var item);
            stores.TryGetValue(entry.StoreId, out var store);
            bins.TryGetValue(entry.BinId, out var bin);
            return new StockLedgerRow(
                entry.Id,
                entry.OccurredAt,
                entry.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                entry.StoreId,
                store?.Code ?? "?",
                store?.Name ?? "?",
                entry.BinId,
                bin?.Code ?? "?",
                entry.BatchId,
                entry.BatchNo,
                entry.Quantity,
                entry.UnitCost,
                entry.ValueAdjustment,
                entry.Status,
                entry.SourceType,
                entry.SourceId,
                entry.SourceNo,
                entry.Notes);
        }).ToList();
        return new StockLedgerPage(rows, total, pageNumber, size);
    }

    public async Task<List<InventoryAlertResponse>> GetAlertsAsync(string? type, CancellationToken cancellationToken = default)
    {
        var types = (type ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(item => item.ToLowerInvariant())
            .ToHashSet();
        var include = (string name) => types.Count == 0 || types.Contains(name);
        var alerts = new List<InventoryAlertResponse>();
        var stock = await GetStockAsync(null, null, null, cancellationToken);
        var items = await db.Set<Item>().AsNoTracking().Where(item => item.IsActive && item.MinStock > 0).OrderBy(item => item.Code).Take(1000).ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (include("min"))
        {
            foreach (var item in items)
            {
                var onHand = stock
                    .Where(row => row.ItemId == item.Id && row.Status == "unrestricted")
                    .Sum(row => row.Quantity);
                if (onHand > item.MinStock)
                {
                    continue;
                }

                var critical = onHand <= item.SafetyStock;
                alerts.Add(new InventoryAlertResponse(
                    "min",
                    critical ? "critical" : "warning",
                    item.Id,
                    item.Code,
                    item.Name,
                    null,
                    null,
                    $"{item.Code} on hand {onHand:0.##} is at or below minimum {item.MinStock:0.##}.",
                    onHand,
                    null));
            }
        }

        if (include("expiry"))
        {
            foreach (var row in stock.Where(row => row.Quantity > 0 && row.ExpiryDate is { } expiry && expiry <= today.AddDays(30)))
            {
                var expiry = row.ExpiryDate!.Value;
                var expired = expiry < today;
                var days = expiry.DayNumber - today.DayNumber;
                alerts.Add(new InventoryAlertResponse(
                    "expiry",
                    expired ? "critical" : "warning",
                    row.ItemId,
                    row.ItemCode,
                    row.ItemName,
                    row.BatchNo,
                    row.StoreCode,
                    expired
                        ? $"Batch {row.BatchNo ?? "-"} of {row.ItemCode} expired {-days} day(s) ago."
                        : $"Batch {row.BatchNo ?? "-"} of {row.ItemCode} expires in {days} day(s).",
                    row.Quantity,
                    expiry));
            }
        }

        if (include("slow"))
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-60);
            var lastMoves = await db.Set<StockLedgerEntry>().AsNoTracking()
                .GroupBy(entry => new { entry.ItemId, entry.StoreId, entry.BinId, entry.BatchId })
                .Select(group => new { group.Key.ItemId, group.Key.StoreId, group.Key.BinId, group.Key.BatchId, Last = group.Max(entry => entry.OccurredAt) })
                .Take(5000)
                .ToListAsync(cancellationToken);
            var lookup = lastMoves.ToDictionary(move => (move.ItemId, move.StoreId, move.BinId, move.BatchId), move => move.Last);
            foreach (var row in stock.Where(row => row.Quantity > 0))
            {
                if (!lookup.TryGetValue((row.ItemId, row.StoreId, row.BinId, row.BatchId), out var last) || last >= cutoff)
                {
                    continue;
                }

                alerts.Add(new InventoryAlertResponse(
                    "slow",
                    "warning",
                    row.ItemId,
                    row.ItemCode,
                    row.ItemName,
                    row.BatchNo,
                    row.StoreCode,
                    $"{row.ItemCode} batch {row.BatchNo ?? "-"} has no movement for 60+ days.",
                    row.Quantity,
                    row.ExpiryDate));
            }
        }

        return alerts
            .OrderByDescending(alert => alert.Severity == "critical")
            .ThenBy(alert => alert.Type, StringComparer.Ordinal)
            .ThenBy(alert => alert.ItemCode, StringComparer.Ordinal)
            .Take(500)
            .ToList();
    }

    public async Task<List<ReplenishmentSuggestion>> GetReplenishmentAsync(CancellationToken cancellationToken = default)
    {
        var stock = await GetStockAsync(null, null, "unrestricted", cancellationToken);
        var items = await db.Set<Item>().AsNoTracking().Where(item => item.IsActive && item.MinStock > 0).OrderBy(item => item.Code).Take(500).ToListAsync(cancellationToken);
        var suggestions = new List<ReplenishmentSuggestion>();
        foreach (var item in items)
        {
            var onHand = stock.Where(row => row.ItemId == item.Id).Sum(row => row.Quantity);
            if (onHand > item.MinStock)
            {
                continue;
            }

            var target = Math.Max(Math.Max(item.MaxStock, item.SafetyStock), item.MinStock);
            var suggested = target - onHand;
            if (suggested <= 0)
            {
                suggested = item.MinStock;
            }

            suggestions.Add(new ReplenishmentSuggestion(
                item.Id,
                item.Code,
                item.Name,
                item.Uom,
                onHand,
                item.MinStock,
                item.SafetyStock,
                item.MaxStock,
                suggested,
                decimal.Round(suggested * item.StandardCost, 2)));
        }

        return suggestions;
    }

    public async Task<List<TransferResponse>> ListTransfersAsync(CancellationToken cancellationToken = default)
    {
        var transfers = await db.Set<StockTransfer>().AsNoTracking().OrderByDescending(item => item.CreatedAt).Take(200).ToListAsync(cancellationToken);
        return await MapTransfersAsync(transfers, cancellationToken);
    }

    public async Task<TransferResponse> GetTransferAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var transfer = await db.Set<StockTransfer>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Stock transfer not found.");
        return (await MapTransfersAsync([transfer], cancellationToken)).Single();
    }

    public async Task<List<CycleCountResponse>> ListCycleCountsAsync(CancellationToken cancellationToken = default)
    {
        var counts = await db.Set<CycleCount>().AsNoTracking().OrderByDescending(item => item.CreatedAt).Take(200).ToListAsync(cancellationToken);
        if (counts.Count == 0)
        {
            return [];
        }

        var itemIds = counts.Select(count => count.ItemId).Distinct().ToList();
        var storeIds = counts.Select(count => count.StoreId).Distinct().ToList();
        var binIds = counts.Select(count => count.BinId).Distinct().ToList();
        var batchIds = counts.Where(item => item.BatchId is not null).Select(item => item.BatchId!.Value).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var stores = await db.Set<Store>().AsNoTracking().Where(store => storeIds.Contains(store.Id)).ToDictionaryAsync(store => store.Id, cancellationToken);
        var bins = await db.Set<Bin>().AsNoTracking().Where(bin => binIds.Contains(bin.Id)).ToDictionaryAsync(bin => bin.Id, cancellationToken);
        var batches = await db.Set<Batch>().AsNoTracking().Where(batch => batchIds.Contains(batch.Id)).ToDictionaryAsync(batch => batch.Id, cancellationToken);
        return counts.Select(count =>
        {
            items.TryGetValue(count.ItemId, out var item);
            stores.TryGetValue(count.StoreId, out var store);
            bins.TryGetValue(count.BinId, out var bin);
            var batchNo = count.BatchId is { } id && batches.TryGetValue(id, out var batch) ? batch.BatchNo : null;
            return new CycleCountResponse(
                count.Id,
                count.CountNo,
                count.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                count.BatchId,
                batchNo,
                count.StoreId,
                store?.Code ?? "?",
                count.BinId,
                bin?.Code ?? "?",
                count.SystemQuantity,
                count.CountedQuantity,
                count.CountedQuantity - count.SystemQuantity,
                count.Status,
                count.Reason,
                count.ApprovedAt);
        }).ToList();
    }

    private async Task<List<TransferResponse>> MapTransfersAsync(IReadOnlyList<StockTransfer> transfers, CancellationToken cancellationToken)
    {
        if (transfers.Count == 0)
        {
            return [];
        }

        var itemIds = transfers.Select(transfer => transfer.ItemId).Distinct().ToList();
        var storeIds = transfers.Select(transfer => transfer.FromStoreId).Concat(transfers.Select(transfer => transfer.ToStoreId)).Distinct().ToList();
        var binIds = transfers.Select(transfer => transfer.FromBinId).Concat(transfers.Select(transfer => transfer.ToBinId)).Distinct().ToList();
        var batchIds = transfers.Where(item => item.BatchId is not null).Select(item => item.BatchId!.Value).Distinct().ToList();
        var items = await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        var stores = await db.Set<Store>().AsNoTracking().Where(store => storeIds.Contains(store.Id)).ToDictionaryAsync(store => store.Id, cancellationToken);
        var bins = await db.Set<Bin>().AsNoTracking().Where(bin => binIds.Contains(bin.Id)).ToDictionaryAsync(bin => bin.Id, cancellationToken);
        var batches = await db.Set<Batch>().AsNoTracking().Where(batch => batchIds.Contains(batch.Id)).ToDictionaryAsync(batch => batch.Id, cancellationToken);
        return transfers.Select(transfer =>
        {
            items.TryGetValue(transfer.ItemId, out var item);
            stores.TryGetValue(transfer.FromStoreId, out var fromStore);
            stores.TryGetValue(transfer.ToStoreId, out var toStore);
            bins.TryGetValue(transfer.FromBinId, out var fromBin);
            bins.TryGetValue(transfer.ToBinId, out var toBin);
            var batchNo = transfer.BatchId is { } id && batches.TryGetValue(id, out var batch) ? batch.BatchNo : null;
            return new TransferResponse(
                transfer.Id,
                transfer.TransferNo,
                transfer.ItemId,
                item?.Code ?? "?",
                item?.Name ?? "?",
                transfer.BatchId,
                batchNo,
                transfer.FromStoreId,
                fromStore?.Code ?? "?",
                transfer.FromBinId,
                fromBin?.Code ?? "?",
                transfer.ToStoreId,
                toStore?.Code ?? "?",
                transfer.ToBinId,
                toBin?.Code ?? "?",
                transfer.Quantity,
                transfer.ScanCode,
                transfer.Status,
                transfer.Reason,
                transfer.ApprovedAt);
        }).ToList();
    }

    private static string RequireCode(string? value, string label)
    {
        var code = value?.Trim().ToUpperInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation($"{label} code is required and must be 40 characters or fewer.");
        }

        return code;
    }

    private static string RequireName(string? value, string label)
    {
        var name = value?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation($"{label} name is required and must be 150 characters or fewer.");
        }

        return name;
    }
}
