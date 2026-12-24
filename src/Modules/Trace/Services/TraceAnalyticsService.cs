using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Trace.Contracts;
using Santechture.Modules.Trace.Entities;
using Santechture.Shared.Errors;

namespace Santechture.Modules.Trace.Services;

public sealed partial class TraceService
{
    public async Task<ControlTowerResponse> GetControlTowerAsync(string? routeCode, CancellationToken cancellationToken = default)
    {
        var route = await ResolveRouteAsync(routeCode, cancellationToken);
        var stages = route.Stages.OrderBy(stage => stage.Sequence).ToList();
        var now = DateTimeOffset.UtcNow;
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        var reconciliations = await db.Set<StageReconciliation>().AsNoTracking()
            .Where(row => row.RouteId == route.Id)
            .ToDictionaryAsync(row => row.StageCode, cancellationToken);
        var wipRows = await db.Set<TraceUnit>().AsNoTracking()
            .Where(unit => unit.RouteId == route.Id)
            .GroupBy(unit => unit.StageCode)
            .Select(group => new { StageCode = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var wipByStage = wipRows.ToDictionary(row => row.StageCode, row => row.Count);
        var activeHolds = await db.Set<TraceHold>().AsNoTracking()
            .Where(hold => hold.Status == "active")
            .OrderByDescending(hold => hold.CreatedAt)
            .Take(500)
            .ToListAsync(cancellationToken);
        var holdSerials = activeHolds
            .Where(hold => hold.StageCode is null && hold.UnitSerial is not null)
            .Select(hold => hold.UnitSerial!)
            .Distinct()
            .ToList();
        var unitStageBySerial = holdSerials.Count == 0
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await db.Set<TraceUnit>().AsNoTracking()
                .Where(unit => unit.RouteId == route.Id && holdSerials.Contains(unit.Serial))
                .GroupBy(unit => unit.Serial)
                .Select(group => new { Serial = group.Key, StageCode = group.Min(unit => unit.StageCode) ?? string.Empty })
                .ToDictionaryAsync(row => row.Serial, row => row.StageCode, cancellationToken);

        var funnel = new List<StageFunnelRow>(stages.Count);
        var reconciliationRows = new List<ReconciliationRow>(stages.Count);
        foreach (var stage in stages)
        {
            var inCount = reconciliations.TryGetValue(stage.Code, out var row) ? row.InCount : 0;
            var outCount = row?.OutCount ?? 0;
            var wip = wipByStage.GetValueOrDefault(stage.Code);
            var holdCount = activeHolds.Count(hold =>
                hold.StageCode == stage.Code
                || (hold.StageCode is null && hold.UnitSerial is not null && unitStageBySerial.TryGetValue(hold.UnitSerial, out var serialStage) && serialStage == stage.Code));
            funnel.Add(new StageFunnelRow(stage.Code, stage.Name, stage.Sequence, stage.RequiresInspection, inCount, outCount, wip, holdCount));
            reconciliationRows.Add(new ReconciliationRow(stage.Code, stage.Name, inCount, outCount, wip, inCount - outCount - wip));
        }

        var totalUnits = await db.Set<TraceUnit>().AsNoTracking().CountAsync(unit => unit.RouteId == route.Id, cancellationToken);
        var wipUnits = await db.Set<TraceUnit>().AsNoTracking()
            .CountAsync(unit => unit.RouteId == route.Id && (unit.Status == "active" || unit.Status == "packed"), cancellationToken);
        var openExceptions = await db.Set<TraceException>().AsNoTracking().CountAsync(item => item.Status == "open", cancellationToken);
        var activeHoldCount = await db.Set<TraceHold>().AsNoTracking().CountAsync(hold => hold.Status == "active", cancellationToken);
        var scansToday = await db.Set<ScanEvent>().AsNoTracking().CountAsync(item => item.OccurredAt >= dayStart, cancellationToken);
        var duplicateRejections = await db.Set<TraceException>().AsNoTracking()
            .CountAsync(item => item.ExceptionType == "duplicate_scan" && item.CreatedAt >= dayStart, cancellationToken);
        var kpis = new ControlTowerKpis(
            totalUnits,
            wipUnits,
            openExceptions,
            activeHoldCount,
            scansToday,
            duplicateRejections);

        var feed = await db.Set<ScanEvent>().AsNoTracking()
            .OrderByDescending(item => item.OccurredAt).ThenByDescending(item => item.Id)
            .Take(20)
            .ToListAsync(cancellationToken);
        var feedUnitIds = feed.Select(item => item.UnitId).Distinct().ToList();
        var unitTypes = await db.Set<TraceUnit>().AsNoTracking()
            .Where(unit => feedUnitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, unit => unit.UnitType, cancellationToken);
        var liveFeed = feed.Select(item => new LiveScanEventResponse(
            item.Id,
            item.OccurredAt,
            item.UnitSerial,
            unitTypes.GetValueOrDefault(item.UnitId, "unknown"),
            item.StageCode,
            item.ScanType,
            item.Status,
            item.DeviceId)).ToList();

        return new ControlTowerResponse(route.Code, route.Name, now, funnel, reconciliationRows, kpis, liveFeed);
    }

    public async Task<ReconciliationResponse> GetReconciliationAsync(string? routeCode, CancellationToken cancellationToken = default)
    {
        var tower = await GetControlTowerAsync(routeCode, cancellationToken);
        return new ReconciliationResponse(tower.RouteCode, tower.RouteName, tower.GeneratedAt, tower.Reconciliation);
    }

    private async Task<TraceRoute> ResolveRouteAsync(string? routeCode, CancellationToken cancellationToken)
    {
        var code = string.IsNullOrWhiteSpace(routeCode) ? DefaultRouteCode : routeCode.Trim().ToLowerInvariant();
        var route = await db.Set<TraceRoute>().AsNoTracking().Include(item => item.Stages)
            .FirstOrDefaultAsync(item => item.Code == code, cancellationToken);
        if (route is null && string.IsNullOrWhiteSpace(routeCode))
        {
            route = await db.Set<TraceRoute>().AsNoTracking().Include(item => item.Stages)
                .OrderBy(item => item.Code == DefaultRouteCode ? 0 : 1).ThenBy(item => item.Code)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return route ?? throw AppException.NotFound($"Trace route '{code}' was not found.");
    }
}
