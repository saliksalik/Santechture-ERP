using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Trace.Contracts;
using Santechture.Modules.Trace.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Trace.Services;

public sealed partial class TraceService
{
    private const int UnprocessableEntity = 422;
    private const int Conflict = 409;

    public async Task<ScanResponse> ScanAsync(
        ScanRequest request,
        string idempotencyKey,
        string? deviceId,
        Guid? operatorId,
        bool deviceIdFromApiKey,
        CancellationToken cancellationToken = default)
    {
        var key = (idempotencyKey ?? string.Empty).Trim();
        if (key.Length == 0 || key.Length > 140)
        {
            throw AppException.Validation("Idempotency-Key is required and must be 140 characters or fewer.");
        }

        var scanType = (request.ScanType ?? string.Empty).Trim().ToLowerInvariant();
        if (!ScanTypes.Contains(scanType))
        {
            throw AppException.Validation("Scan type must be one of: in, out, consume, pack, unpack, qc, decommission.");
        }

        var serial = NormalizeSerial(request.Serial);
        if (serial.Length == 0)
        {
            throw AppException.Validation("Serial is required.");
        }

        // API-key devices are authenticated as their key identity; a client-supplied DeviceId must never override it.
        // Signed-in operators may still name the physical device they used.
        var resolvedDevice = deviceIdFromApiKey
            ? deviceId
            : (request.DeviceId ?? deviceId)?.Trim().Truncate(120);
        var location = request.Location?.Trim().Truncate(120);
        var stageInput = (request.StageCode ?? string.Empty).Trim().ToUpperInvariant();
        if (scanType == "in" && stageInput.Length == 0)
        {
            throw AppException.Validation("Stage code is required for 'in' scans.");
        }

        IDbContextTransaction? ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            await DbLocks.AcquireAsync(db, DbLocks.TraceSerialKey(serial), cancellationToken);
            try
            {
                var keyed = await db.Set<ScanEvent>().AsNoTracking().SingleOrDefaultAsync(item => item.IdempotencyKey == key, cancellationToken);
                if (keyed is not null)
                {
                    throw await DuplicateFailureAsync(
                        keyed,
                        resolvedDevice,
                        $"Idempotency key was already used by scan event {keyed.Id} for {keyed.UnitSerial} ({keyed.ScanType} at {keyed.StageCode}).",
                        cancellationToken);
                }

                var unit = await FindUnitAsync(serial, request.Year, cancellationToken);
                if (unit is null)
                {
                    throw await FailureAsync(
                        "unknown_unit",
                        serial,
                        stageInput.Length == 0 ? null : stageInput,
                        $"Unit '{serial}' is not registered in Track & Trace.",
                        ErrorCodes.TraceUnknownUnit,
                        UnprocessableEntity,
                        "Unknown unit",
                        resolvedDevice,
                        new Dictionary<string, object?> { ["unitSerial"] = serial },
                        cancellationToken);
                }

                if (unit.Status == "decommissioned")
                {
                    throw await FailureAsync(
                        "unit_closed",
                        serial,
                        unit.StageCode,
                        $"Unit {unit.Serial} is decommissioned and can no longer be scanned.",
                        ErrorCodes.TraceUnitClosed,
                        UnprocessableEntity,
                        "Unit closed",
                        resolvedDevice,
                        new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["status"] = unit.Status },
                        cancellationToken);
                }

                if (unit.Status == "consumed")
                {
                    var consumeEvent = await db.Set<ScanEvent>().AsNoTracking()
                        .FirstOrDefaultAsync(item => item.UnitId == unit.Id && item.ScanType == "consume" && item.Status == "ok", cancellationToken);
                    if (scanType == "consume" && consumeEvent is not null)
                    {
                        throw await DuplicateFailureAsync(consumeEvent, resolvedDevice, $"Unit {unit.Serial} was already consumed by scan event {consumeEvent.Id}.", cancellationToken);
                    }

                    throw await FailureAsync(
                        "unit_consumed",
                        serial,
                        unit.StageCode,
                        $"Unit {unit.Serial} is packed inside another unit; unpack the parent first.",
                        ErrorCodes.TraceUnitConsumed,
                        UnprocessableEntity,
                        "Unit consumed",
                        resolvedDevice,
                        new Dictionary<string, object?> { ["unitSerial"] = unit.Serial },
                        cancellationToken);
                }

                if (unit.RouteId is null)
                {
                    throw await FailureAsync(
                        "invalid_stage",
                        serial,
                        stageInput.Length == 0 ? null : stageInput,
                        $"Unit {unit.Serial} has no trace route assigned.",
                        ErrorCodes.TraceInvalidStage,
                        UnprocessableEntity,
                        "Invalid stage",
                        resolvedDevice,
                        null,
                        cancellationToken);
                }

                var route = await db.Set<TraceRoute>().Include(item => item.Stages).AsNoTracking()
                    .SingleAsync(item => item.Id == unit.RouteId.Value, cancellationToken);
                var stages = route.Stages.OrderBy(stage => stage.Sequence).ToList();
                var requestedStage = stageInput.Length == 0 ? unit.StageCode : stageInput;
                var duplicateStage = scanType == "consume" ? unit.StageCode : requestedStage;
                var duplicate = scanType == "consume"
                    ? await db.Set<ScanEvent>().AsNoTracking()
                        .FirstOrDefaultAsync(item => item.UnitId == unit.Id && item.ScanType == "consume" && item.Status == "ok", cancellationToken)
                    : await db.Set<ScanEvent>().AsNoTracking()
                        .Where(item => item.UnitId == unit.Id
                                       && item.StageCode == duplicateStage
                                       && item.ScanType == scanType
                                       && (item.Status == "ok" || item.Status == "override" || item.Status == "rescan"))
                        .OrderBy(item => item.Id)
                        .FirstOrDefaultAsync(cancellationToken);
                if (duplicate is not null)
                {
                    var message = scanType == "consume"
                        ? $"Unit {unit.Serial} was already consumed by scan event {duplicate.Id}."
                        : $"Duplicate {scanType} scan for {unit.Serial} at {duplicateStage}; original event {duplicate.Id} occurred at {duplicate.OccurredAt:O}.";
                    throw await DuplicateFailureAsync(duplicate, resolvedDevice, message, cancellationToken);
                }

                var now = DateTimeOffset.UtcNow;
                var result = scanType switch
                {
                    "in" => await ScanInAsync(unit, route, stages, requestedStage, key, resolvedDevice, location, now, cancellationToken),
                    "out" => await ScanOutAsync(unit, route, stages, stageInput, key, resolvedDevice, location, now, cancellationToken),
                    "consume" => await ScanConsumeAsync(unit, stageInput, key, resolvedDevice, location, now, cancellationToken),
                    "qc" => await ScanQcAsync(unit, stageInput, key, resolvedDevice, location, now, cancellationToken),
                    "pack" => await ScanPackAsync(unit, stages, stageInput, request.ChildSerials, key, resolvedDevice, location, now, cancellationToken),
                    "unpack" => await ScanUnpackAsync(unit, stageInput, key, resolvedDevice, location, now, cancellationToken),
                    "decommission" => await ScanDecommissionAsync(unit, route, stages, stageInput, key, resolvedDevice, location, now, cancellationToken),
                    _ => throw AppException.Validation("Unsupported scan type.")
                };
                if (ownedTransaction is not null)
                {
                    await ownedTransaction.CommitAsync(cancellationToken);
                }

                return result;
            }
            catch (AppException) when (ownedTransaction is not null)
            {
                await ownedTransaction.CommitAsync(cancellationToken);
                throw;
            }
            catch (DbUpdateException exception) when (DbErrors.IsUniqueViolation(exception, "ix_scan_events_idempotency_key") && ownedTransaction is not null)
            {
                await ownedTransaction.RollbackAsync(cancellationToken);
                await ownedTransaction.DisposeAsync();
                ownedTransaction = null;
                db.ChangeTracker.Clear();
                var keyed = await db.Set<ScanEvent>().AsNoTracking().SingleOrDefaultAsync(item => item.IdempotencyKey == key, cancellationToken);
                if (keyed is null)
                {
                    throw;
                }

                throw await DuplicateFailureAsync(
                    keyed,
                    resolvedDevice,
                    $"Idempotency key was already used by scan event {keyed.Id} for {keyed.UnitSerial} ({keyed.ScanType} at {keyed.StageCode}).",
                    cancellationToken);
            }
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    public async Task<BatchScanResponse> BatchScanAsync(
        BatchScanRequest request,
        string? batchIdempotencyKey,
        string? deviceId,
        Guid? operatorId,
        bool deviceIdFromApiKey,
        CancellationToken cancellationToken = default)
    {
        var items = request.Items ?? [];
        if (items.Count == 0)
        {
            throw AppException.Validation("At least one scan item is required.");
        }

        if (items.Count > 500)
        {
            throw AppException.Validation("At most 500 scan items are allowed per batch.");
        }

        var batchKey = batchIdempotencyKey?.Trim();
        if (string.IsNullOrWhiteSpace(batchKey) && items.Any(item => string.IsNullOrWhiteSpace(item.IdempotencyKey)))
        {
            throw AppException.Validation("Provide an Idempotency-Key header or a per-item idempotencyKey.");
        }

        var results = new List<BatchScanItemResult>(items.Count);
        var succeeded = 0;
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var key = string.IsNullOrWhiteSpace(item.IdempotencyKey) ? $"{batchKey}:{index}" : item.IdempotencyKey.Trim();
            try
            {
                var scan = await ScanAsync(
                    new ScanRequest(item.Serial, item.StageCode, item.ScanType, item.Year, item.DeviceId, item.Location, item.ChildSerials),
                    key,
                    deviceId,
                    operatorId,
                    deviceIdFromApiKey,
                    cancellationToken);
                succeeded++;
                results.Add(new BatchScanItemResult(index, item.Serial, true, scan, null, null));
            }
            catch (AppException exception)
            {
                results.Add(new BatchScanItemResult(index, item.Serial, false, null, exception.Code, exception.Message));
            }
        }

        return new BatchScanResponse(items.Count, succeeded, items.Count - succeeded, results);
    }

    private async Task<ScanResponse> ScanInAsync(
        TraceUnit unit,
        TraceRoute route,
        IReadOnlyList<TraceRouteStage> stages,
        string targetStageCode,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var current = stages.FirstOrDefault(stage => stage.Code == unit.StageCode);
        var target = stages.FirstOrDefault(stage => stage.Code == targetStageCode);
        if (target is null)
        {
            throw await FailureAsync(
                "invalid_stage",
                unit.Serial,
                targetStageCode,
                $"Stage '{targetStageCode}' is not part of route '{route.Code}'.",
                ErrorCodes.TraceInvalidStage,
                UnprocessableEntity,
                "Invalid stage",
                deviceId,
                new Dictionary<string, object?> { ["stageCode"] = targetStageCode, ["routeCode"] = route.Code },
                cancellationToken);
        }

        if (target.Code == unit.StageCode)
        {
            var @event = NewScanEvent(unit, target.Code, "in", unit.Quantity, deviceId, location, now, key, new { serial = unit.Serial, stage = target.Code, mode = "ack" });
            db.Set<ScanEvent>().Add(@event);
            await db.SaveChangesAsync(cancellationToken);
            var next = current is null ? null : NextStage(current, stages);
            return ToScanResponse(@event, unit, next?.Code, 1, $"{unit.Serial} acknowledged at {target.Code}.");
        }

        var nextStage = current is null ? null : NextStage(current, stages);
        if (current is null || nextStage is null || nextStage.Code != target.Code)
        {
            throw await FailureAsync(
                "out_of_sequence",
                unit.Serial,
                target.Code,
                $"Unit {unit.Serial} is at {unit.StageCode}; expected 'in' at {unit.StageCode} or {nextStage?.Code ?? "no further stage"}.",
                ErrorCodes.TraceOutOfSequence,
                UnprocessableEntity,
                "Out of sequence",
                deviceId,
                new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["currentStage"] = unit.StageCode, ["expectedStage"] = nextStage?.Code, ["requestedStage"] = target.Code },
                cancellationToken);
        }

        await ValidateLeaveAsync(unit, current, deviceId, cancellationToken);
        var affected = await MoveUnitsToStageAsync(unit, route, target, now, cancellationToken);
        var advanceEvent = NewScanEvent(unit, target.Code, "in", unit.Quantity, deviceId, location, now, key, new { serial = unit.Serial, from = current.Code, to = target.Code, affectedUnits = affected.Count });
        db.Set<ScanEvent>().Add(advanceEvent);
        await db.SaveChangesAsync(cancellationToken);
        var nextAfterTarget = NextStage(target, stages);
        return ToScanResponse(advanceEvent, unit, nextAfterTarget?.Code, affected.Count, $"{unit.Serial} moved {current.Code} -> {target.Code}.");
    }

    private async Task<ScanResponse> ScanOutAsync(
        TraceUnit unit,
        TraceRoute route,
        IReadOnlyList<TraceRouteStage> stages,
        string stageInput,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (stageInput.Length > 0 && stageInput != unit.StageCode)
        {
            throw await FailureAsync(
                "out_of_sequence",
                unit.Serial,
                stageInput,
                $"Unit {unit.Serial} is at {unit.StageCode}, not {stageInput}.",
                ErrorCodes.TraceOutOfSequence,
                UnprocessableEntity,
                "Out of sequence",
                deviceId,
                new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["currentStage"] = unit.StageCode, ["requestedStage"] = stageInput },
                cancellationToken);
        }

        var current = stages.FirstOrDefault(stage => stage.Code == unit.StageCode);
        var next = current is null ? null : NextStage(current, stages);
        if (current is null || next is null)
        {
            throw await FailureAsync(
                "out_of_sequence",
                unit.Serial,
                unit.StageCode,
                $"Unit {unit.Serial} is at the final stage {unit.StageCode}; use the decommission flow to retire it.",
                ErrorCodes.TraceOutOfSequence,
                UnprocessableEntity,
                "Out of sequence",
                deviceId,
                new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["currentStage"] = unit.StageCode },
                cancellationToken);
        }

        if (next.Code == TerminalStageCode)
        {
            throw await FailureAsync(
                "out_of_sequence",
                unit.Serial,
                current.Code,
                $"Unit {unit.Serial} is at {current.Code}; use the decommission flow to retire it.",
                ErrorCodes.TraceOutOfSequence,
                UnprocessableEntity,
                "Out of sequence",
                deviceId,
                new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["currentStage"] = current.Code, ["expectedAction"] = "decommission" },
                cancellationToken);
        }

        await ValidateLeaveAsync(unit, current, deviceId, cancellationToken);
        var affected = await MoveUnitsToStageAsync(unit, route, next, now, cancellationToken);
        var @event = NewScanEvent(unit, current.Code, "out", unit.Quantity, deviceId, location, now, key, new { serial = unit.Serial, from = current.Code, to = next.Code, affectedUnits = affected.Count });
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);
        var nextAfterTarget = NextStage(next, stages);
        return ToScanResponse(@event, unit, nextAfterTarget?.Code, affected.Count, $"{unit.Serial} moved {current.Code} -> {next.Code}.");
    }

    private async Task<ScanResponse> ScanConsumeAsync(
        TraceUnit unit,
        string stageInput,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureSameStage(unit, stageInput);
        await ValidateNoHoldAsync(unit, unit.StageCode, deviceId, cancellationToken);
        unit.Status = "consumed";
        var @event = NewScanEvent(unit, unit.StageCode, "consume", 1m, deviceId, location, now, key, new { serial = unit.Serial, stage = unit.StageCode });
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);
        return ToScanResponse(@event, unit, null, 1, $"{unit.Serial} consumed at {unit.StageCode}.");
    }

    private async Task<ScanResponse> ScanQcAsync(
        TraceUnit unit,
        string stageInput,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureSameStage(unit, stageInput);
        var @event = NewScanEvent(unit, unit.StageCode, "qc", unit.Quantity, deviceId, location, now, key, new { serial = unit.Serial, stage = unit.StageCode });
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);
        return ToScanResponse(@event, unit, null, 1, $"QC scan recorded for {unit.Serial} at {unit.StageCode}.");
    }

    private async Task<ScanResponse> ScanPackAsync(
        TraceUnit parent,
        IReadOnlyList<TraceRouteStage> stages,
        string stageInput,
        IReadOnlyList<string>? childSerialsInput,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureSameStage(parent, stageInput);
        if (parent.UnitType is not ("kit" or "carton" or "crate" or "pallet_in" or "pallet_out"))
        {
            throw AppException.Validation("Only kit, carton, crate or pallet units can pack child serials.");
        }

        var childSerials = (childSerialsInput ?? []).Select(NormalizeSerial).Where(value => value.Length > 0).Distinct().ToList();
        if (childSerials.Count == 0)
        {
            throw AppException.Validation("pack scans require at least one child serial.");
        }

        if (childSerials.Count > 200)
        {
            throw AppException.Validation("At most 200 child serials can be packed into one unit.");
        }

        if (childSerials.Contains(parent.Serial))
        {
            throw AppException.Validation("A unit cannot be packed into itself.");
        }

        await ValidateNoHoldAsync(parent, parent.StageCode, deviceId, cancellationToken);
        var children = await db.Set<TraceUnit>().Where(item => childSerials.Contains(item.Serial)).ToListAsync(cancellationToken);
        var missing = childSerials.Where(serial => children.All(child => child.Serial != serial)).ToList();
        if (missing.Count > 0)
        {
            throw await FailureAsync(
                "unknown_unit",
                missing[0],
                parent.StageCode,
                $"Child unit(s) not registered: {string.Join(", ", missing)}.",
                ErrorCodes.TraceUnknownUnit,
                UnprocessableEntity,
                "Unknown unit",
                deviceId,
                new Dictionary<string, object?> { ["unitSerial"] = missing[0] },
                cancellationToken);
        }

        var childIds = children.Select(child => child.Id).ToList();
        var consumes = await db.Set<ScanEvent>().AsNoTracking()
            .Where(item => childIds.Contains(item.UnitId) && item.ScanType == "consume" && item.Status == "ok")
            .ToListAsync(cancellationToken);
        foreach (var child in children.OrderBy(item => item.Serial, StringComparer.Ordinal))
        {
            if (child.Status == "decommissioned")
            {
                throw await FailureAsync("unit_closed", child.Serial, child.StageCode, $"Child unit {child.Serial} is decommissioned.", ErrorCodes.TraceUnitClosed, UnprocessableEntity, "Unit closed", deviceId, null, cancellationToken);
            }

            var consume = consumes.FirstOrDefault(item => item.UnitId == child.Id);
            if (consume is not null)
            {
                throw await DuplicateFailureAsync(consume, deviceId, $"Child unit {child.Serial} was already consumed by scan event {consume.Id}.", cancellationToken);
            }

            if (child.Status == "consumed")
            {
                throw await FailureAsync("unit_consumed", child.Serial, child.StageCode, $"Child unit {child.Serial} is already consumed.", ErrorCodes.TraceUnitConsumed, UnprocessableEntity, "Unit consumed", deviceId, null, cancellationToken);
            }

            if (child.StageCode != parent.StageCode)
            {
                throw await FailureAsync(
                    "out_of_sequence",
                    child.Serial,
                    child.StageCode,
                    $"Child unit {child.Serial} is at {child.StageCode} but parent {parent.Serial} is at {parent.StageCode}.",
                    ErrorCodes.TraceOutOfSequence,
                    UnprocessableEntity,
                    "Out of sequence",
                    deviceId,
                    new Dictionary<string, object?> { ["unitSerial"] = child.Serial, ["currentStage"] = child.StageCode, ["expectedStage"] = parent.StageCode },
                    cancellationToken);
            }

            await ValidateNoHoldAsync(child, child.StageCode, deviceId, cancellationToken);
        }

        foreach (var child in children)
        {
            child.ParentId = parent.Id;
            child.Status = "consumed";
            db.Set<ScanEvent>().Add(new ScanEvent
            {
                OccurredAt = now,
                UnitId = child.Id,
                UnitSerial = child.Serial,
                StageCode = parent.StageCode,
                ScanType = "consume",
                Qty = 1m,
                DeviceId = deviceId,
                Location = location,
                OperatorId = null,
                Status = "ok",
                IdempotencyKey = $"{key}:consume:{child.Serial}",
                Payload = JsonSerializer.Serialize(new { serial = child.Serial, parent = parent.Serial, stage = parent.StageCode })
            });
        }

        parent.Status = "packed";
        var @event = NewScanEvent(parent, parent.StageCode, "pack", children.Count, deviceId, location, now, key, new { serial = parent.Serial, children = childSerials });
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);
        var current = stages.FirstOrDefault(stage => stage.Code == parent.StageCode);
        var next = current is null ? null : NextStage(current, stages);
        return ToScanResponse(@event, parent, next?.Code, children.Count, $"{children.Count} child unit(s) packed into {parent.Serial}.");
    }

    private async Task<ScanResponse> ScanUnpackAsync(
        TraceUnit parent,
        string stageInput,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureSameStage(parent, stageInput);
        await ValidateNoHoldAsync(parent, parent.StageCode, deviceId, cancellationToken);
        var children = await db.Set<TraceUnit>().Where(item => item.ParentId == parent.Id).OrderBy(item => item.Serial).ToListAsync(cancellationToken);
        if (children.Count == 0)
        {
            throw AppException.Validation($"Unit {parent.Serial} has no packed children to unpack.");
        }

        foreach (var child in children)
        {
            child.ParentId = null;
            if (child.Status == "consumed")
            {
                child.Status = "active";
            }

            db.Set<ScanEvent>().Add(new ScanEvent
            {
                OccurredAt = now,
                UnitId = child.Id,
                UnitSerial = child.Serial,
                StageCode = child.StageCode,
                ScanType = "unpack",
                Qty = 1m,
                DeviceId = deviceId,
                Location = location,
                Status = "ok",
                IdempotencyKey = $"{key}:unpack:{child.Serial}",
                Payload = JsonSerializer.Serialize(new { serial = child.Serial, parent = parent.Serial, stage = parent.StageCode })
            });
        }

        parent.Status = "active";
        var @event = NewScanEvent(parent, parent.StageCode, "unpack", children.Count, deviceId, location, now, key, new { serial = parent.Serial, children = children.Select(child => child.Serial).ToList() });
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);
        return ToScanResponse(@event, parent, null, children.Count, $"{children.Count} child unit(s) released from {parent.Serial}.");
    }

    private async Task<ScanResponse> ScanDecommissionAsync(
        TraceUnit unit,
        TraceRoute route,
        IReadOnlyList<TraceRouteStage> stages,
        string stageInput,
        string key,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        EnsureSameStage(unit, stageInput);
        await RequireQcConfirmationAsync(unit, deviceId, cancellationToken);
        var (affected, finalStage) = await RetireUnitsAsync(unit, route, stages, now, cancellationToken);
        var @event = NewScanEvent(unit, finalStage, "decommission", unit.Quantity, deviceId, location, now, key, new { serial = unit.Serial, affected = affected.Select(item => item.Serial).ToList(), mode = "scan" });
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);
        return ToScanResponse(@event, unit, null, affected.Count, $"{unit.Serial} decommissioned.");
    }

    private async Task ValidateLeaveAsync(TraceUnit unit, TraceRouteStage stage, string? deviceId, CancellationToken cancellationToken)
    {
        await ValidateNoHoldAsync(unit, stage.Code, deviceId, cancellationToken);
        if (!stage.RequiresInspection)
        {
            return;
        }

        var accepted = await quality.HasAcceptedInspectionAsync(unit.Serial, stage.Code, unit.StageEnteredAt, cancellationToken);
        if (accepted)
        {
            return;
        }

        throw await FailureAsync(
            "qc_gate_blocked",
            unit.Serial,
            stage.Code,
            $"Stage {stage.Code} requires an accepted quality inspection for {unit.Serial} before leaving.",
            ErrorCodes.QcGateBlocked,
            UnprocessableEntity,
            "QC gate blocked",
            deviceId,
            new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["stageCode"] = stage.Code, ["requiresInspection"] = true },
            cancellationToken);
    }

    private async Task ValidateNoHoldAsync(TraceUnit unit, string stageCode, string? deviceId, CancellationToken cancellationToken)
    {
        var hold = await FindActiveHoldAsync(unit.Serial, stageCode, cancellationToken);
        if (hold is null)
        {
            return;
        }

        throw await FailureAsync(
            "hold_active",
            unit.Serial,
            stageCode,
            $"Unit {unit.Serial} is on {hold.HoldType} hold at {stageCode}: {hold.Reason}",
            ErrorCodes.HoldActive,
            UnprocessableEntity,
            "Hold active",
            deviceId,
            new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["stageCode"] = stageCode, ["holdId"] = hold.Id, ["holdType"] = hold.HoldType, ["reason"] = hold.Reason },
            cancellationToken);
    }

    private async Task<TraceHold?> FindActiveHoldAsync(string unitSerial, string stageCode, CancellationToken cancellationToken) =>
        await db.Set<TraceHold>().AsNoTracking()
            .Where(hold => hold.Status == "active"
                           && ((hold.UnitSerial == unitSerial && (hold.StageCode == null || hold.StageCode == stageCode))
                               || (hold.UnitSerial == null && hold.StageCode == stageCode)))
            .OrderBy(hold => hold.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    private Task<TraceUnit?> FindUnitAsync(string serial, int? year, CancellationToken cancellationToken)
    {
        var query = db.Set<TraceUnit>().Where(item => item.Serial == serial);
        if (year is { } serialYear)
        {
            query = query.Where(item => item.SerialYear == serialYear);
        }

        return query.OrderByDescending(item => item.SerialYear).FirstOrDefaultAsync(cancellationToken);
    }

    private async Task RequireQcConfirmationAsync(TraceUnit unit, string? deviceId, CancellationToken cancellationToken)
    {
        if (await quality.HasQcConfirmationAsync(unit.Serial, cancellationToken))
        {
            return;
        }

        throw await FailureAsync(
            "qc_gate_blocked",
            unit.Serial,
            unit.StageCode,
            $"Decommissioning {unit.Serial} requires a recorded QC disposition.",
            ErrorCodes.QcConfirmationRequired,
            UnprocessableEntity,
            "QC confirmation required",
            deviceId,
            new Dictionary<string, object?> { ["unitSerial"] = unit.Serial, ["requiresQc"] = true },
            cancellationToken);
    }

    private async Task<User> RequireAnotherActiveUserAsync(
        string? email,
        Guid actorUserId,
        string missingMessage,
        string notFoundMessage,
        CancellationToken cancellationToken)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw AppException.Validation(missingMessage);
        }

        return await db.Set<User>().AsNoTracking()
            .FirstOrDefaultAsync(user => user.Email == normalized && user.IsActive && user.Id != actorUserId, cancellationToken)
            ?? throw AppException.Validation(notFoundMessage);
    }

    private async Task<List<TraceUnit>> MoveUnitsToStageAsync(
        TraceUnit unit,
        TraceRoute route,
        TraceRouteStage target,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var affected = await CollectUnitWithDescendantsAsync(unit, cancellationToken);
        foreach (var item in affected)
        {
            if (item.StageCode != target.Code)
            {
                await RecordStageTransitionAsync(route.Id, item.StageCode, target.Code, 1, cancellationToken);
                item.StageCode = target.Code;
            }

            item.StageEnteredAt = now;
        }

        if (target.Code == AcceptanceStageCode)
        {
            await DeriveAssetTagsAsync(affected.Where(item => item.AssetTag == null && item.UnitType is "device" or "kit").ToList(), now, cancellationToken);
        }

        return affected;
    }

    private async Task<List<TraceUnit>> CollectUnitWithDescendantsAsync(TraceUnit unit, CancellationToken cancellationToken)
    {
        var affected = new List<TraceUnit> { unit };
        var frontier = new List<Guid> { unit.Id };
        while (frontier.Count > 0)
        {
            var children = await db.Set<TraceUnit>()
                .Where(item => item.ParentId != null && frontier.Contains(item.ParentId.Value) && item.Status == "consumed")
                .ToListAsync(cancellationToken);
            if (children.Count == 0)
            {
                break;
            }

            affected.AddRange(children);
            frontier = children.Select(child => child.Id).ToList();
        }

        return affected;
    }

    private async Task<(List<TraceUnit> Affected, string FinalStage)> RetireUnitsAsync(
        TraceUnit unit,
        TraceRoute? route,
        IReadOnlyList<TraceRouteStage>? stages,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var affected = await CollectUnitWithDescendantsAsync(unit, cancellationToken);
        var terminal = stages?.FirstOrDefault(stage => stage.Code == TerminalStageCode);
        var finalStage = terminal?.Code ?? unit.StageCode;
        foreach (var item in affected)
        {
            if (route is not null && terminal is not null && item.StageCode != terminal.Code)
            {
                await RecordStageTransitionAsync(route.Id, item.StageCode, terminal.Code, 1, cancellationToken);
                item.StageCode = terminal.Code;
            }

            item.StageEnteredAt = now;
            item.Status = "decommissioned";
        }

        return (affected, finalStage);
    }

    private async Task DeriveAssetTagsAsync(IReadOnlyList<TraceUnit> units, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (units.Count == 0)
        {
            return;
        }

        var pattern = await db.Set<SerialPattern>().SingleOrDefaultAsync(item => item.UnitType == "asset", cancellationToken);
        if (pattern is null)
        {
            throw AppException.Validation("No serial pattern is configured for unit type 'asset'.");
        }

        foreach (var unit in units)
        {
            var sequence = pattern.NextSequence;
            pattern.NextSequence++;
            var tag = TraceSerial.Format(pattern.Prefix, now.Year, sequence);
            unit.AssetTag = tag;
            var range = db.Set<SerialRange>().Local.FirstOrDefault(item =>
                            item.Prefix == pattern.Prefix && item.Year == now.Year && item.ProductItemId == unit.ProductItemId && item.ToSequence + 1 == sequence)
                        ?? await db.Set<SerialRange>().FirstOrDefaultAsync(item =>
                            item.Prefix == pattern.Prefix && item.Year == now.Year && item.ProductItemId == unit.ProductItemId && item.ToSequence + 1 == sequence,
                            cancellationToken);
            if (range is not null)
            {
                range.ToSequence = sequence;
                range.ToSerial = tag;
                range.Count++;
            }
            else
            {
                db.Set<SerialRange>().Add(new SerialRange
                {
                    Prefix = pattern.Prefix,
                    Year = now.Year,
                    FromSerial = tag,
                    ToSerial = tag,
                    FromSequence = sequence,
                    ToSequence = sequence,
                    Count = 1,
                    ProductItemId = unit.ProductItemId
                });
            }
        }
    }

    private void EnsureSameStage(TraceUnit unit, string stageInput)
    {
        if (stageInput.Length > 0 && stageInput != unit.StageCode)
        {
            throw AppException.Validation($"Unit {unit.Serial} is at stage {unit.StageCode}, not {stageInput}.");
        }
    }

    private static TraceRouteStage? NextStage(TraceRouteStage current, IReadOnlyList<TraceRouteStage> stages) =>
        stages.OrderBy(stage => stage.Sequence).FirstOrDefault(stage => stage.Sequence > current.Sequence);

    private static ScanEvent NewScanEvent(
        TraceUnit unit,
        string stageCode,
        string scanType,
        decimal qty,
        string? deviceId,
        string? location,
        DateTimeOffset now,
        string key,
        object payload) =>
        new()
        {
            OccurredAt = now,
            UnitId = unit.Id,
            UnitSerial = unit.Serial,
            StageCode = stageCode,
            ScanType = scanType,
            Qty = qty,
            DeviceId = deviceId,
            Location = location,
            Status = "ok",
            IdempotencyKey = key,
            Payload = JsonSerializer.Serialize(payload)
        };

    private static ScanResponse ToScanResponse(ScanEvent @event, TraceUnit unit, string? nextStageCode, int affectedUnits, string? message) =>
        new(
            @event.Id,
            @event.OccurredAt,
            unit.Serial,
            unit.UnitType,
            @event.StageCode,
            @event.ScanType,
            @event.Status,
            unit.Status,
            unit.AssetTag,
            nextStageCode,
            affectedUnits,
            message);

    private async Task<AppException> DuplicateFailureAsync(ScanEvent original, string? deviceId, string message, CancellationToken cancellationToken)
    {
        var exceptionNo = await numbers.NextAsync("TEX", cancellationToken);
        db.Set<TraceException>().Add(new TraceException
        {
            ExceptionNo = exceptionNo,
            UnitSerial = original.UnitSerial,
            StageCode = original.StageCode,
            ExceptionType = "duplicate_scan",
            Message = message.Truncate(500)!,
            DeviceId = deviceId?.Truncate(120),
            Status = "open"
        });
        await db.SaveChangesAsync(cancellationToken);
        var extensions = new Dictionary<string, object?>
        {
            ["originalEventId"] = original.Id,
            ["originalOccurredAt"] = original.OccurredAt,
            ["originalStatus"] = original.Status,
            ["unitSerial"] = original.UnitSerial,
            ["stageCode"] = original.StageCode,
            ["scanType"] = original.ScanType,
            ["deviceId"] = original.DeviceId,
            ["exceptionNo"] = exceptionNo
        };
        return new AppException(ErrorCodes.TraceDuplicateScan, Conflict, "Duplicate scan", message, extensions: extensions);
    }

    private async Task<AppException> FailureAsync(
        string exceptionType,
        string? unitSerial,
        string? stageCode,
        string message,
        string code,
        int statusCode,
        string title,
        string? deviceId,
        IReadOnlyDictionary<string, object?>? extensions,
        CancellationToken cancellationToken)
    {
        var exceptionNo = await numbers.NextAsync("TEX", cancellationToken);
        db.Set<TraceException>().Add(new TraceException
        {
            ExceptionNo = exceptionNo,
            UnitSerial = unitSerial?.Truncate(60),
            StageCode = stageCode?.Truncate(40),
            ExceptionType = exceptionType,
            Message = message.Truncate(500)!,
            DeviceId = deviceId?.Truncate(120),
            Status = "open"
        });
        await db.SaveChangesAsync(cancellationToken);
        var merged = extensions is null
            ? new Dictionary<string, object?>()
            : new Dictionary<string, object?>(extensions);
        merged["exceptionNo"] = exceptionNo;
        return new AppException(code, statusCode, title, message, extensions: merged);
    }

    public async Task<List<HoldResponse>> ListHoldsAsync(string? status, CancellationToken cancellationToken = default)
    {
        var query = db.Set<TraceHold>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var normalized = status.Trim().ToLowerInvariant();
            query = query.Where(hold => hold.Status == normalized);
        }

        var holds = await query
            .OrderBy(hold => hold.Status == "active" ? 0 : 1)
            .ThenByDescending(hold => hold.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return holds.Select(MapHold).ToList();
    }

    public async Task<HoldResponse> CreateHoldAsync(CreateHoldRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var unitSerial = string.IsNullOrWhiteSpace(request.UnitSerial) ? null : NormalizeSerial(request.UnitSerial);
        var stageCode = string.IsNullOrWhiteSpace(request.StageCode) ? null : request.StageCode.Trim().ToUpperInvariant();
        if (unitSerial is null && stageCode is null)
        {
            throw AppException.Validation("A hold requires a unit serial or a stage code.");
        }

        if (unitSerial is not null && !await db.Set<TraceUnit>().AnyAsync(unit => unit.Serial == unitSerial, cancellationToken))
        {
            throw AppException.Validation($"Unit '{unitSerial}' was not found.");
        }

        if (stageCode is not null && !await db.Set<TraceRouteStage>().AnyAsync(stage => stage.Code == stageCode, cancellationToken))
        {
            throw AppException.Validation($"Stage '{stageCode}' was not found on any route.");
        }

        var holdType = string.IsNullOrWhiteSpace(request.HoldType) ? "quality" : request.HoldType.Trim().ToLowerInvariant();
        if (!HoldTypes.Contains(holdType))
        {
            throw AppException.Validation("Hold type must be one of: installation, documentation, quality.");
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw AppException.Validation("Hold reason is required and must be 500 characters or fewer.");
        }

        var hold = new TraceHold
        {
            UnitSerial = unitSerial,
            StageCode = stageCode,
            HoldType = holdType,
            Reason = reason,
            Status = "active",
            CreatedBy = actorUserId
        };
        db.Set<TraceHold>().Add(hold);
        await db.SaveChangesAsync(cancellationToken);
        return MapHold(hold);
    }

    public async Task<HoldResponse> ReleaseHoldAsync(Guid id, ReleaseHoldRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var hold = await db.Set<TraceHold>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Hold not found.");
        if (hold.Status == "released")
        {
            throw AppException.Validation("Hold is already released.");
        }

        var reason = (request.ReleaseReason ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw AppException.Validation("Release reason is required and must be 500 characters or fewer.");
        }

        hold.Status = "released";
        hold.ReleasedAt = DateTimeOffset.UtcNow;
        hold.ReleasedBy = actorUserId;
        hold.ReleaseReason = reason;
        await db.SaveChangesAsync(cancellationToken);
        return MapHold(hold);
    }

    public async Task<List<TraceExceptionResponse>> ListExceptionsAsync(string? status, CancellationToken cancellationToken = default)
    {
        var query = db.Set<TraceException>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var normalized = status.Trim().ToLowerInvariant();
            query = query.Where(item => item.Status == normalized);
        }

        var exceptions = await query.OrderByDescending(item => item.CreatedAt).Take(200).ToListAsync(cancellationToken);
        return exceptions.Select(MapException).ToList();
    }

    public async Task<TraceExceptionResponse> ResolveExceptionAsync(Guid id, ResolveExceptionRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var exception = await db.Set<TraceException>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Trace exception not found.");
        if (exception.Status == "resolved")
        {
            throw AppException.Validation($"Exception {exception.ExceptionNo} is already resolved.");
        }

        var notes = (request.ResolutionNotes ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(notes) || notes.Length > 500)
        {
            throw AppException.Validation("Resolution notes are required and must be 500 characters or fewer.");
        }

        exception.Status = "resolved";
        exception.ResolutionNotes = notes;
        exception.ResolvedBy = actorUserId;
        exception.ResolvedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return MapException(exception);
    }

    public async Task<OverrideResponse> RequestOverrideAsync(OverrideRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var reason = (request.Reason ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 300)
        {
            throw AppException.Validation("Override reason is required and must be 300 characters or fewer.");
        }

        var secondApprover = await RequireAnotherActiveUserAsync(
            request.SecondApproverEmail,
            actorUserId,
            "A second approver email is required.",
            "Second approver must be another active user.",
            cancellationToken);
        var serial = NormalizeSerial(request.UnitSerial);
        if (serial.Length == 0)
        {
            throw AppException.Validation("Unit serial is required.");
        }

        var unit = await FindUnitAsync(serial, request.Year, cancellationToken)
            ?? throw new AppException(ErrorCodes.TraceUnknownUnit, UnprocessableEntity, "Unknown unit", $"Unit '{serial}' is not registered in Track & Trace.");
        if (unit.Status == "decommissioned")
        {
            throw new AppException(ErrorCodes.TraceUnitClosed, UnprocessableEntity, "Unit closed", $"Unit {unit.Serial} is decommissioned.");
        }

        if (unit.RouteId is null)
        {
            throw new AppException(ErrorCodes.TraceInvalidStage, UnprocessableEntity, "Invalid stage", $"Unit {unit.Serial} has no trace route assigned.");
        }

        var scanType = string.IsNullOrWhiteSpace(request.ScanType) ? "out" : request.ScanType.Trim().ToLowerInvariant();
        if (scanType is not ("in" or "out"))
        {
            throw AppException.Validation("Override scan type must be 'in' or 'out'.");
        }

        var route = await db.Set<TraceRoute>().Include(item => item.Stages).AsNoTracking()
            .SingleAsync(item => item.Id == unit.RouteId.Value, cancellationToken);
        var stages = route.Stages.OrderBy(stage => stage.Sequence).ToList();
        var stageCode = string.IsNullOrWhiteSpace(request.StageCode) ? unit.StageCode : request.StageCode.Trim().ToUpperInvariant();
        var stage = stages.FirstOrDefault(item => item.Code == stageCode)
            ?? throw new AppException(ErrorCodes.TraceInvalidStage, UnprocessableEntity, "Invalid stage", $"Stage '{stageCode}' is not part of route '{route.Code}'.");
        if (unit.StageCode == stageCode && scanType == "out")
        {
            var next = NextStage(stage, stages);
            if (next is null || next.Code == TerminalStageCode)
            {
                throw AppException.Validation($"Stage {stage.Code} cannot be overridden further; use the decommission flow to retire {unit.Serial}.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var overrideRecord = new TraceOverride
        {
            UnitSerial = unit.Serial,
            StageCode = stageCode,
            ScanType = scanType,
            Outcome = "pending",
            Reason = reason,
            SecondApproverEmail = secondApprover.Email,
            RequestedBy = actorUserId,
            RequestedAt = now
        };
        db.Set<TraceOverride>().Add(overrideRecord);
        await db.SaveChangesAsync(cancellationToken);
        return new OverrideResponse(
            overrideRecord.Id,
            unit.Serial,
            stageCode,
            scanType,
            "pending",
            reason,
            secondApprover.Email,
            actorUserId,
            now,
            null);
    }

    public async Task<OverrideResponse> ApproveOverrideAsync(Guid id, Guid actorUserId, string? actorEmail, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var overrideRecord = await db.Set<TraceOverride>().SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Override request not found.");
        await DbLocks.AcquireAsync(db, DbLocks.TraceSerialKey(overrideRecord.UnitSerial), cancellationToken);
        await db.Entry(overrideRecord).ReloadAsync(cancellationToken);
        if (!string.Equals(overrideRecord.Outcome, "pending", StringComparison.Ordinal))
        {
            throw AppException.Validation("Override request is no longer pending.");
        }

        if (overrideRecord.RequestedBy == actorUserId)
        {
            throw new AppException(ErrorCodes.DutyConflict, 403, "Duty conflict", "The requester cannot approve their own override request.");
        }

        if (string.IsNullOrWhiteSpace(actorEmail)
            || !string.Equals(actorEmail.Trim(), overrideRecord.SecondApproverEmail, StringComparison.OrdinalIgnoreCase))
        {
            throw new AppException(ErrorCodes.Forbidden, 403, "Forbidden", "Only the nominated second approver can approve this override.");
        }

        var unit = await FindUnitAsync(overrideRecord.UnitSerial, null, cancellationToken)
            ?? throw AppException.NotFound($"Unit '{overrideRecord.UnitSerial}' was not found.");
        if (unit.Status == "decommissioned")
        {
            throw new AppException(ErrorCodes.TraceUnitClosed, UnprocessableEntity, "Unit closed", $"Unit {unit.Serial} is decommissioned.");
        }

        if (unit.RouteId is null)
        {
            throw new AppException(ErrorCodes.TraceInvalidStage, UnprocessableEntity, "Invalid stage", $"Unit {unit.Serial} has no trace route assigned.");
        }

        var route = await db.Set<TraceRoute>().Include(item => item.Stages).AsNoTracking()
            .SingleAsync(item => item.Id == unit.RouteId.Value, cancellationToken);
        var stages = route.Stages.OrderBy(stage => stage.Sequence).ToList();
        var stage = stages.FirstOrDefault(item => item.Code == overrideRecord.StageCode)
            ?? throw new AppException(ErrorCodes.TraceInvalidStage, UnprocessableEntity, "Invalid stage", $"Stage '{overrideRecord.StageCode}' is not part of route '{route.Code}'.");
        var now = DateTimeOffset.UtcNow;
        var outcome = "override";
        string? nextStageCode = null;
        if (unit.StageCode != overrideRecord.StageCode)
        {
            outcome = "rescan";
        }
        else if (overrideRecord.ScanType == "out")
        {
            var next = NextStage(stage, stages);
            if (next is null || next.Code == TerminalStageCode)
            {
                throw AppException.Validation($"Stage {stage.Code} cannot be overridden further; use the decommission flow to retire {unit.Serial}.");
            }

            await MoveUnitsToStageAsync(unit, route, next, now, cancellationToken);
            nextStageCode = NextStage(next, stages)?.Code;
        }

        var @event = new ScanEvent
        {
            OccurredAt = now,
            UnitId = unit.Id,
            UnitSerial = unit.Serial,
            StageCode = overrideRecord.StageCode,
            ScanType = overrideRecord.ScanType,
            Qty = unit.Quantity,
            DeviceId = $"user:{actorUserId}",
            Status = outcome == "rescan" ? "rescan" : "override",
            OverrideReason = overrideRecord.Reason,
            OverrideId = overrideRecord.Id,
            IdempotencyKey = $"override:{overrideRecord.Id}",
            Payload = JsonSerializer.Serialize(new
            {
                serial = unit.Serial,
                stage = overrideRecord.StageCode,
                scanType = overrideRecord.ScanType,
                outcome,
                reason = overrideRecord.Reason,
                secondApprover = overrideRecord.SecondApproverEmail,
                approvedBy = actorUserId
            })
        };
        db.Set<ScanEvent>().Add(@event);
        overrideRecord.Outcome = outcome;
        overrideRecord.ScanEventId = @event.Id;
        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        var scanResponse = ToScanResponse(
            @event,
            unit,
            nextStageCode,
            1,
            outcome == "rescan"
                ? $"{unit.Serial} was already past {overrideRecord.StageCode}; rescan recorded."
                : $"{unit.Serial} overridden at {overrideRecord.StageCode} by {overrideRecord.RequestedBy} with approval of {overrideRecord.SecondApproverEmail}.");
        return new OverrideResponse(
            overrideRecord.Id,
            unit.Serial,
            overrideRecord.StageCode,
            overrideRecord.ScanType,
            outcome,
            overrideRecord.Reason,
            overrideRecord.SecondApproverEmail,
            overrideRecord.RequestedBy,
            overrideRecord.RequestedAt,
            scanResponse);
    }

    public async Task<List<DecommissionRecordResponse>> ListDecommissionRecordsAsync(CancellationToken cancellationToken = default)
    {
        var records = await db.Set<DecommissionRecord>().AsNoTracking()
            .OrderByDescending(record => record.DecommissionedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        var unitIds = records.Select(record => record.UnitId).Distinct().ToList();
        var units = await db.Set<TraceUnit>().AsNoTracking()
            .Where(unit => unitIds.Contains(unit.Id))
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        return records.Select(record =>
        {
            units.TryGetValue(record.UnitId, out var unit);
            return new DecommissionRecordResponse(
                record.Id,
                record.UnitId,
                record.UnitSerial,
                unit?.UnitType ?? "unknown",
                record.WitnessName,
                record.ApproverEmail,
                record.Reason,
                record.Disposition,
                record.Notes,
                record.DecommissionedAt,
                unit?.StageCode ?? TerminalStageCode,
                []);
        }).ToList();
    }

    public async Task<DecommissionRecordResponse> DecommissionAsync(CreateDecommissionRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var witnessName = (request.WitnessName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(witnessName) || witnessName.Length > 150)
        {
            throw AppException.Validation("Witness name is required and must be 150 characters or fewer.");
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
        {
            throw AppException.Validation("Decommission reason is required and must be 500 characters or fewer.");
        }

        var disposition = string.IsNullOrWhiteSpace(request.Disposition) ? "scrap" : request.Disposition.Trim().ToLowerInvariant();
        if (!Dispositions.Contains(disposition))
        {
            throw AppException.Validation("Disposition must be one of: scrap, refurbish, return, disposal.");
        }

        var approver = await RequireAnotherActiveUserAsync(
            request.ApproverEmail,
            actorUserId,
            "Approver email is required.",
            "Approver must be another active user.",
            cancellationToken);
        var serial = NormalizeSerial(request.UnitSerial);
        var unit = await FindUnitAsync(serial, request.Year, cancellationToken)
            ?? throw AppException.NotFound($"Unit '{serial}' was not found.");
        if (unit.Status == "decommissioned" || await db.Set<DecommissionRecord>().AnyAsync(record => record.UnitId == unit.Id, cancellationToken))
        {
            throw AppException.Validation($"Unit {unit.Serial} is already decommissioned.");
        }

        if (unit.Status == "consumed")
        {
            throw AppException.Validation($"Unit {unit.Serial} is packed inside another unit; unpack it before decommissioning.");
        }

        await RequireQcConfirmationAsync(unit, "decommission", cancellationToken);

        var now = DateTimeOffset.UtcNow;
        TraceRoute? route = null;
        IReadOnlyList<TraceRouteStage>? stages = null;
        if (unit.RouteId is { } routeId)
        {
            route = await db.Set<TraceRoute>().Include(item => item.Stages).AsNoTracking().SingleAsync(item => item.Id == routeId, cancellationToken);
            stages = route.Stages;
        }

        var (affected, finalStage) = await RetireUnitsAsync(unit, route, stages, now, cancellationToken);

        var record = new DecommissionRecord
        {
            UnitId = unit.Id,
            UnitSerial = unit.Serial,
            WitnessName = witnessName,
            ApproverEmail = approver.Email,
            ApprovedBy = actorUserId,
            Reason = reason,
            Disposition = disposition,
            Notes = request.Notes?.Trim().Truncate(1000),
            DecommissionedAt = now
        };
        db.Set<DecommissionRecord>().Add(record);
        var @event = new ScanEvent
        {
            OccurredAt = now,
            UnitId = unit.Id,
            UnitSerial = unit.Serial,
            StageCode = finalStage,
            ScanType = "decommission",
            Qty = unit.Quantity,
            DeviceId = "decommission",
            OperatorId = actorUserId,
            Status = "ok",
            IdempotencyKey = $"decommission:{record.Id}",
            Payload = JsonSerializer.Serialize(new { serial = unit.Serial, witness = witnessName, approver = approver.Email, disposition, affected = affected.Select(item => item.Serial).ToList() })
        };
        db.Set<ScanEvent>().Add(@event);
        await db.SaveChangesAsync(cancellationToken);

        return new DecommissionRecordResponse(
            record.Id,
            unit.Id,
            unit.Serial,
            unit.UnitType,
            witnessName,
            approver.Email,
            reason,
            disposition,
            record.Notes,
            now,
            finalStage,
            affected.Skip(1).Select(item => item.Serial).ToList());
    }

    private static HoldResponse MapHold(TraceHold hold) =>
        new(hold.Id, hold.UnitSerial, hold.StageCode, hold.HoldType, hold.Reason, hold.Status, hold.CreatedBy, hold.CreatedAt, hold.ReleasedAt, hold.ReleaseReason);

    private static TraceExceptionResponse MapException(TraceException item) =>
        new(item.Id, item.ExceptionNo, item.UnitSerial, item.StageCode, item.ExceptionType, item.Message, item.DeviceId, item.Status, item.ResolutionNotes, item.CreatedAt, item.ResolvedAt);
}
