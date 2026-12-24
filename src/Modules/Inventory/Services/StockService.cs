using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Inventory.Services;

/// <summary>Append-only stock ledger writer: every quantity or value change is a new ledger row in the caller's transaction.</summary>
public sealed class StockService(SantechtureDbContext db, DocumentNumberService numbers, LedgerService ledger)
{
    public static readonly HashSet<string> Statuses = new(StringComparer.Ordinal) { "unrestricted", "qc_hold", "blocked", "rejected", "wip", "scrap" };

    public async Task<StockLedgerEntry> ReceiveAsync(StockReceiptRequest request, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(request.ItemId), cancellationToken);
        var status = request.Status.Trim().ToLowerInvariant();
        if (!Statuses.Contains(status))
        {
            throw AppException.Validation($"Unknown stock status '{request.Status}'.");
        }

        if (request.Quantity <= 0)
        {
            throw AppException.Validation("Received quantity must be greater than zero.");
        }

        if (request.UnitCost < 0)
        {
            throw AppException.Validation("Unit cost cannot be negative.");
        }

        var item = await RequireItemAsync(request.ItemId, cancellationToken);
        if (!item.IsActive)
        {
            throw AppException.Validation("Item is inactive.");
        }

        var bin = await RequireBinAsync(request.BinId, cancellationToken);
        if (bin.StoreId != request.StoreId)
        {
            throw AppException.Validation("Bin does not belong to the selected store.");
        }

        Batch? batch = null;
        var batchNo = string.IsNullOrWhiteSpace(request.BatchNo) ? null : request.BatchNo.Trim();
        if (batchNo is not null)
        {
            if (batchNo.Length > 80)
            {
                throw AppException.Validation("Batch number must be 80 characters or fewer.");
            }

            batch = await db.Set<Batch>().SingleOrDefaultAsync(b => b.ItemId == request.ItemId && b.BatchNo == batchNo, cancellationToken);
            if (batch is null)
            {
                batch = new Batch { ItemId = request.ItemId, BatchNo = batchNo, ExpiryDate = request.ExpiryDate };
                db.Set<Batch>().Add(batch);
            }
            else if (request.ExpiryDate is { } expiry && batch.ExpiryDate is null)
            {
                batch.ExpiryDate = expiry;
            }
        }

        var entry = new StockLedgerEntry
        {
            OccurredAt = DateTimeOffset.UtcNow,
            ItemId = request.ItemId,
            StoreId = request.StoreId,
            BinId = request.BinId,
            BatchId = batch?.Id,
            BatchNo = batchNo,
            Quantity = request.Quantity,
            UnitCost = decimal.Round(request.UnitCost, 4),
            Status = status,
            SourceType = request.SourceType,
            SourceId = request.SourceId,
            SourceNo = request.SourceNo,
            Notes = request.Notes.Truncate(300),
            CreatedBy = request.CreatedBy
        };
        db.Set<StockLedgerEntry>().Add(entry);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return entry;
    }

    public Task<IssueStockResponse> IssueAsync(IssueStockRequest request, Guid actorUserId, CancellationToken cancellationToken = default) =>
        IssueInternalAsync(request, actorUserId, "stock_issue", null, null, "5100", "1300", null, cancellationToken);

    public Task<IssueStockResponse> IssueToProductionAsync(
        Guid productionOrderId,
        string productionOrderNo,
        Guid itemId,
        Guid storeId,
        decimal quantity,
        string costCentre,
        string? notes,
        Guid actorUserId,
        CancellationToken cancellationToken = default) =>
        IssueInternalAsync(
            new IssueStockRequest(itemId, storeId, null, quantity, "fifo", costCentre, notes ?? $"Production issue {productionOrderNo}"),
            actorUserId,
            "production_issue",
            productionOrderId,
            productionOrderNo,
            "1410",
            "1300",
            $"Production material issue {productionOrderNo}",
            cancellationToken);

    public Task<IssueStockResponse> IssueForDispatchAsync(
        Guid deliveryId,
        string deliveryNo,
        string salesOrderNo,
        Guid itemId,
        Guid storeId,
        decimal quantity,
        Guid actorUserId,
        CancellationToken cancellationToken = default) =>
        IssueInternalAsync(
            new IssueStockRequest(itemId, storeId, null, quantity, "fifo", "CC-OPS", $"Sales dispatch {deliveryNo}"),
            actorUserId,
            "sales_dispatch",
            deliveryId,
            deliveryNo,
            "5100",
            "1300",
            $"COGS for {salesOrderNo} ({deliveryNo})",
            cancellationToken);

    private async Task<IssueStockResponse> IssueInternalAsync(
        IssueStockRequest request,
        Guid actorUserId,
        string sourceType,
        Guid? sourceIdOverride,
        string? sourceNoOverride,
        string debitAccount,
        string creditAccount,
        string? journalDescription,
        CancellationToken cancellationToken)
    {
        if (request.Quantity <= 0)
        {
            throw AppException.Validation("Issue quantity must be greater than zero.");
        }

        var item = await RequireItemAsync(request.ItemId, cancellationToken);
        if (!item.IsActive)
        {
            throw AppException.Validation("Item is inactive.");
        }

        if (request.BinId is { } requestedBin)
        {
            var bin = await RequireBinAsync(requestedBin, cancellationToken);
            if (bin.StoreId != request.StoreId)
            {
                throw AppException.Validation("Selected bin does not belong to the store.");
            }
        }
        else if (!await db.Set<Store>().AnyAsync(store => store.Id == request.StoreId, cancellationToken))
        {
            throw AppException.Validation("Store not found.");
        }

        var mode = string.Equals(request.Mode, "fefo", StringComparison.OrdinalIgnoreCase) ? "fefo" : "fifo";
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(request.ItemId), cancellationToken);
        var layers = (await GetBalancesAsync(request.ItemId, request.StoreId, request.BinId, "unrestricted", cancellationToken))
            .Where(layer => layer.Quantity > 0)
            .OrderBy(layer => mode == "fefo" ? (layer.ExpiryDate ?? DateOnly.MaxValue) : DateOnly.MinValue)
            .ThenBy(layer => layer.FirstInboundId)
            .ToList();
        var takes = TakeLayers(layers, request.Quantity, item.Code);
        var issueNo = await numbers.NextAsync("ISS", cancellationToken);
        var issueId = Guid.CreateVersion7();
        var sourceId = sourceIdOverride ?? issueId;
        var sourceNo = sourceNoOverride ?? issueNo;
        var now = DateTimeOffset.UtcNow;
        var lines = new List<IssueLine>(takes.Count);
        var entries = new List<StockLedgerEntry>(takes.Count);
        foreach (var take in takes)
        {
            var layer = take.Layer;
            var unitCost = layer.AverageCost;
            var cost = decimal.Round(take.Quantity * unitCost, 2);
            lines.Add(new IssueLine(layer.BatchId, layer.BatchNo, layer.ExpiryDate, layer.BinId, take.Quantity, unitCost, cost));
            entries.Add(NewEntry(item.Id, layer, -take.Quantity, unitCost, "unrestricted", sourceType, sourceId, sourceNo, request.Notes, actorUserId, now));
        }

        db.Set<StockLedgerEntry>().AddRange(entries);
        await db.SaveChangesAsync(cancellationToken);
        var totalCost = lines.Sum(line => line.Cost);
        Journal? journal = null;
        if (totalCost > 0)
        {
            journal = await ledger.PostAsync(
                new JournalPostingRequest(
                    now,
                    sourceType,
                    sourceId,
                    sourceNo,
                    journalDescription ?? $"Stock issue {item.Code}",
                    [
                        new JournalPostingLine(debitAccount, request.CostCentre, $"Issue {item.Code} ({sourceNo})", totalCost, 0),
                        new JournalPostingLine(creditAccount, null, $"Issue {item.Code} ({sourceNo})", 0, totalCost)
                    ]),
                cancellationToken);
        }

        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return new IssueStockResponse(issueNo, lines, totalCost, journal?.Id);
    }

    public async Task ChangeStatusAsync(ChangeStockStatusRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var from = request.FromStatus.Trim().ToLowerInvariant();
        var to = request.ToStatus.Trim().ToLowerInvariant();
        if (!Statuses.Contains(from) || !Statuses.Contains(to))
        {
            throw AppException.Validation("Unknown stock status.");
        }

        if (from == to)
        {
            throw AppException.Validation("Source and target status must be different.");
        }

        if (request.Quantity <= 0)
        {
            throw AppException.Validation("Quantity must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw AppException.Validation("A reason is required to change stock status.");
        }

        var bin = await RequireBinAsync(request.BinId, cancellationToken);
        if (bin.StoreId != request.StoreId)
        {
            throw AppException.Validation("Bin does not belong to the selected store.");
        }

        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(request.ItemId), cancellationToken);
        var layers = (await GetBalancesAsync(request.ItemId, request.StoreId, request.BinId, from, cancellationToken))
            .Where(layer => layer.Quantity > 0 && (request.BatchId == null || layer.BatchId == request.BatchId))
            .OrderBy(layer => layer.FirstInboundId)
            .ToList();
        var takes = TakeLayers(layers, request.Quantity);
        var now = DateTimeOffset.UtcNow;
        var sourceId = Guid.CreateVersion7();
        foreach (var take in takes)
        {
            var layer = take.Layer;
            var unitCost = layer.AverageCost;
            db.Set<StockLedgerEntry>().AddRange(
                NewEntry(request.ItemId, layer, -take.Quantity, unitCost, from, "status_change", sourceId, "STATUS", request.Reason, actorUserId, now),
                NewEntry(request.ItemId, layer, take.Quantity, unitCost, to, "status_change", sourceId, "STATUS", request.Reason, actorUserId, now));
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }
    }

    public async Task<StockTransfer> CreateTransferAsync(CreateTransferRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (request.Quantity <= 0)
        {
            throw AppException.Validation("Transfer quantity must be greater than zero.");
        }

        _ = await RequireItemAsync(request.ItemId, cancellationToken);
        if (request.BatchId is { } batchId && !await db.Set<Batch>().AnyAsync(batch => batch.Id == batchId && batch.ItemId == request.ItemId, cancellationToken))
        {
            throw AppException.Validation("Batch not found for the selected item.");
        }

        var fromBin = await RequireBinAsync(request.FromBinId, cancellationToken);
        if (fromBin.StoreId != request.FromStoreId)
        {
            throw AppException.Validation("Source bin does not belong to the source store.");
        }

        var toBin = await RequireBinAsync(request.ToBinId, cancellationToken);
        if (toBin.StoreId != request.ToStoreId)
        {
            throw AppException.Validation("Destination bin does not belong to the destination store.");
        }

        if (fromBin.Id == toBin.Id)
        {
            throw AppException.Validation("Source and destination bins must be different.");
        }

        var scanCode = request.ScanCode?.Trim() ?? string.Empty;
        if (scanCode.Length == 0)
        {
            throw AppException.Validation("Scan code is required for transfer validation.");
        }

        var transfer = new StockTransfer
        {
            TransferNo = await numbers.NextAsync("TRF", cancellationToken),
            ItemId = request.ItemId,
            BatchId = request.BatchId,
            FromStoreId = request.FromStoreId,
            FromBinId = request.FromBinId,
            ToStoreId = request.ToStoreId,
            ToBinId = request.ToBinId,
            Quantity = request.Quantity,
            ScanCode = scanCode,
            Status = "pending",
            RequestedBy = actorUserId,
            Reason = request.Reason?.Trim().Truncate(300)
        };
        db.Set<StockTransfer>().Add(transfer);
        await db.SaveChangesAsync(cancellationToken);
        return transfer;
    }

    public async Task<StockTransfer> ApproveTransferAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var transfer = await db.Set<StockTransfer>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Stock transfer not found.");
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(transfer.ItemId), cancellationToken);
        await db.Entry(transfer).ReloadAsync(cancellationToken);
        if (transfer.Status != "pending")
        {
            throw AppException.Validation("Stock transfer is not pending.");
        }

        if (transfer.RequestedBy == actorUserId)
        {
            throw new AppException(ErrorCodes.DutyConflict, 403, "Duty conflict", "The requester cannot approve the same stock transfer.");
        }

        var item = await RequireItemAsync(transfer.ItemId, cancellationToken);
        var batch = transfer.BatchId is { } batchId
            ? await db.Set<Batch>().SingleOrDefaultAsync(entry => entry.Id == batchId, cancellationToken)
            : null;
        var scanCode = transfer.ScanCode.Trim();
        var matchesItem = string.Equals(scanCode, item.Code, StringComparison.OrdinalIgnoreCase);
        var matchesBatch = batch is not null && string.Equals(scanCode, batch.BatchNo, StringComparison.OrdinalIgnoreCase);
        if (!matchesItem && !matchesBatch)
        {
            throw AppException.Validation($"Scan code '{scanCode}' does not match item {item.Code} or its batch.");
        }

        var layers = (await GetBalancesAsync(transfer.ItemId, transfer.FromStoreId, transfer.FromBinId, "unrestricted", cancellationToken))
            .Where(layer => layer.Quantity > 0 && (transfer.BatchId == null || layer.BatchId == transfer.BatchId))
            .OrderBy(layer => layer.FirstInboundId)
            .ToList();
        var takes = TakeLayers(layers, transfer.Quantity);
        var now = DateTimeOffset.UtcNow;
        foreach (var take in takes)
        {
            var layer = take.Layer;
            var unitCost = layer.AverageCost;
            db.Set<StockLedgerEntry>().AddRange(
                NewEntry(transfer.ItemId, layer, -take.Quantity, unitCost, "unrestricted", "transfer_out", transfer.Id, transfer.TransferNo, transfer.Reason, actorUserId, now),
                new StockLedgerEntry
                {
                    OccurredAt = now,
                    ItemId = transfer.ItemId,
                    StoreId = transfer.ToStoreId,
                    BinId = transfer.ToBinId,
                    BatchId = layer.BatchId,
                    BatchNo = layer.BatchNo,
                    Quantity = take.Quantity,
                    UnitCost = unitCost,
                    Status = "unrestricted",
                    SourceType = "transfer_in",
                    SourceId = transfer.Id,
                    SourceNo = transfer.TransferNo,
                    Notes = transfer.Reason.Truncate(300),
                    CreatedBy = actorUserId
                });
        }

        transfer.Status = "completed";
        transfer.ApprovedBy = actorUserId;
        transfer.ApprovedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return transfer;
    }

    public async Task<CycleCount> CreateCycleCountAsync(CreateCycleCountRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (request.CountedQuantity < 0)
        {
            throw AppException.Validation("Counted quantity cannot be negative.");
        }

        _ = await RequireItemAsync(request.ItemId, cancellationToken);
        var bin = await RequireBinAsync(request.BinId, cancellationToken);
        if (bin.StoreId != request.StoreId)
        {
            throw AppException.Validation("Bin does not belong to the selected store.");
        }

        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(request.ItemId), cancellationToken);
        var layers = await GetBalancesAsync(request.ItemId, request.StoreId, request.BinId, "unrestricted", cancellationToken);
        var systemQuantity = layers.Where(layer => request.BatchId == null || layer.BatchId == request.BatchId).Sum(layer => layer.Quantity);
        var count = new CycleCount
        {
            CountNo = await numbers.NextAsync("CNT", cancellationToken),
            ItemId = request.ItemId,
            BatchId = request.BatchId,
            StoreId = request.StoreId,
            BinId = request.BinId,
            SystemQuantity = systemQuantity,
            CountedQuantity = request.CountedQuantity,
            Status = "counted",
            CountedBy = actorUserId
        };
        db.Set<CycleCount>().Add(count);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return count;
    }

    public async Task<CycleCount> ApproveCycleCountAsync(Guid id, string? reason, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var count = await db.Set<CycleCount>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Cycle count not found.");
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(count.ItemId), cancellationToken);
        await db.Entry(count).ReloadAsync(cancellationToken);
        if (count.Status != "counted")
        {
            throw AppException.Validation("Cycle count is not awaiting approval.");
        }

        if (count.CountedBy == actorUserId)
        {
            throw new AppException(ErrorCodes.DutyConflict, 403, "Duty conflict", "The counter cannot approve their own count adjustment.");
        }

        var item = await RequireItemAsync(count.ItemId, cancellationToken);
        var variance = count.CountedQuantity - count.SystemQuantity;
        var now = DateTimeOffset.UtcNow;
        if (variance != 0)
        {
            var layers = (await GetBalancesAsync(count.ItemId, count.StoreId, count.BinId, "unrestricted", cancellationToken))
                .Where(layer => count.BatchId == null || layer.BatchId == count.BatchId)
                .ToList();
            var quantity = layers.Sum(layer => layer.Quantity);
            var value = layers.Sum(layer => layer.Value);
            var unitCost = quantity > 0 ? Math.Round(value / quantity, 4) : item.StandardCost;
            var batch = count.BatchId is { } batchId
                ? await db.Set<Batch>().SingleOrDefaultAsync(entry => entry.Id == batchId, cancellationToken)
                : null;
            Guid? adjustmentBatchId = count.BatchId;
            string? adjustmentBatchNo = batch?.BatchNo;
            if (adjustmentBatchId is null && layers.Count > 0)
            {
                var ordered = layers.OrderBy(layer => layer.FirstInboundId).ToList();
                var target = variance > 0
                    ? ordered[^1]
                    : ordered.FirstOrDefault(layer => layer.Quantity > 0) ?? ordered[0];
                adjustmentBatchId = target.BatchId;
                adjustmentBatchNo = target.BatchNo;
            }

            var note = string.IsNullOrWhiteSpace(reason) ? "Cycle count adjustment" : reason.Trim();
            db.Set<StockLedgerEntry>().Add(new StockLedgerEntry
            {
                OccurredAt = now,
                ItemId = count.ItemId,
                StoreId = count.StoreId,
                BinId = count.BinId,
                BatchId = adjustmentBatchId,
                BatchNo = adjustmentBatchNo,
                Quantity = variance,
                UnitCost = unitCost,
                Status = "unrestricted",
                SourceType = "adjustment",
                SourceId = count.Id,
                SourceNo = count.CountNo,
                Notes = note.Truncate(300),
                CreatedBy = actorUserId
            });
            await db.SaveChangesAsync(cancellationToken);
            var total = decimal.Round(variance * unitCost, 2);
            if (total > 0)
            {
                await ledger.PostAsync(
                    new JournalPostingRequest(
                        now,
                        "inventory_adjustment",
                        count.Id,
                        count.CountNo,
                        $"Cycle count gain {item.Code}",
                        [
                            new JournalPostingLine("1300", null, $"Count gain {count.CountNo}", total, 0),
                            new JournalPostingLine("5200", null, $"Count gain {count.CountNo}", 0, total)
                        ]),
                    cancellationToken);
            }
            else if (total < 0)
            {
                var abs = -total;
                await ledger.PostAsync(
                    new JournalPostingRequest(
                        now,
                        "inventory_adjustment",
                        count.Id,
                        count.CountNo,
                        $"Cycle count loss {item.Code}",
                        [
                            new JournalPostingLine("5200", null, $"Count loss {count.CountNo}", abs, 0),
                            new JournalPostingLine("1300", null, $"Count loss {count.CountNo}", 0, abs)
                        ]),
                    cancellationToken);
            }
        }

        count.Status = "adjusted";
        count.ApprovedBy = actorUserId;
        count.ApprovedAt = now;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            count.Reason = reason.Trim().Truncate(300);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return count;
    }

    public async Task<decimal> ReturnOutboundAsync(
        Guid itemId,
        Guid storeId,
        Guid binId,
        Guid? batchId,
        decimal quantity,
        string sourceType,
        Guid sourceId,
        string sourceNo,
        string? notes,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        if (quantity <= 0)
        {
            throw AppException.Validation("Return quantity must be greater than zero.");
        }

        _ = await RequireBinAsync(binId, cancellationToken);
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.StockKey(itemId), cancellationToken);
        var layers = (await GetBalancesAsync(itemId, storeId, binId, "unrestricted", cancellationToken))
            .Where(layer => layer.Quantity > 0 && (batchId == null || layer.BatchId == batchId))
            .OrderBy(layer => layer.FirstInboundId)
            .ToList();
        var takes = TakeLayers(layers, quantity);
        var now = DateTimeOffset.UtcNow;
        decimal totalCost = 0;
        foreach (var take in takes)
        {
            var layer = take.Layer;
            var unitCost = layer.AverageCost;
            totalCost += decimal.Round(take.Quantity * unitCost, 2);
            db.Set<StockLedgerEntry>().Add(NewEntry(itemId, layer, -take.Quantity, unitCost, "unrestricted", sourceType, sourceId, sourceNo, notes, actorUserId, now));
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return totalCost;
    }

    public async Task ApplyLandedCostAsync(
        Guid costId,
        string costNo,
        IReadOnlyList<LandedCostApplication> applications,
        CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        foreach (var itemId in applications.Select(application => application.ItemId).Distinct().OrderBy(id => id))
        {
            await DbLocks.AcquireAsync(db, DbLocks.StockKey(itemId), cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var application in applications.Where(item => item.Amount > 0))
        {
            db.Set<StockLedgerEntry>().Add(new StockLedgerEntry
            {
                OccurredAt = now,
                ItemId = application.ItemId,
                StoreId = application.StoreId,
                BinId = application.BinId,
                BatchId = application.BatchId,
                BatchNo = application.BatchNo,
                Quantity = 0,
                UnitCost = 0,
                ValueAdjustment = decimal.Round(application.Amount, 2),
                Status = "unrestricted",
                SourceType = "landed_cost",
                SourceId = costId,
                SourceNo = costNo,
                Notes = "Landed cost allocation"
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }
    }

    private async Task<List<LayerBalance>> GetBalancesAsync(Guid itemId, Guid storeId, Guid? binId, string status, CancellationToken cancellationToken = default)
    {
        var groups = await db.Set<StockLedgerEntry>().AsNoTracking()
            .Where(entry => entry.ItemId == itemId
                            && entry.StoreId == storeId
                            && entry.Status == status
                            && (binId == null || entry.BinId == binId))
            .GroupBy(entry => new { entry.BatchId, entry.BinId })
            .Select(group => new
            {
                group.Key.BatchId,
                group.Key.BinId,
                Quantity = group.Sum(entry => entry.Quantity),
                Value = group.Sum(entry => entry.Quantity * entry.UnitCost + entry.ValueAdjustment),
                FirstInboundId = group.Min(entry => entry.Quantity > 0 ? entry.Id : long.MaxValue)
            })
            .ToListAsync(cancellationToken);
        var batchIds = groups.Where(group => group.BatchId is not null).Select(group => group.BatchId!.Value).Distinct().ToList();
        var batches = batchIds.Count == 0
            ? []
            : await db.Set<Batch>().AsNoTracking()
                .Where(batch => batchIds.Contains(batch.Id))
                .ToDictionaryAsync(batch => batch.Id, cancellationToken);
        return groups
            .Select(group =>
            {
                Batch? batch = null;
                if (group.BatchId is { } batchId)
                {
                    batches.TryGetValue(batchId, out batch);
                }

                return new LayerBalance(group.BatchId, batch?.BatchNo, batch?.ExpiryDate, storeId, group.BinId, group.Quantity, group.Value, group.FirstInboundId);
            })
            .ToList();
    }

    private sealed record LayerTake(LayerBalance Layer, decimal Quantity);

    private static List<LayerTake> TakeLayers(IReadOnlyList<LayerBalance> layers, decimal quantity, string? itemCode = null)
    {
        var available = layers.Sum(layer => layer.Quantity);
        if (available < quantity)
        {
            throw AppException.Validation(itemCode is null
                ? $"Insufficient stock: requested {quantity:0.##}, available {available:0.##}."
                : $"Insufficient stock for {itemCode}: requested {quantity:0.##}, available {available:0.##}.");
        }

        var takes = new List<LayerTake>();
        var remaining = quantity;
        foreach (var layer in layers)
        {
            if (remaining <= 0)
            {
                break;
            }

            var take = Math.Min(layer.Quantity, remaining);
            remaining -= take;
            takes.Add(new LayerTake(layer, take));
        }

        return takes;
    }

    private async Task<Item> RequireItemAsync(Guid itemId, CancellationToken cancellationToken) =>
        await db.Set<Item>().SingleOrDefaultAsync(item => item.Id == itemId, cancellationToken)
        ?? throw AppException.Validation("Item not found.");

    private async Task<Bin> RequireBinAsync(Guid binId, CancellationToken cancellationToken) =>
        await db.Set<Bin>().SingleOrDefaultAsync(bin => bin.Id == binId, cancellationToken)
        ?? throw AppException.Validation("Bin not found.");

    private static StockLedgerEntry NewEntry(
        Guid itemId,
        LayerBalance layer,
        decimal quantity,
        decimal unitCost,
        string status,
        string sourceType,
        Guid sourceId,
        string sourceNo,
        string? notes,
        Guid? createdBy,
        DateTimeOffset occurredAt) =>
        new()
        {
            OccurredAt = occurredAt,
            ItemId = itemId,
            StoreId = layer.StoreId,
            BinId = layer.BinId,
            BatchId = layer.BatchId,
            BatchNo = layer.BatchNo,
            Quantity = quantity,
            UnitCost = unitCost,
            Status = status,
            SourceType = sourceType,
            SourceId = sourceId,
            SourceNo = sourceNo,
            Notes = notes.Truncate(300),
            CreatedBy = createdBy
        };
}
