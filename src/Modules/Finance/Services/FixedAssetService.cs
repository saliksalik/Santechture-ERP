using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Finance.Services;

/// <summary>Fixed-asset register: capitalisation, custody/QR tagging, straight-line depreciation and disposal gain/loss.</summary>
public sealed class FixedAssetService(SantechtureDbContext db, DocumentNumberService numbers, LedgerService ledger)
{
    public async Task<List<FixedAssetResponse>> ListAssetsAsync(CancellationToken cancellationToken = default)
    {
        var assets = await db.Set<FixedAsset>().AsNoTracking()
            .Include(asset => asset.Depreciations)
            .OrderBy(asset => asset.AssetNo)
            .Take(500)
            .ToListAsync(cancellationToken);
        return assets.Select(MapAsset).ToList();
    }

    public async Task<List<DepreciationEntryResponse>> ListDepreciationAsync(int? year, int? month, CancellationToken cancellationToken = default)
    {
        var query = db.Set<AssetDepreciationEntry>().AsNoTracking().AsQueryable();
        if (year is { } targetYear)
        {
            query = query.Where(entry => entry.Year == targetYear);
        }

        if (month is { } targetMonth)
        {
            query = query.Where(entry => entry.Month == targetMonth);
        }

        var entries = await query.OrderByDescending(entry => entry.Year).ThenByDescending(entry => entry.Month).ThenBy(entry => entry.PostedAt).Take(300).ToListAsync(cancellationToken);
        return await MapEntriesAsync(entries, cancellationToken);
    }

    public async Task<FixedAssetResponse> CapitalizeAsync(CapitalizeAssetRequest request, CancellationToken cancellationToken = default)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Asset name is required and must be 150 characters or fewer.");
        }

        if (request.PurchaseCost <= 0)
        {
            throw AppException.Validation("Purchase cost must be greater than zero.");
        }

        if (request.UsefulLifeMonths < 1 || request.UsefulLifeMonths > 600)
        {
            throw AppException.Validation("Useful life must be between 1 and 600 months.");
        }

        if (request.SalvageValue < 0 || request.SalvageValue >= request.PurchaseCost)
        {
            throw AppException.Validation("Salvage value must be zero or greater and less than the purchase cost.");
        }

        var acquisitionDate = request.AcquisitionDate ?? DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var cost = decimal.Round(request.PurchaseCost, 2);
        var salvage = decimal.Round(request.SalvageValue, 2);
        var assetNo = await numbers.NextAsync("FA", cancellationToken);
        var qrPayload = $"FA|{assetNo}|{acquisitionDate:yyyyMMdd}|{cost:0.00}";
        var asset = new FixedAsset
        {
            AssetNo = assetNo,
            Name = name,
            Category = string.IsNullOrWhiteSpace(request.Category) ? "equipment" : request.Category.Trim().ToLowerInvariant().Truncate(40)!,
            SourceGrnNo = request.SourceGrnNo?.Trim().Truncate(30),
            SourcePoNo = request.SourcePoNo?.Trim().Truncate(30),
            ItemId = request.ItemId,
            PurchaseCost = cost,
            UsefulLifeMonths = request.UsefulLifeMonths,
            SalvageValue = salvage,
            AcquisitionDate = acquisitionDate,
            Custodian = request.Custodian?.Trim().Truncate(120),
            Location = request.Location?.Trim().Truncate(120),
            QrTag = qrPayload,
            Status = "active"
        };
        db.Set<FixedAsset>().Add(asset);
        await db.SaveChangesAsync(cancellationToken);
        return MapAsset(asset);
    }

    public async Task<FixedAssetResponse> AssignCustodyAsync(Guid id, AssignCustodyRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await db.Set<FixedAsset>().Include(item => item.Depreciations).SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Fixed asset not found.");
        if (asset.Status == "disposed")
        {
            throw AppException.Validation($"Asset {asset.AssetNo} is disposed.");
        }

        var custodian = (request.Custodian ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(custodian) || custodian.Length > 120)
        {
            throw AppException.Validation("Custodian is required and must be 120 characters or fewer.");
        }

        asset.Custodian = custodian;
        asset.Location = request.Location?.Trim().Truncate(120);
        await db.SaveChangesAsync(cancellationToken);
        return MapAsset(asset);
    }

    public async Task<RunDepreciationResponse> RunDepreciationAsync(RunDepreciationRequest? request, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var year = request?.Year ?? now.Year;
        var month = request?.Month ?? now.Month;
        if (year is < 2000 or > 2100 || month is < 1 or > 12)
        {
            throw AppException.Validation("A valid depreciation year (2000-2100) and month (1-12) are required.");
        }

        var runDate = new DateTimeOffset(year, month, 1, 0, 0, 0, TimeSpan.Zero);
        await ledger.RequireOpenPeriodAsync(runDate, cancellationToken);
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.FixedAssetRunKey(year, month), cancellationToken);
        var monthEnd = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var assets = await db.Set<FixedAsset>()
            .Include(asset => asset.Depreciations.Where(entry => entry.Year == year && entry.Month == month))
            .Where(asset => asset.Status == "active" && asset.AcquisitionDate <= monthEnd)
            .OrderBy(asset => asset.AssetNo)
            .ToListAsync(cancellationToken);
        var runNo = await numbers.NextAsync("DEP", cancellationToken);
        var created = new List<AssetDepreciationEntry>();
        foreach (var asset in assets)
        {
            if (asset.Depreciations.Count > 0)
            {
                continue;
            }

            var remaining = decimal.Round(asset.PurchaseCost - asset.SalvageValue - asset.AccumulatedDepreciation, 2);
            if (remaining <= 0)
            {
                continue;
            }

            var monthly = CalculateMonthlyDepreciation(asset);
            var amount = Math.Min(monthly, remaining);
            if (amount <= 0)
            {
                continue;
            }

            asset.AccumulatedDepreciation = decimal.Round(asset.AccumulatedDepreciation + amount, 2);
            var entry = new AssetDepreciationEntry
            {
                AssetId = asset.Id,
                Year = year,
                Month = month,
                Amount = amount,
                PostedAt = now
            };
            created.Add(entry);
            db.Set<AssetDepreciationEntry>().Add(entry);
        }

        var total = created.Sum(entry => entry.Amount);
        Guid? journalId = null;
        if (total > 0)
        {
            var journal = await ledger.PostAsync(
                new JournalPostingRequest(
                    runDate,
                    "depreciation",
                    null,
                    runNo,
                    $"Straight-line depreciation {year}-{month:D2}",
                    [
                        new JournalPostingLine("5300", null, $"Depreciation expense {year}-{month:D2}", total, 0),
                        new JournalPostingLine("1590", null, $"Accumulated depreciation {year}-{month:D2}", 0, total)
                    ]),
                cancellationToken);
            journalId = journal.Id;
            foreach (var entry in created)
            {
                entry.JournalId = journal.Id;
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        var mapped = await MapEntriesAsync(created, cancellationToken);
        return new RunDepreciationResponse(runNo, year, month, created.Count, total, journalId, now, mapped);
    }

    public async Task<FixedAssetResponse> DisposeAsync(Guid id, DisposeAssetRequest request, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.FixedAssetKey(id), cancellationToken);
        var asset = await db.Set<FixedAsset>().Include(item => item.Depreciations).SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Fixed asset not found.");
        if (asset.Status == "disposed")
        {
            throw AppException.Validation($"Asset {asset.AssetNo} is already disposed.");
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw AppException.Validation("Disposal reason is required and must be 500 characters or fewer.");
        }

        if (request.Proceeds < 0)
        {
            throw AppException.Validation("Disposal proceeds cannot be negative.");
        }

        var now = DateTimeOffset.UtcNow;
        var disposalDate = request.DisposalDate ?? DateOnly.FromDateTime(now.UtcDateTime);
        var proceeds = decimal.Round(request.Proceeds, 2);
        var netBookValue = CalculateNetBookValue(asset);
        var gainLoss = decimal.Round(proceeds - netBookValue, 2);
        var journalDate = new DateTimeOffset(disposalDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var lines = new List<JournalPostingLine>();
        if (proceeds > 0)
        {
            lines.Add(new JournalPostingLine("1000", null, $"Disposal proceeds {asset.AssetNo}", proceeds, 0));
        }

        if (asset.AccumulatedDepreciation > 0)
        {
            lines.Add(new JournalPostingLine("1590", null, $"Accumulated depreciation {asset.AssetNo}", asset.AccumulatedDepreciation, 0));
        }

        lines.Add(new JournalPostingLine("1500", null, $"Retire {asset.AssetNo}", 0, asset.PurchaseCost));
        if (gainLoss > 0)
        {
            lines.Add(new JournalPostingLine("4950", null, $"Gain on disposal {asset.AssetNo}", 0, gainLoss));
        }
        else if (gainLoss < 0)
        {
            lines.Add(new JournalPostingLine("4950", null, $"Loss on disposal {asset.AssetNo}", -gainLoss, 0));
        }

        await ledger.PostAsync(
            new JournalPostingRequest(journalDate, "asset_disposal", asset.Id, asset.AssetNo, $"Asset disposal {asset.AssetNo}", lines),
            cancellationToken);
        asset.Status = "disposed";
        asset.DisposalDate = disposalDate;
        asset.DisposalProceeds = proceeds;
        asset.DisposalReason = reason;
        asset.GainLoss = gainLoss;
        asset.DisposedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return MapAsset(asset);
    }

    private async Task<List<DepreciationEntryResponse>> MapEntriesAsync(IReadOnlyList<AssetDepreciationEntry> entries, CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return [];
        }

        var assetIds = entries.Select(entry => entry.AssetId).Distinct().ToList();
        var assets = await db.Set<FixedAsset>().AsNoTracking()
            .Where(asset => assetIds.Contains(asset.Id))
            .ToDictionaryAsync(asset => asset.Id, cancellationToken);
        return entries.Select(entry =>
        {
            assets.TryGetValue(entry.AssetId, out var asset);
            return new DepreciationEntryResponse(
                entry.Id,
                entry.AssetId,
                asset?.AssetNo ?? "?",
                asset?.Name ?? "?",
                entry.Year,
                entry.Month,
                entry.Amount,
                entry.JournalId,
                entry.PostedAt);
        }).ToList();
    }

    private static decimal CalculateMonthlyDepreciation(FixedAsset asset) =>
        decimal.Round((asset.PurchaseCost - asset.SalvageValue) / asset.UsefulLifeMonths, 2);

    private static decimal CalculateNetBookValue(FixedAsset asset) =>
        decimal.Round(asset.PurchaseCost - asset.AccumulatedDepreciation, 2);

    private static FixedAssetResponse MapAsset(FixedAsset asset)
    {
        var monthly = CalculateMonthlyDepreciation(asset);
        var nbv = CalculateNetBookValue(asset);
        return new FixedAssetResponse(
            asset.Id,
            asset.AssetNo,
            asset.Name,
            asset.Category,
            asset.SourceGrnNo,
            asset.SourcePoNo,
            asset.ItemId,
            asset.PurchaseCost,
            asset.UsefulLifeMonths,
            asset.SalvageValue,
            asset.AcquisitionDate,
            asset.Custodian,
            asset.Location,
            asset.QrTag,
            asset.QrTag,
            asset.Status,
            asset.AccumulatedDepreciation,
            nbv,
            monthly,
            asset.DisposalDate,
            asset.DisposalProceeds,
            asset.DisposalReason,
            asset.GainLoss,
            asset.DisposedAt,
            asset.CreatedAt,
            asset.Depreciations.OrderBy(entry => entry.Year).ThenBy(entry => entry.Month)
                .Select(entry => new DepreciationEntryResponse(
                    entry.Id,
                    entry.AssetId,
                    asset.AssetNo,
                    asset.Name,
                    entry.Year,
                    entry.Month,
                    entry.Amount,
                    entry.JournalId,
                    entry.PostedAt))
                .ToList());
    }
}
