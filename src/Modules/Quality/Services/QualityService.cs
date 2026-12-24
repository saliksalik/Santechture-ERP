using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Quality.Contracts;
using Santechture.Modules.Quality.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Quality.Services;

/// <summary>Quality masters, stage inspections, dispositions, QC gate lookup, NCM/CAPA and Pareto analytics.</summary>
public sealed class QualityService(SantechtureDbContext db, DocumentNumberService numbers)
{
    private static readonly HashSet<string> Dispositions = new(StringComparer.Ordinal) { "accept", "rework", "block", "reject" };
    private static readonly HashSet<string> ResultValues = new(StringComparer.Ordinal) { "pass", "fail", "na" };
    private static readonly HashSet<string> Severities = new(StringComparer.Ordinal) { "minor", "major", "critical" };
    private static readonly HashSet<string> CapaTypes = new(StringComparer.Ordinal) { "corrective", "preventive" };

    public async Task<List<DefectCodeResponse>> ListDefectCodesAsync(CancellationToken cancellationToken = default)
    {
        var codes = await db.Set<DefectCode>().AsNoTracking().OrderBy(code => code.Code).Take(500).ToListAsync(cancellationToken);
        return codes.Select(MapDefectCode).ToList();
    }

    public async Task<DefectCodeResponse> CreateDefectCodeAsync(CreateDefectCodeRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Defect code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Defect name is required and must be 150 characters or fewer.");
        }

        if (await db.Set<DefectCode>().AnyAsync(item => item.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Defect code '{code}' already exists.");
        }

        var severity = string.IsNullOrWhiteSpace(request.Severity) ? "major" : request.Severity.Trim().ToLowerInvariant();
        if (!Severities.Contains(severity))
        {
            throw AppException.Validation("Severity must be one of: minor, major, critical.");
        }

        var entity = new DefectCode
        {
            Code = code,
            Name = name,
            Category = string.IsNullOrWhiteSpace(request.Category) ? "process" : request.Category.Trim().ToLowerInvariant().Truncate(40)!,
            Severity = severity,
            IsActive = true
        };
        db.Set<DefectCode>().Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return MapDefectCode(entity);
    }

    public async Task<List<SamplingPlanResponse>> ListSamplingPlansAsync(CancellationToken cancellationToken = default)
    {
        var plans = await db.Set<SamplingPlan>().AsNoTracking().OrderBy(plan => plan.LotSizeFrom).Take(500).ToListAsync(cancellationToken);
        return plans.Select(MapSamplingPlan).ToList();
    }

    public async Task<SamplingPlanResponse> CreateSamplingPlanAsync(CreateSamplingPlanRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Sampling plan code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Sampling plan name is required and must be 150 characters or fewer.");
        }

        if (request.LotSizeFrom < 0 || request.LotSizeTo < request.LotSizeFrom)
        {
            throw AppException.Validation("Lot size range is invalid.");
        }

        if (request.SampleSize < 1 || request.AcceptNumber < 0 || request.RejectNumber <= request.AcceptNumber)
        {
            throw AppException.Validation("Sample size, accept and reject numbers are invalid.");
        }

        if (await db.Set<SamplingPlan>().AnyAsync(plan => plan.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Sampling plan '{code}' already exists.");
        }

        var entity = new SamplingPlan
        {
            Code = code,
            Name = name,
            LotSizeFrom = request.LotSizeFrom,
            LotSizeTo = request.LotSizeTo,
            SampleSize = request.SampleSize,
            AcceptNumber = request.AcceptNumber,
            RejectNumber = request.RejectNumber,
            IsActive = true
        };
        db.Set<SamplingPlan>().Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        return MapSamplingPlan(entity);
    }

    public async Task<SampleSizeResponse> LookupSampleSizeAsync(int lotSize, CancellationToken cancellationToken = default)
    {
        if (lotSize < 1)
        {
            throw AppException.Validation("Lot size must be greater than zero.");
        }

        var plan = await db.Set<SamplingPlan>().AsNoTracking()
            .Where(item => item.IsActive && item.LotSizeFrom <= lotSize && item.LotSizeTo >= lotSize)
            .OrderBy(item => item.LotSizeFrom)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw AppException.NotFound($"No sampling plan covers lot size {lotSize}.");
        return new SampleSizeResponse(plan.Code, plan.Name, lotSize, plan.SampleSize, plan.AcceptNumber, plan.RejectNumber);
    }

    public async Task<List<InspectionTemplateResponse>> ListTemplatesAsync(CancellationToken cancellationToken = default)
    {
        var templates = await db.Set<InspectionTemplate>().AsNoTracking()
            .Include(template => template.Items)
            .OrderBy(template => template.Code)
            .Take(200)
            .ToListAsync(cancellationToken);
        return templates.Select(MapTemplate).ToList();
    }

    public async Task<InspectionTemplateResponse> CreateTemplateAsync(CreateInspectionTemplateRequest request, CancellationToken cancellationToken = default)
    {
        var code = (request.Code ?? string.Empty).Trim().ToUpperInvariant();
        var name = (request.Name ?? string.Empty).Trim();
        var stageCode = (request.StageCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code) || code.Length > 40)
        {
            throw AppException.Validation("Template code is required and must be 40 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Template name is required and must be 150 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 40)
        {
            throw AppException.Validation("Template stage code is required and must be 40 characters or fewer.");
        }

        if (await db.Set<InspectionTemplate>().AnyAsync(template => template.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Inspection template '{code}' already exists.");
        }

        var items = new List<InspectionTemplateItem>();
        var sequence = 0;
        foreach (var input in request.Items ?? [])
        {
            sequence++;
            var checkPoint = (input.CheckPoint ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(checkPoint) || checkPoint.Length > 300)
            {
                throw AppException.Validation("Every checklist item requires a check point of at most 300 characters.");
            }

            items.Add(new InspectionTemplateItem
            {
                Sequence = input.Sequence > 0 ? input.Sequence : sequence,
                CheckPoint = checkPoint,
                Required = input.Required ?? true
            });
        }

        var template = new InspectionTemplate
        {
            Code = code,
            Name = name,
            StageCode = stageCode,
            Description = request.Description?.Trim().Truncate(500),
            IsActive = true,
            Items = items
        };
        db.Set<InspectionTemplate>().Add(template);
        await db.SaveChangesAsync(cancellationToken);
        return MapTemplate(template);
    }

    public async Task<List<InspectionResponse>> ListInspectionsAsync(CancellationToken cancellationToken = default)
    {
        var inspections = await db.Set<Inspection>().AsNoTracking()
            .Include(inspection => inspection.Results)
            .OrderByDescending(inspection => inspection.InspectedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapInspectionsAsync(inspections, cancellationToken);
    }

    public async Task<InspectionResponse> CreateInspectionAsync(CreateInspectionRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var unitSerial = (request.UnitSerial ?? string.Empty).Trim().ToUpperInvariant();
        var stageCode = (request.StageCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(unitSerial) || unitSerial.Length > 60)
        {
            throw AppException.Validation("Unit serial is required and must be 60 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(stageCode) || stageCode.Length > 40)
        {
            throw AppException.Validation("Stage code is required and must be 40 characters or fewer.");
        }

        InspectionTemplate? template = null;
        if (request.TemplateId is { } templateId)
        {
            template = await db.Set<InspectionTemplate>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken)
                ?? throw AppException.Validation("Inspection template not found.");
        }

        if (request.DefectCodeId is { } defectId)
        {
            await EnsureDefectCodeExistsAsync(defectId, cancellationToken);
        }

        var inputs = request.Results ?? [];
        if (inputs.Count == 0)
        {
            throw AppException.Validation("At least one inspection result is required.");
        }

        var results = new List<InspectionResult>();
        foreach (var input in inputs)
        {
            var checkPoint = (input.CheckPoint ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(checkPoint) || checkPoint.Length > 300)
            {
                throw AppException.Validation("Each inspection result requires a check point of at most 300 characters.");
            }

            var result = (input.Result ?? "pass").Trim().ToLowerInvariant();
            if (!ResultValues.Contains(result))
            {
                throw AppException.Validation("Inspection result must be one of: pass, fail, na.");
            }

            results.Add(new InspectionResult
            {
                CheckPoint = checkPoint,
                Result = result,
                MeasuredValue = input.MeasuredValue?.Trim().Truncate(80),
                Notes = input.Notes?.Trim().Truncate(300)
            });
        }

        var inspection = new Inspection
        {
            InspectionNo = await numbers.NextAsync("QCI", cancellationToken),
            TemplateId = template?.Id,
            TemplateCode = template?.Code,
            UnitSerial = unitSerial,
            StageCode = stageCode,
            Status = "completed",
            DefectCodeId = request.DefectCodeId,
            Notes = request.Notes?.Trim().Truncate(1000),
            EvidenceName = request.EvidenceName?.Trim().Truncate(200),
            InspectorId = actorUserId,
            InspectedAt = DateTimeOffset.UtcNow,
            Results = results
        };
        db.Set<Inspection>().Add(inspection);
        await db.SaveChangesAsync(cancellationToken);
        return (await MapInspectionsAsync([inspection], cancellationToken)).Single();
    }

    public async Task<InspectionResponse> RecordDispositionAsync(
        Guid id,
        RecordDispositionRequest request,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var inspection = await db.Set<Inspection>().Include(item => item.Results).SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Inspection not found.");
        var disposition = (request.Disposition ?? string.Empty).Trim().ToLowerInvariant();
        if (!Dispositions.Contains(disposition))
        {
            throw AppException.Validation("Disposition must be one of: accept, rework, block, reject.");
        }

        if (inspection.Disposition is not null)
        {
            throw AppException.Validation($"A disposition ({inspection.Disposition}) has already been recorded for {inspection.InspectionNo}.");
        }

        if (request.DefectCodeId is { } defectId)
        {
            await EnsureDefectCodeExistsAsync(defectId, cancellationToken);
            inspection.DefectCodeId = defectId;
        }

        if (!string.IsNullOrWhiteSpace(request.Notes))
        {
            inspection.Notes = request.Notes.Trim().Truncate(1000);
        }

        inspection.Disposition = disposition;
        if (disposition is "block" or "reject")
        {
            var ncmNo = await numbers.NextAsync("NCM", cancellationToken);
            var ncm = new NonConformance
            {
                NcmNo = ncmNo,
                InspectionId = inspection.Id,
                InspectionNo = inspection.InspectionNo,
                UnitSerial = inspection.UnitSerial,
                StageCode = inspection.StageCode,
                DefectCodeId = inspection.DefectCodeId,
                Title = $"Inspection failure {inspection.InspectionNo}: {inspection.UnitSerial} at {inspection.StageCode}".Truncate(200)!,
                Description = string.IsNullOrWhiteSpace(request.Notes) ? $"Disposition {disposition} recorded by QC." : request.Notes.Trim().Truncate(1000),
                Status = "open",
                RaisedBy = actorUserId,
                RaisedAt = DateTimeOffset.UtcNow
            };
            db.Set<NonConformance>().Add(ncm);
            inspection.NcmId = ncm.Id;
            inspection.NcmNo = ncmNo;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await MapInspectionsAsync([inspection], cancellationToken)).Single();
    }

    public Task<bool> HasAcceptedInspectionAsync(string unitSerial, string stageCode, DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        var serial = unitSerial.Trim().ToUpperInvariant();
        var stage = stageCode.Trim().ToUpperInvariant();
        return db.Set<Inspection>().AsNoTracking().AnyAsync(
            inspection => inspection.UnitSerial == serial
                          && inspection.StageCode == stage
                          && inspection.Disposition == "accept"
                          && inspection.InspectedAt >= since,
            cancellationToken);
    }

    public Task<bool> HasQcConfirmationAsync(string unitSerial, CancellationToken cancellationToken = default)
    {
        var serial = unitSerial.Trim().ToUpperInvariant();
        return db.Set<Inspection>().AsNoTracking().AnyAsync(
            inspection => inspection.UnitSerial == serial && inspection.Disposition != null,
            cancellationToken);
    }

    public async Task<List<NcmResponse>> ListNcmsAsync(CancellationToken cancellationToken = default)
    {
        var ncms = await db.Set<NonConformance>().AsNoTracking()
            .Include(ncm => ncm.Capas)
            .OrderByDescending(ncm => ncm.RaisedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapNcmsAsync(ncms, cancellationToken);
    }

    public async Task<NcmResponse> CreateNcmAsync(CreateNcmRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(title) || title.Length > 200)
        {
            throw AppException.Validation("NCM title is required and must be 200 characters or fewer.");
        }

        Inspection? inspection = null;
        if (request.InspectionId is { } inspectionId)
        {
            inspection = await db.Set<Inspection>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == inspectionId, cancellationToken)
                ?? throw AppException.Validation("Inspection not found.");
        }

        if (request.DefectCodeId is { } defectId)
        {
            await EnsureDefectCodeExistsAsync(defectId, cancellationToken);
        }

        var ncm = new NonConformance
        {
            NcmNo = await numbers.NextAsync("NCM", cancellationToken),
            InspectionId = inspection?.Id,
            InspectionNo = inspection?.InspectionNo,
            UnitSerial = (request.UnitSerial ?? inspection?.UnitSerial)?.Trim().ToUpperInvariant().Truncate(60),
            StageCode = (request.StageCode ?? inspection?.StageCode)?.Trim().ToUpperInvariant().Truncate(40),
            DefectCodeId = request.DefectCodeId ?? inspection?.DefectCodeId,
            Title = title,
            Description = request.Description?.Trim().Truncate(1000),
            RootCause = request.RootCause?.Trim().Truncate(500),
            Status = "open",
            Owner = request.Owner?.Trim().Truncate(120),
            RaisedBy = actorUserId,
            RaisedAt = DateTimeOffset.UtcNow
        };
        db.Set<NonConformance>().Add(ncm);
        await db.SaveChangesAsync(cancellationToken);
        return (await MapNcmsAsync([ncm], cancellationToken)).Single();
    }

    public async Task<NcmResponse> AddCapaAsync(Guid ncmId, CreateCapaRequest request, CancellationToken cancellationToken = default)
    {
        var ncm = await db.Set<NonConformance>().Include(item => item.Capas).SingleOrDefaultAsync(item => item.Id == ncmId, cancellationToken)
            ?? throw AppException.NotFound("NCM not found.");
        var actionType = (request.ActionType ?? "corrective").Trim().ToLowerInvariant();
        if (!CapaTypes.Contains(actionType))
        {
            throw AppException.Validation("CAPA action type must be corrective or preventive.");
        }

        var description = (request.Description ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(description) || description.Length > 1000)
        {
            throw AppException.Validation("CAPA description is required and must be 1000 characters or fewer.");
        }

        var owner = (request.Owner ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(owner) || owner.Length > 120)
        {
            throw AppException.Validation("CAPA owner is required and must be 120 characters or fewer.");
        }

        if (request.DueDate == default)
        {
            throw AppException.Validation("CAPA due date is required.");
        }

        var capa = new CapaAction
        {
            CapaNo = await numbers.NextAsync("CAPA", cancellationToken),
            NcmId = ncm.Id,
            ActionType = actionType,
            Description = description,
            RootCause = request.RootCause?.Trim().Truncate(500),
            Owner = owner,
            DueDate = request.DueDate,
            Status = "open"
        };
        db.Set<CapaAction>().Add(capa);
        if (ncm.Status == "closed")
        {
            ncm.Status = "open";
            ncm.ClosedAt = null;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await MapNcmsAsync([ncm], cancellationToken)).Single();
    }

    public async Task<NcmResponse> CloseCapaAsync(Guid capaId, CloseCapaRequest request, CancellationToken cancellationToken = default)
    {
        var capa = await db.Set<CapaAction>().SingleOrDefaultAsync(item => item.Id == capaId, cancellationToken)
            ?? throw AppException.NotFound("CAPA action not found.");
        if (capa.Status == "closed")
        {
            throw AppException.Validation($"CAPA {capa.CapaNo} is already closed.");
        }

        var evidence = request.EvidenceName?.Trim().Truncate(200);
        var notes = request.ClosureNotes?.Trim().Truncate(500);
        if (string.IsNullOrWhiteSpace(evidence) && string.IsNullOrWhiteSpace(notes))
        {
            throw AppException.Validation("Closing a CAPA requires an evidence file name or closure notes.");
        }

        var now = DateTimeOffset.UtcNow;
        capa.Status = "closed";
        capa.CompletedAt ??= now;
        capa.ClosedAt = now;
        capa.EvidenceName = evidence;
        capa.ClosureNotes = notes;

        var ncm = await db.Set<NonConformance>().Include(item => item.Capas).SingleAsync(item => item.Id == capa.NcmId, cancellationToken);
        var allClosed = ncm.Capas.Count > 0 && ncm.Capas.All(item => item.Id == capa.Id || item.Status == "closed");
        if (allClosed)
        {
            ncm.Status = "closed";
            ncm.ClosedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return (await MapNcmsAsync([ncm], cancellationToken)).Single();
    }

    public async Task<QualityParetoResponse> GetParetoAsync(DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default)
    {
        var end = to ?? DateTimeOffset.UtcNow;
        var start = from ?? end.AddDays(-90);
        if (start > end)
        {
            throw AppException.Validation("The 'from' date must be before the 'to' date.");
        }

        var counts = await db.Set<NonConformance>().AsNoTracking()
            .Where(ncm => ncm.RaisedAt >= start && ncm.RaisedAt <= end)
            .GroupBy(ncm => ncm.DefectCodeId)
            .Select(group => new { DefectCodeId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var defects = await LoadDefectsAsync(counts.Select(count => count.DefectCodeId), cancellationToken);
        var rows = BuildPareto(counts.Select(count => (count.DefectCodeId, count.Count)), defects);
        return new QualityParetoResponse(start, end, counts.Sum(count => count.Count), rows);
    }

    public async Task<QualityAnalyticsResponse> GetAnalyticsAsync(CancellationToken cancellationToken = default)
    {
        var totalInspections = await db.Set<Inspection>().AsNoTracking().CountAsync(cancellationToken);
        var passed = await db.Set<Inspection>().AsNoTracking().CountAsync(inspection => inspection.Disposition == "accept", cancellationToken);
        var passRate = totalInspections > 0 ? decimal.Round((decimal)passed / totalInspections * 100m, 1) : 0m;
        var openNcms = await db.Set<NonConformance>().AsNoTracking().CountAsync(ncm => ncm.Status != "closed", cancellationToken);
        var totalCapas = await db.Set<CapaAction>().AsNoTracking().CountAsync(cancellationToken);
        var closedCapas = await db.Set<CapaAction>().AsNoTracking().CountAsync(capa => capa.Status == "closed", cancellationToken);
        var closureRate = totalCapas > 0 ? decimal.Round((decimal)closedCapas / totalCapas * 100m, 1) : 0m;
        var paretoCounts = await db.Set<NonConformance>().AsNoTracking()
            .GroupBy(ncm => ncm.DefectCodeId)
            .Select(group => new { DefectCodeId = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var paretoDefects = await LoadDefectsAsync(paretoCounts.Select(count => count.DefectCodeId), cancellationToken);
        var pareto = BuildPareto(paretoCounts.Select(count => (count.DefectCodeId, count.Count)), paretoDefects);

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime);
        var firstDay = today.AddDays(-13);
        var since = new DateTimeOffset(firstDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var recentInspections = await db.Set<Inspection>().AsNoTracking()
            .Where(inspection => inspection.InspectedAt >= since)
            .Select(inspection => new { inspection.InspectedAt, inspection.Disposition })
            .ToListAsync(cancellationToken);
        var inspectionCounts = recentInspections
            .GroupBy(item => DateOnly.FromDateTime(item.InspectedAt.UtcDateTime))
            .ToDictionary(group => group.Key, group => (Total: group.Count(), Failed: group.Count(item => item.Disposition is "block" or "reject")));
        var recentNcms = await db.Set<NonConformance>().AsNoTracking()
            .Where(ncm => ncm.RaisedAt >= since)
            .Select(ncm => new { ncm.RaisedAt })
            .ToListAsync(cancellationToken);
        var ncmCounts = recentNcms
            .GroupBy(item => DateOnly.FromDateTime(item.RaisedAt.UtcDateTime))
            .ToDictionary(group => group.Key, group => group.Count());
        var trend = Enumerable.Range(0, 14)
            .Select(offset => firstDay.AddDays(offset))
            .Select(day => new QualityTrendRow(
                day,
                inspectionCounts.GetValueOrDefault(day).Total,
                inspectionCounts.GetValueOrDefault(day).Failed,
                ncmCounts.GetValueOrDefault(day)))
            .ToList();

        return new QualityAnalyticsResponse(
            totalInspections,
            passed,
            passRate,
            openNcms,
            totalCapas,
            closedCapas,
            closureRate,
            pareto,
            trend);
    }

    private static List<ParetoRow> BuildPareto(IEnumerable<(Guid? DefectCodeId, int Count)> counts, IReadOnlyDictionary<Guid, DefectCode> defects)
    {
        var groups = counts
            .GroupBy(item => item.DefectCodeId)
            .Select(group =>
            {
                var defectId = group.Key;
                var defect = defectId is { } id && defects.TryGetValue(id, out var found) ? found : null;
                return (Code: defect?.Code ?? "UNCLASSIFIED", Name: defect?.Name ?? "Unclassified", Count: group.Sum(item => item.Count));
            })
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Code, StringComparer.Ordinal)
            .ToList();
        var total = groups.Sum(item => item.Count);
        var cumulative = 0;
        var rows = new List<ParetoRow>(groups.Count);
        foreach (var item in groups)
        {
            cumulative += item.Count;
            var percent = total > 0 ? decimal.Round((decimal)item.Count / total * 100m, 1) : 0m;
            var cumulativePercent = total > 0 ? decimal.Round((decimal)cumulative / total * 100m, 1) : 0m;
            rows.Add(new ParetoRow(item.Code, item.Name, item.Count, percent, cumulativePercent));
        }

        return rows;
    }

    private async Task EnsureDefectCodeExistsAsync(Guid defectId, CancellationToken cancellationToken)
    {
        if (!await db.Set<DefectCode>().AnyAsync(code => code.Id == defectId, cancellationToken))
        {
            throw AppException.Validation("Defect code not found.");
        }
    }

    private async Task<Dictionary<Guid, DefectCode>> LoadDefectsAsync(IEnumerable<Guid?> defectIds, CancellationToken cancellationToken)
    {
        var ids = defectIds.Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        return ids.Count == 0
            ? new Dictionary<Guid, DefectCode>()
            : await db.Set<DefectCode>().AsNoTracking().Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id, cancellationToken);
    }

    private async Task<List<InspectionResponse>> MapInspectionsAsync(IReadOnlyList<Inspection> inspections, CancellationToken cancellationToken)
    {
        if (inspections.Count == 0)
        {
            return [];
        }

        var defects = await LoadDefectsAsync(inspections.Select(item => item.DefectCodeId), cancellationToken);
        return inspections.Select(inspection =>
        {
            DefectCode? defect = null;
            if (inspection.DefectCodeId is { } defectId)
            {
                defects.TryGetValue(defectId, out defect);
            }

            return new InspectionResponse(
                inspection.Id,
                inspection.InspectionNo,
                inspection.TemplateId,
                inspection.TemplateCode,
                inspection.UnitSerial,
                inspection.StageCode,
                inspection.Status,
                inspection.Disposition,
                inspection.DefectCodeId,
                defect?.Code,
                defect?.Name,
                inspection.NcmId,
                inspection.NcmNo,
                inspection.Notes,
                inspection.EvidenceName,
                inspection.InspectorId,
                inspection.InspectedAt,
                inspection.CreatedAt,
                inspection.Results
                    .OrderBy(result => result.CheckPoint)
                    .Select(result => new InspectionResultResponse(result.Id, result.CheckPoint, result.Result, result.MeasuredValue, result.Notes))
                    .ToList());
        }).ToList();
    }

    private async Task<List<NcmResponse>> MapNcmsAsync(IReadOnlyList<NonConformance> ncms, CancellationToken cancellationToken)
    {
        if (ncms.Count == 0)
        {
            return [];
        }

        var defects = await LoadDefectsAsync(ncms.Select(item => item.DefectCodeId), cancellationToken);
        return ncms.Select(ncm =>
        {
            DefectCode? defect = null;
            if (ncm.DefectCodeId is { } defectId)
            {
                defects.TryGetValue(defectId, out defect);
            }

            return new NcmResponse(
                ncm.Id,
                ncm.NcmNo,
                ncm.InspectionId,
                ncm.InspectionNo,
                ncm.UnitSerial,
                ncm.StageCode,
                ncm.DefectCodeId,
                defect?.Code,
                defect?.Name,
                ncm.Title,
                ncm.Description,
                ncm.RootCause,
                ncm.Status,
                ncm.Owner,
                ncm.RaisedAt,
                ncm.ClosedAt,
                ncm.Capas.OrderBy(capa => capa.CapaNo).Select(MapCapa).ToList());
        }).ToList();
    }

    private static DefectCodeResponse MapDefectCode(DefectCode code) =>
        new(code.Id, code.Code, code.Name, code.Category, code.Severity, code.IsActive);

    private static SamplingPlanResponse MapSamplingPlan(SamplingPlan plan) =>
        new(plan.Id, plan.Code, plan.Name, plan.LotSizeFrom, plan.LotSizeTo, plan.SampleSize, plan.AcceptNumber, plan.RejectNumber, plan.IsActive);

    private static InspectionTemplateResponse MapTemplate(InspectionTemplate template) =>
        new(
            template.Id,
            template.Code,
            template.Name,
            template.StageCode,
            template.Description,
            template.IsActive,
            template.Items.OrderBy(item => item.Sequence).Select(item => new InspectionTemplateItemResponse(item.Id, item.Sequence, item.CheckPoint, item.Required)).ToList());

    private static CapaActionResponse MapCapa(CapaAction capa) =>
        new(
            capa.Id,
            capa.CapaNo,
            capa.NcmId,
            capa.ActionType,
            capa.Description,
            capa.RootCause,
            capa.Owner,
            capa.DueDate,
            capa.Status,
            capa.CompletedAt,
            capa.ClosedAt,
            capa.EvidenceName,
            capa.ClosureNotes,
            capa.CreatedAt);
}
