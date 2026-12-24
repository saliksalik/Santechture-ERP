using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Iam.Services;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Services;
using Santechture.Modules.Maintenance.Contracts;
using Santechture.Modules.Maintenance.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Maintenance.Services;

/// <summary>CMMS: asset hierarchy, work orders, spare-parts issue, preventive schedules, reliability, CBM sensor rules.</summary>
public sealed class MaintenanceService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    StockService stock,
    ApiKeyService apiKeys)
{
    public const decimal LabourRatePerHour = 45m;

    private static readonly HashSet<string> AssetTypes = new(StringComparer.Ordinal) { "region", "site", "tower", "shelter", "equipment", "component" };
    private static readonly HashSet<string> Criticalities = new(StringComparer.Ordinal) { "low", "medium", "high" };
    private static readonly HashSet<string> AssetStatuses = new(StringComparer.Ordinal) { "operational", "down", "maintenance", "retired" };
    private static readonly HashSet<string> WorkOrderTypes = new(StringComparer.Ordinal) { "preventive", "corrective", "breakdown", "calibration" };
    private static readonly HashSet<string> Priorities = new(StringComparer.Ordinal) { "low", "medium", "high", "critical" };

    public async Task<List<AssetResponse>> ListAssetsAsync(CancellationToken cancellationToken = default)
    {
        var assets = await db.Set<Asset>().AsNoTracking().OrderBy(asset => asset.Code).Take(1000).ToListAsync(cancellationToken);
        var codes = assets.ToDictionary(asset => asset.Id, asset => asset.Code);
        return assets
            .Select(asset => MapAsset(asset, asset.ParentId is { } parentId && codes.TryGetValue(parentId, out var parentCode) ? parentCode : null))
            .ToList();
    }

    public async Task<AssetResponse> CreateAssetAsync(CreateAssetRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Asset code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw AppException.Validation("Asset name is required and must be 200 characters or fewer.");
        }

        if (await db.Set<Asset>().AnyAsync(asset => asset.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Asset '{code}' already exists.");
        }

        var type = NormalizeChoice(request.Type, "equipment", AssetTypes, "Asset type");
        var criticality = NormalizeChoice(request.Criticality, "medium", Criticalities, "Criticality");
        var status = NormalizeChoice(request.Status, "operational", AssetStatuses, "Asset status");
        string? parentCode = null;
        if (request.ParentId is { } parentId)
        {
            var parent = await db.Set<Asset>().AsNoTracking().SingleOrDefaultAsync(asset => asset.Id == parentId, cancellationToken)
                ?? throw AppException.Validation("Parent asset not found.");
            parentCode = parent.Code;
        }

        var operatingHours = request.OperatingHours ?? 0m;
        if (operatingHours < 0)
        {
            throw AppException.Validation("Operating hours cannot be negative.");
        }

        var direction = string.IsNullOrWhiteSpace(request.ThresholdDirection) ? "above" : request.ThresholdDirection.Trim().ToLowerInvariant();
        if (direction is not ("above" or "below"))
        {
            throw AppException.Validation("Threshold direction must be 'above' or 'below'.");
        }

        var asset = new Asset
        {
            Code = code,
            Name = name,
            Type = type,
            ParentId = request.ParentId,
            Criticality = criticality,
            Status = status,
            Manufacturer = request.Manufacturer?.Trim().Truncate(120),
            Model = request.Model?.Trim().Truncate(120),
            SerialNo = request.SerialNo?.Trim().Truncate(120),
            InstalledAt = request.InstalledAt,
            OperatingHours = decimal.Round(operatingHours, 2),
            MonitoredMetric = request.MonitoredMetric?.Trim().Truncate(60),
            AlertThreshold = request.AlertThreshold,
            ThresholdDirection = direction,
            Notes = request.Notes?.Trim().Truncate(500)
        };
        db.Set<Asset>().Add(asset);
        await db.SaveChangesAsync(cancellationToken);
        return MapAsset(asset, parentCode);
    }

    public async Task<AssetResponse> UpdateAssetAsync(Guid id, UpdateAssetRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await db.Set<Asset>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Asset not found.");
        if (request.Criticality is not null)
        {
            asset.Criticality = NormalizeChoice(request.Criticality, asset.Criticality, Criticalities, "Criticality");
        }

        if (request.Status is not null)
        {
            asset.Status = NormalizeChoice(request.Status, asset.Status, AssetStatuses, "Asset status");
        }

        if (request.OperatingHours is { } hours)
        {
            if (hours < 0)
            {
                throw AppException.Validation("Operating hours cannot be negative.");
            }

            asset.OperatingHours = decimal.Round(hours, 2);
        }

        if (request.MonitoredMetric is not null)
        {
            asset.MonitoredMetric = request.MonitoredMetric.Trim().Truncate(60);
        }

        if (request.AlertThreshold is { } threshold)
        {
            asset.AlertThreshold = threshold;
        }

        if (request.ThresholdDirection is not null)
        {
            var direction = request.ThresholdDirection.Trim().ToLowerInvariant();
            if (direction is not ("above" or "below"))
            {
                throw AppException.Validation("Threshold direction must be 'above' or 'below'.");
            }

            asset.ThresholdDirection = direction;
        }

        if (request.Notes is not null)
        {
            asset.Notes = request.Notes.Trim().Truncate(500);
        }

        await db.SaveChangesAsync(cancellationToken);
        var parentCode = asset.ParentId is { } parentId
            ? await db.Set<Asset>().AsNoTracking().Where(parent => parent.Id == parentId).Select(parent => parent.Code).SingleOrDefaultAsync(cancellationToken)
            : null;
        return MapAsset(asset, parentCode);
    }

    public async Task<List<MaintenanceWorkOrderResponse>> ListWorkOrdersAsync(CancellationToken cancellationToken = default)
    {
        var orders = await db.Set<MaintenanceWorkOrder>().AsNoTracking()
            .Include(order => order.Parts)
            .OrderByDescending(order => order.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapWorkOrdersAsync(orders, cancellationToken);
    }

    public async Task<MaintenanceWorkOrderResponse> CreateWorkOrderAsync(CreateWorkOrderRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var asset = await db.Set<Asset>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.AssetId, cancellationToken)
            ?? throw AppException.Validation("Asset not found.");
        var type = NormalizeChoice(request.Type, "corrective", WorkOrderTypes, "Work order type");
        var priority = NormalizeChoice(request.Priority, "medium", Priorities, "Priority");
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
        {
            throw AppException.Validation("Work order title is required and must be 200 characters or fewer.");
        }

        var order = new MaintenanceWorkOrder
        {
            WorkOrderNo = await numbers.NextAsync("MWO", cancellationToken),
            AssetId = asset.Id,
            Type = type,
            Title = title,
            Description = request.Description?.Trim().Truncate(1000),
            Priority = priority,
            Status = "open",
            ScheduledDate = request.ScheduledDate,
            AssignedTo = request.AssignedTo?.Trim().Truncate(120),
            Source = "manual",
            CreatedBy = actorUserId
        };
        db.Set<MaintenanceWorkOrder>().Add(order);
        await db.SaveChangesAsync(cancellationToken);
        return (await MapWorkOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<MaintenanceWorkOrderResponse> StartWorkOrderAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await LoadWorkOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status != "open")
        {
            throw AppException.Validation($"Only open work orders can be started (current status: {order.Status}).");
        }

        order.Status = "in_progress";
        order.StartedAt ??= DateTimeOffset.UtcNow;
        var asset = await db.Set<Asset>().SingleAsync(item => item.Id == order.AssetId, cancellationToken);
        if (order.Type == "breakdown")
        {
            asset.Status = "down";
        }
        else if (asset.Status == "operational")
        {
            asset.Status = "maintenance";
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await MapWorkOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<MaintenanceWorkOrderResponse> IssuePartAsync(Guid id, IssuePartRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var order = await LoadWorkOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status is "completed" or "closed")
        {
            throw AppException.Validation($"Parts cannot be issued to a {order.Status} work order.");
        }

        if (request.Quantity <= 0)
        {
            throw AppException.Validation("Part quantity must be greater than zero.");
        }

        var issue = await stock.IssueAsync(
            new IssueStockRequest(
                request.ItemId,
                request.StoreId,
                request.BinId,
                request.Quantity,
                "fifo",
                "CC-OPS",
                request.Notes ?? $"Maintenance part {order.WorkOrderNo}"),
            actorUserId,
            cancellationToken);
        var part = new WorkOrderPart
        {
            WorkOrderId = order.Id,
            ItemId = request.ItemId,
            StoreId = request.StoreId,
            BinId = request.BinId,
            Quantity = decimal.Round(request.Quantity, 4),
            UnitCost = decimal.Round(issue.TotalCost / request.Quantity, 4),
            TotalCost = issue.TotalCost,
            IssueNo = issue.IssueNo,
            IssuedAt = DateTimeOffset.UtcNow,
            IssuedBy = actorUserId
        };
        db.Set<WorkOrderPart>().Add(part);
        order.PartsCost = decimal.Round(order.PartsCost + issue.TotalCost, 2);
        if (order.Status == "open")
        {
            order.Status = "in_progress";
            order.StartedAt ??= DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await MapWorkOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<MaintenanceWorkOrderResponse> CompleteWorkOrderAsync(Guid id, CompleteWorkOrderRequest request, CancellationToken cancellationToken = default)
    {
        var order = await LoadWorkOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status is not ("open" or "in_progress"))
        {
            throw AppException.Validation($"Only open or in-progress work orders can be completed (current status: {order.Status}).");
        }

        var failureCode = request.FailureCode?.Trim().Truncate(60);
        var causeCode = request.CauseCode?.Trim().Truncate(60);
        var rcaText = request.RcaText?.Trim().Truncate(1000);
        if (order.Type == "breakdown" && (string.IsNullOrWhiteSpace(failureCode) || string.IsNullOrWhiteSpace(causeCode) || string.IsNullOrWhiteSpace(rcaText)))
        {
            throw AppException.Validation("Breakdown work orders require a failure code, cause code and RCA text.");
        }

        var actualHours = request.ActualHours ?? order.ActualHours ?? 0m;
        if (actualHours < 0 || actualHours > 1000)
        {
            throw AppException.Validation("Actual hours must be between 0 and 1000.");
        }

        decimal? downtimeMinutes = request.DowntimeMinutes;
        if (downtimeMinutes is { } downtime && (downtime < 0 || downtime > 100000))
        {
            throw AppException.Validation("Downtime minutes must be between 0 and 100000.");
        }

        var now = DateTimeOffset.UtcNow;
        if (downtimeMinutes is null && order.StartedAt is { } started)
        {
            downtimeMinutes = decimal.Round((decimal)Math.Max(0, (now - started).TotalMinutes), 2);
        }

        order.ActualHours = decimal.Round(actualHours, 2);
        order.DowntimeMinutes = downtimeMinutes is null ? null : decimal.Round(downtimeMinutes.Value, 2);
        order.LabourCost = decimal.Round(order.ActualHours.Value * LabourRatePerHour, 2);
        if (failureCode is not null)
        {
            order.FailureCode = failureCode;
        }

        if (causeCode is not null)
        {
            order.CauseCode = causeCode;
        }

        if (rcaText is not null)
        {
            order.RcaText = rcaText;
        }

        if (!string.IsNullOrWhiteSpace(request.Notes))
        {
            order.Notes = request.Notes.Trim().Truncate(500);
        }

        order.Status = "completed";
        order.CompletedAt = now;
        var asset = await db.Set<Asset>().SingleAsync(item => item.Id == order.AssetId, cancellationToken);
        if (asset.Status is "down" or "maintenance")
        {
            asset.Status = "operational";
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await MapWorkOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<MaintenanceWorkOrderResponse> CloseWorkOrderAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var order = await LoadWorkOrderAsync(id, tracking: true, cancellationToken);
        if (order.Status != "completed")
        {
            throw AppException.Validation($"Only completed work orders can be closed (current status: {order.Status}).");
        }

        order.Status = "closed";
        order.ClosedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return (await MapWorkOrdersAsync([order], cancellationToken)).Single();
    }

    public async Task<List<PreventiveScheduleResponse>> ListSchedulesAsync(CancellationToken cancellationToken = default)
    {
        var schedules = await db.Set<PreventiveSchedule>().AsNoTracking().OrderBy(schedule => schedule.NextDueAt).Take(500).ToListAsync(cancellationToken);
        var assetIds = schedules.Select(schedule => schedule.AssetId).Distinct().ToList();
        var assets = await db.Set<Asset>().AsNoTracking().Where(asset => assetIds.Contains(asset.Id)).ToDictionaryAsync(asset => asset.Id, cancellationToken);
        return schedules.Select(schedule =>
        {
            assets.TryGetValue(schedule.AssetId, out var asset);
            return new PreventiveScheduleResponse(
                schedule.Id,
                schedule.AssetId,
                asset?.Code ?? "?",
                asset?.Name ?? "?",
                schedule.Name,
                schedule.TaskDescription,
                schedule.FrequencyDays,
                schedule.Priority,
                schedule.NextDueAt,
                schedule.LastGeneratedAt,
                schedule.IsActive);
        }).ToList();
    }

    public async Task<PreventiveScheduleResponse> CreateScheduleAsync(CreatePreventiveScheduleRequest request, CancellationToken cancellationToken = default)
    {
        var asset = await db.Set<Asset>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.AssetId, cancellationToken)
            ?? throw AppException.Validation("Asset not found.");
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw AppException.Validation("Schedule name is required and must be 200 characters or fewer.");
        }

        if (request.FrequencyDays < 1 || request.FrequencyDays > 3650)
        {
            throw AppException.Validation("Frequency days must be between 1 and 3650.");
        }

        var priority = NormalizeChoice(request.Priority, "medium", Priorities, "Priority");
        var schedule = new PreventiveSchedule
        {
            AssetId = asset.Id,
            Name = name,
            TaskDescription = request.TaskDescription?.Trim().Truncate(1000),
            FrequencyDays = request.FrequencyDays,
            Priority = priority,
            NextDueAt = request.NextDueAt ?? DateOnly.FromDateTime(DateTime.UtcNow),
            IsActive = true
        };
        db.Set<PreventiveSchedule>().Add(schedule);
        await db.SaveChangesAsync(cancellationToken);
        return new PreventiveScheduleResponse(
            schedule.Id,
            schedule.AssetId,
            asset.Code,
            asset.Name,
            schedule.Name,
            schedule.TaskDescription,
            schedule.FrequencyDays,
            schedule.Priority,
            schedule.NextDueAt,
            schedule.LastGeneratedAt,
            schedule.IsActive);
    }

    public async Task<RunPreventiveResponse> RunPreventiveAsync(Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var due = await db.Set<PreventiveSchedule>()
            .Where(schedule => schedule.IsActive && schedule.NextDueAt <= today)
            .OrderBy(schedule => schedule.NextDueAt)
            .Take(1000)
            .ToListAsync(cancellationToken);
        if (due.Count == 0)
        {
            return new RunPreventiveResponse(0, []);
        }

        var now = DateTimeOffset.UtcNow;
        var workOrderNumbers = await numbers.NextManyAsync("MWO", due.Count, cancellationToken);
        var generated = new List<MaintenanceWorkOrder>(due.Count);
        for (var index = 0; index < due.Count; index++)
        {
            var schedule = due[index];
            var order = new MaintenanceWorkOrder
            {
                WorkOrderNo = workOrderNumbers[index],
                AssetId = schedule.AssetId,
                Type = "preventive",
                Title = $"Preventive: {schedule.Name}".Truncate(200)!,
                Description = schedule.TaskDescription,
                Priority = schedule.Priority,
                Status = "open",
                ScheduledDate = schedule.NextDueAt,
                Source = "pm_schedule",
                CreatedBy = actorUserId
            };
            db.Set<MaintenanceWorkOrder>().Add(order);
            generated.Add(order);
            schedule.LastGeneratedAt = now;
            while (schedule.NextDueAt <= today)
            {
                schedule.NextDueAt = schedule.NextDueAt.AddDays(schedule.FrequencyDays);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        var mapped = await MapWorkOrdersAsync(generated, cancellationToken);
        return new RunPreventiveResponse(mapped.Count, mapped);
    }

    public async Task<SensorReadingResponse> RecordSensorReadingAsync(SensorReadingRequest request, string? rawApiKey, CancellationToken cancellationToken = default)
    {
        await apiKeys.RequireScopeAsync(rawApiKey, "maintenance.sensor", cancellationToken);
        var metric = (request.Metric ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(metric) || metric.Length > 60)
        {
            throw AppException.Validation("Metric is required and must be 60 characters or fewer.");
        }

        Asset? asset;
        if (request.AssetId is { } assetId)
        {
            asset = await db.Set<Asset>().SingleOrDefaultAsync(item => item.Id == assetId, cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(request.AssetCode))
        {
            var code = request.AssetCode.Trim().ToUpperInvariant();
            asset = await db.Set<Asset>().SingleOrDefaultAsync(item => item.Code == code, cancellationToken);
        }
        else
        {
            throw AppException.Validation("Provide assetId or assetCode.");
        }

        if (asset is null)
        {
            throw AppException.NotFound("Asset not found.");
        }

        var now = DateTimeOffset.UtcNow;
        var recordedAt = request.RecordedAt ?? now;
        if (recordedAt > now.AddMinutes(5) || recordedAt < now.AddDays(-30))
        {
            throw AppException.Validation("RecordedAt must be within the last 30 days and not more than 5 minutes in the future.");
        }

        var unit = request.Unit?.Trim().Truncate(20);
        var roundedValue = decimal.Round(request.Value, 4);
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, $"sensor:{asset.Id:N}", cancellationToken);
        var existing = await db.Set<SensorReading>().AsNoTracking()
            .FirstOrDefaultAsync(reading => reading.AssetId == asset.Id
                && reading.Metric == metric
                && reading.Value == roundedValue
                && reading.Unit == unit
                && reading.RecordedAt == recordedAt, cancellationToken);
        if (existing is not null)
        {
            string? existingWorkOrderNo = existing.WorkOrderId is { } workOrderId
                ? await db.Set<MaintenanceWorkOrder>().AsNoTracking()
                    .Where(order => order.Id == workOrderId)
                    .Select(order => order.WorkOrderNo)
                    .FirstOrDefaultAsync(cancellationToken)
                : null;
            if (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync(cancellationToken);
            }

            return new SensorReadingResponse(
                existing.Id,
                asset.Id,
                asset.Code,
                asset.Name,
                existing.Metric,
                existing.Value,
                existing.Unit,
                existing.Threshold,
                existing.Direction,
                existing.Breached,
                existing.WorkOrderId,
                existingWorkOrderNo,
                existing.RecordedAt);
        }

        var direction = asset.ThresholdDirection ?? "above";
        var monitored = !string.IsNullOrWhiteSpace(asset.MonitoredMetric)
            && string.Equals(asset.MonitoredMetric.Trim(), metric, StringComparison.OrdinalIgnoreCase);
        var breached = monitored
            && asset.AlertThreshold is { } threshold
            && (direction == "below" ? roundedValue < threshold : roundedValue > threshold);
        var reading = new SensorReading
        {
            AssetId = asset.Id,
            Metric = metric,
            Value = roundedValue,
            Unit = unit,
            Threshold = asset.AlertThreshold,
            Direction = direction,
            Breached = breached,
            RecordedAt = recordedAt,
            CreatedAt = now
        };
        string? workOrderNo = null;
        if (breached)
        {
            var existingOpenOrder = await db.Set<MaintenanceWorkOrder>().AsNoTracking()
                .Where(order => order.AssetId == asset.Id
                    && order.Source == "sensor"
                    && order.Status != "closed"
                    && order.CreatedAt >= now.AddMinutes(-30))
                .OrderByDescending(order => order.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
            if (existingOpenOrder is not null)
            {
                reading.WorkOrderId = existingOpenOrder.Id;
                workOrderNo = existingOpenOrder.WorkOrderNo;
            }
            else
            {
                var workOrder = new MaintenanceWorkOrder
                {
                    WorkOrderNo = await numbers.NextAsync("MWO", cancellationToken),
                    AssetId = asset.Id,
                    Type = "corrective",
                    Title = $"CBM alert: {asset.Name} {metric} {roundedValue:0.##}{unit}".Truncate(200)!,
                    Description = $"Sensor '{metric}' reading {roundedValue:0.##}{unit} breached threshold {asset.AlertThreshold:0.##} ({direction}).",
                    Priority = "high",
                    Status = "open",
                    ScheduledDate = DateOnly.FromDateTime(recordedAt.UtcDateTime),
                    FailureCode = "CBM",
                    CauseCode = "THRESHOLD",
                    Source = "sensor",
                    CreatedBy = Guid.Empty
                };
                db.Set<MaintenanceWorkOrder>().Add(workOrder);
                reading.WorkOrderId = workOrder.Id;
                workOrderNo = workOrder.WorkOrderNo;
            }
        }

        db.Set<SensorReading>().Add(reading);
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return new SensorReadingResponse(
            reading.Id,
            asset.Id,
            asset.Code,
            asset.Name,
            reading.Metric,
            reading.Value,
            reading.Unit,
            reading.Threshold,
            reading.Direction,
            reading.Breached,
            reading.WorkOrderId,
            workOrderNo,
            reading.RecordedAt);
    }

    public async Task<List<SensorReadingResponse>> ListSensorReadingsAsync(CancellationToken cancellationToken = default)
    {
        var readings = await db.Set<SensorReading>().AsNoTracking().OrderByDescending(reading => reading.RecordedAt).Take(200).ToListAsync(cancellationToken);
        if (readings.Count == 0)
        {
            return [];
        }

        var assetIds = readings.Select(reading => reading.AssetId).Distinct().ToList();
        var assets = await db.Set<Asset>().AsNoTracking().Where(asset => assetIds.Contains(asset.Id)).ToDictionaryAsync(asset => asset.Id, cancellationToken);
        var orderIds = readings.Where(reading => reading.WorkOrderId != null).Select(reading => reading.WorkOrderId!.Value).Distinct().ToList();
        var workOrderNos = orderIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<MaintenanceWorkOrder>().AsNoTracking().Where(order => orderIds.Contains(order.Id)).ToDictionaryAsync(order => order.Id, order => order.WorkOrderNo, cancellationToken);
        return readings.Select(reading =>
        {
            assets.TryGetValue(reading.AssetId, out var asset);
            return new SensorReadingResponse(
                reading.Id,
                reading.AssetId,
                asset?.Code ?? "?",
                asset?.Name ?? "?",
                reading.Metric,
                reading.Value,
                reading.Unit,
                reading.Threshold,
                reading.Direction,
                reading.Breached,
                reading.WorkOrderId,
                reading.WorkOrderId is { } orderId ? workOrderNos.GetValueOrDefault(orderId) : null,
                reading.RecordedAt);
        }).ToList();
    }

    public async Task<ReliabilityResponse> GetReliabilityAsync(CancellationToken cancellationToken = default)
    {
        var assets = await db.Set<Asset>().AsNoTracking().OrderBy(asset => asset.Code).Take(1000).ToListAsync(cancellationToken);
        var orders = await db.Set<MaintenanceWorkOrder>().AsNoTracking().OrderByDescending(order => order.CreatedAt).Take(10000).ToListAsync(cancellationToken);
        var ordersByAsset = orders.GroupBy(order => order.AssetId).ToDictionary(group => group.Key, group => group.ToList());
        var rows = new List<AssetReliabilityRow>(assets.Count);
        foreach (var asset in assets)
        {
            var assetOrders = ordersByAsset.GetValueOrDefault(asset.Id) ?? [];
            var breakdownOrders = assetOrders.Where(order => order.Type == "breakdown").ToList();
            var breakdowns = breakdownOrders.Count;
            var downtimeHours = decimal.Round(breakdownOrders.Sum(order => order.DowntimeMinutes ?? 0m) / 60m, 2);
            decimal? mtbf = breakdowns > 0
                ? decimal.Round(asset.OperatingHours / breakdowns, 2)
                : asset.OperatingHours > 0 ? decimal.Round(asset.OperatingHours, 2) : null;
            var mttr = breakdowns > 0 ? decimal.Round(downtimeHours / breakdowns, 2) : 0m;
            var effectiveMtbf = mtbf ?? 0m;
            var availability = effectiveMtbf + mttr > 0 ? decimal.Round(effectiveMtbf / (effectiveMtbf + mttr) * 100m, 1) : 100m;
            var preventiveOrders = assetOrders.Where(order => order.Type == "preventive").ToList();
            var onTime = preventiveOrders.Count(order =>
                order.Status is "completed" or "closed"
                && order.CompletedAt is not null
                && (order.ScheduledDate is null || DateOnly.FromDateTime(order.CompletedAt.Value.UtcDateTime) <= order.ScheduledDate.Value));
            var compliance = preventiveOrders.Count > 0 ? decimal.Round((decimal)onTime / preventiveOrders.Count * 100m, 1) : 100m;
            var cost = decimal.Round(assetOrders.Sum(order => order.PartsCost + order.LabourCost), 2);
            var open = assetOrders.Count(order => order.Status is "open" or "in_progress");
            rows.Add(new AssetReliabilityRow(
                asset.Id,
                asset.Code,
                asset.Name,
                asset.Type,
                asset.Criticality,
                asset.Status,
                asset.OperatingHours,
                breakdowns,
                downtimeHours,
                mtbf,
                mttr,
                availability,
                preventiveOrders.Count,
                onTime,
                compliance,
                cost,
                open));
        }

        var machineRows = rows.Where(row => row.Type is "equipment" or "component").ToList();
        var averageAvailability = machineRows.Count > 0
            ? decimal.Round(machineRows.Average(row => row.AvailabilityPercent), 1)
            : 100m;
        var totalPreventive = rows.Sum(row => row.PreventiveTotal);
        var totalOnTime = rows.Sum(row => row.PreventiveOnTime);
        var overallCompliance = totalPreventive > 0 ? decimal.Round((decimal)totalOnTime / totalPreventive * 100m, 1) : 100m;
        return new ReliabilityResponse(
            rows,
            averageAvailability,
            overallCompliance,
            decimal.Round(rows.Sum(row => row.MaintenanceCost), 2),
            rows.Sum(row => row.OpenWorkOrders),
            rows.Sum(row => row.Breakdowns));
    }

    private async Task<MaintenanceWorkOrder> LoadWorkOrderAsync(Guid id, bool tracking, CancellationToken cancellationToken)
    {
        var query = db.Set<MaintenanceWorkOrder>().Include(order => order.Parts).AsQueryable();
        if (!tracking)
        {
            query = query.AsNoTracking();
        }

        return await query.SingleOrDefaultAsync(order => order.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Maintenance work order not found.");
    }

    private async Task<List<MaintenanceWorkOrderResponse>> MapWorkOrdersAsync(IReadOnlyList<MaintenanceWorkOrder> orders, CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
        {
            return [];
        }

        var assetIds = orders.Select(order => order.AssetId).Distinct().ToList();
        var assets = await db.Set<Asset>().AsNoTracking().Where(asset => assetIds.Contains(asset.Id)).ToDictionaryAsync(asset => asset.Id, cancellationToken);
        var itemIds = orders.SelectMany(order => order.Parts).Select(part => part.ItemId).Distinct().ToList();
        var items = itemIds.Count == 0
            ? new Dictionary<Guid, Item>()
            : await db.Set<Item>().AsNoTracking().Where(item => itemIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
        return orders.Select(order =>
        {
            assets.TryGetValue(order.AssetId, out var asset);
            var parts = order.Parts.Select(part =>
            {
                items.TryGetValue(part.ItemId, out var item);
                return new WorkOrderPartResponse(
                    part.Id,
                    part.ItemId,
                    item?.Code ?? "?",
                    item?.Name ?? "?",
                    part.StoreId,
                    part.BinId,
                    part.Quantity,
                    part.UnitCost,
                    part.TotalCost,
                    part.IssueNo,
                    part.IssuedAt);
            }).OrderBy(part => part.IssueNo).ToList();
            return new MaintenanceWorkOrderResponse(
                order.Id,
                order.WorkOrderNo,
                order.AssetId,
                asset?.Code ?? "?",
                asset?.Name ?? "?",
                order.Type,
                order.Title,
                order.Description,
                order.Priority,
                order.Status,
                order.ScheduledDate,
                order.StartedAt,
                order.CompletedAt,
                order.ClosedAt,
                order.ActualHours,
                order.DowntimeMinutes,
                order.FailureCode,
                order.CauseCode,
                order.RcaText,
                order.AssignedTo,
                order.PartsCost,
                order.LabourCost,
                decimal.Round(order.PartsCost + order.LabourCost, 2),
                order.Source,
                order.Notes,
                order.CreatedAt,
                parts);
        }).ToList();
    }

    private static AssetResponse MapAsset(Asset asset, string? parentCode) =>
        new(
            asset.Id,
            asset.Code,
            asset.Name,
            asset.Type,
            asset.ParentId,
            parentCode,
            asset.Criticality,
            asset.Status,
            asset.Manufacturer,
            asset.Model,
            asset.SerialNo,
            asset.InstalledAt,
            asset.OperatingHours,
            asset.MonitoredMetric,
            asset.AlertThreshold,
            asset.ThresholdDirection,
            asset.Notes,
            asset.CreatedAt);

    private static string NormalizeChoice(string? value, string fallback, HashSet<string> allowed, string label)
    {
        var choice = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim().ToLowerInvariant();
        if (!allowed.Contains(choice))
        {
            throw AppException.Validation($"{label} must be one of: {string.Join(", ", allowed)}.");
        }

        return choice;
    }
}
