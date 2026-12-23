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
        var units = await db.Set<TraceUnit>().AsNoTracking()
            .Where(unit => unit.RouteId == route.Id)
            .Select(unit => new { unit.Id, unit.UnitType, unit.Serial, unit.StageCode, unit.Status })
            .ToListAsync(cancellationToken);
        var wipByStage = units.GroupBy(unit => unit.StageCode).ToDictionary(group => group.Key, group => group.Count());
        var activeHolds = await db.Set<TraceHold>().AsNoTracking()
            .Where(hold => hold.Status == "active")
            .ToListAsync(cancellationToken);
        var unitStageBySerial = units.GroupBy(unit => unit.Serial).ToDictionary(group => group.Key, group => group.First().StageCode);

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

        var openExceptions = await db.Set<TraceException>().AsNoTracking().CountAsync(item => item.Status == "open", cancellationToken);
        var activeHoldCount = await db.Set<TraceHold>().AsNoTracking().CountAsync(hold => hold.Status == "active", cancellationToken);
        var scansToday = await db.Set<ScanEvent>().AsNoTracking().CountAsync(item => item.OccurredAt >= dayStart, cancellationToken);
        var duplicateRejections = await db.Set<TraceException>().AsNoTracking()
            .CountAsync(item => item.ExceptionType == "duplicate_scan" && item.CreatedAt >= dayStart, cancellationToken);
        var kpis = new ControlTowerKpis(
            units.Count,
            units.Count(unit => unit.Status is "active" or "packed"),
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
