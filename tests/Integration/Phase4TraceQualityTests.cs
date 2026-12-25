using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Santechture.Modules.Iam.Contracts;
using Santechture.Modules.Iam.Seeding;
using Santechture.Modules.Quality.Contracts;
using Santechture.Modules.Quality.Seeding;
using Santechture.Modules.Trace.Contracts;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class Phase4TraceQualityTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Trace_and_quality_flow_from_receipt_to_decommission()
    {
        await fixture.EnsureSeededAsync();
        var operatorUser = await TestApi.CreateUserAsync(
            fixture,
            [
                "trace.master.manage", "trace.receipt.post", "trace.label.print", "trace.unit.read", "trace.tower.read",
                "trace.scan.write", "trace.hold.release", "quality.master.manage", "quality.inspection.record",
                "quality.ncm.manage", "quality.analytics.read"
            ],
            fullName: "Phase4 Trace Operator");
        var approverUser = await TestApi.CreateUserAsync(fixture, ["trace.unit.read", "trace.override.request"], fullName: "Phase4 QA Approver");
        var viewer = await TestApi.CreateUserAsync(fixture, ["trace.unit.read"], fullName: "Phase4 Trace Viewer");
        var outsider = await TestApi.CreateUserAsync(fixture, ["procurement.vendor.read"], fullName: "Phase4 Outsider");
        var admin = await TestApi.CreateElevatedAdminAsync(fixture);
        try
        {
            var operatorToken = await TokenAsync(operatorUser);
            var approverToken = await TokenAsync(approverUser);
            var viewerToken = await TokenAsync(viewer);
            var outsiderToken = await TokenAsync(outsider);

            // Seeded masters: quality and trace
            var defectCodes = await GetOk<List<DefectCodeResponse>>("/api/v1/quality/defect-codes", operatorToken);
            defectCodes.Select(code => code.Code).Should().Contain(["DEF-SOLDER", "DEF-SCRATCH", "DEF-FW", "DEF-CONN"]);
            var plans = await GetOk<List<SamplingPlanResponse>>("/api/v1/quality/sampling-plans", operatorToken);
            plans.Should().HaveCount(3);
            var sampleSize = await GetOk<SampleSizeResponse>("/api/v1/quality/sampling-plans/sample-size?lotSize=120", operatorToken);
            sampleSize.PlanCode.Should().Be("SP-B");
            sampleSize.SampleSize.Should().Be(20);
            var templates = await GetOk<List<InspectionTemplateResponse>>("/api/v1/quality/templates", operatorToken);
            templates.Single(template => template.Code == "TPL-TEST").Items.Should().HaveCount(4);

            var routes = await GetOk<List<TraceRouteResponse>>("/api/v1/trace/routes", operatorToken);
            var route = routes.Single(item => item.Code == "equipment-integration");
            route.Stages.Select(stage => stage.Code).Should().ContainInOrder(
                ["RECEIVING", "KITTING", "DISPATCH", "INSTALL", "TESTING", "ACCEPTANCE", "HANDOVER", "DECOMMISSION"]);
            route.Stages.Single(stage => stage.Code == "TESTING").RequiresInspection.Should().BeTrue();
            var productRoutes = await GetOk<List<ProductRouteResponse>>("/api/v1/trace/product-routes", operatorToken);
            productRoutes.Select(link => link.ProductCode).Should().Contain(["ITM-2000", "ITM-3000", "ITM-7000"]);
            var patterns = await GetOk<List<SerialPatternResponse>>("/api/v1/trace/serial-patterns", operatorToken);
            patterns.Select(pattern => pattern.UnitType).Should().Contain(["device", "carton", "kit", "asset"]);
            var initialTower = await GetOk<ControlTowerResponse>("/api/v1/trace/control-tower", operatorToken);
            initialTower.Stages.Should().HaveCount(8);
            initialTower.Kpis.TotalUnits.Should().BeGreaterThanOrEqualTo(3);
            initialTower.Reconciliation.Should().OnlyContain(row => row.Variance == 0);

            // Receive supplier carton with declared/counted discrepancy
            var receipt = await PostOk<ReceiptResponse>("/api/v1/trace/receipts", operatorToken, new
            {
                productCode = "ITM-2000",
                declaredQuantity = 3,
                countedQuantity = 2,
                supplierName = "Northwind Telecom Supply",
                location = "Dock A"
            });
            receipt.CartonSerial.Should().MatchRegex(@"^CTN-\d{4}-\d{6}$");
            receipt.CartonPayload.Should().MatchRegex(@"^T1\|C\|\d{4}\|\d{6}\|[0-9A-Z]$");
            receipt.Children.Should().HaveCount(2);
            receipt.HasDiscrepancy.Should().BeTrue();
            receipt.ExceptionNo.Should().StartWith("TEX-");
            receipt.StageCode.Should().Be("RECEIVING");
            var device1 = receipt.Children[0];
            var device2 = receipt.Children[1];
            device1.Serial.Should().MatchRegex(@"^DV-\d{4}-\d{6}$");
            device1.SerialPayload.Should().MatchRegex(@"^T1\|D\|\d{4}\|\d{6}\|[0-9A-Z]$");
            device1.ParentSerial.Should().Be(receipt.CartonSerial);
            device1.ProductCode.Should().Be("ITM-2000");

            var openExceptions = await GetOk<List<TraceExceptionResponse>>("/api/v1/trace/exceptions?status=open", operatorToken);
            var discrepancy = openExceptions.Single(item => item.ExceptionNo == receipt.ExceptionNo);
            discrepancy.ExceptionType.Should().Be("quantity_mismatch");
            var resolved = await PostOk<TraceExceptionResponse>($"/api/v1/trace/exceptions/{discrepancy.Id}/resolve", operatorToken, new { resolutionNotes = "Supplier confirmed short shipment." });
            resolved.Status.Should().Be("resolved");

            // Serial labels with reprint guard
            var labels = await PostOk<List<LabelResponse>>("/api/v1/trace/labels", operatorToken, new { serials = new[] { device1.Serial } });
            labels.Should().ContainSingle();
            labels[0].PrintCount.Should().Be(1);
            labels[0].IsReprint.Should().BeFalse();
            labels[0].QrText.Should().Be(device1.SerialPayload);
            var reprintWithoutReason = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/labels", operatorToken, new { serials = new[] { device1.Serial } });
            reprintWithoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var reprint = await PostOk<List<LabelResponse>>("/api/v1/trace/labels", operatorToken, new { serials = new[] { device1.Serial }, reason = "Label damaged" });
            reprint[0].PrintCount.Should().Be(2);
            reprint[0].IsReprint.Should().BeTrue();

            // Device API key scan guard rails
            var noKeyScan = await SendScanAsync(new { serial = device1.Serial, stageCode = "RECEIVING", scanType = "out" }, idempotencyKey: Key(), apiKey: null, bearer: null);
            noKeyScan.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            ProblemCode(await TestApi.ReadProblemAsync(noKeyScan)).Should().Be(ErrorCodes.ApiKeyInvalid);

            var outsiderScan = await SendScanAsync(new { serial = device1.Serial, stageCode = "RECEIVING", scanType = "out" }, Key(), bearer: viewerToken);
            outsiderScan.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            ProblemCode(await TestApi.ReadProblemAsync(outsiderScan)).Should().Be(ErrorCodes.Forbidden);

            var wrongScope = await PostOk<CreateApiKeyResponse>("/api/v1/api-keys", admin.AccessToken, new { name = "Phase4 wrong scope key", scopes = new[] { "mes.postback" } });
            var wrongScopeScan = await SendScanAsync(new { serial = device1.Serial, stageCode = "RECEIVING", scanType = "out" }, Key(), apiKey: wrongScope.RawKey);
            wrongScopeScan.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            ProblemCode(await TestApi.ReadProblemAsync(wrongScopeScan)).Should().Be(ErrorCodes.ApiKeyInvalid);

            var unknownScan = await SendScanAsync(new { serial = "DV-2099-999999", stageCode = "RECEIVING", scanType = "in" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            unknownScan.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            ProblemCode(await TestApi.ReadProblemAsync(unknownScan)).Should().Be(ErrorCodes.TraceUnknownUnit);

            var invalidStageScan = await SendScanAsync(new { serial = device2.Serial, stageCode = "NOWHERE", scanType = "in" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            invalidStageScan.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            ProblemCode(await TestApi.ReadProblemAsync(invalidStageScan)).Should().Be(ErrorCodes.TraceInvalidStage);

            var outOfSequenceScan = await SendScanAsync(new { serial = device2.Serial, stageCode = "INSTALL", scanType = "in" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            outOfSequenceScan.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            ProblemCode(await TestApi.ReadProblemAsync(outOfSequenceScan)).Should().Be(ErrorCodes.TraceOutOfSequence);

            // Duplicate scan guard with original event details
            var outKey = Key();
            var firstOut = await SendScanAsync(new { serial = device1.Serial, stageCode = "RECEIVING", scanType = "out", deviceId = "sim-01" }, outKey, apiKey: IamSeedContributor.DemoDeviceApiKey);
            var firstOutBody = await ReadOkContent<ScanResponse>(firstOut);
            firstOutBody.StageCode.Should().Be("RECEIVING");
            firstOutBody.NextStageCode.Should().Be("DISPATCH");
            firstOutBody.UnitStatus.Should().Be("active");
            firstOutBody.EventStatus.Should().Be("ok");

            var duplicateScan = await SendScanAsync(new { serial = device1.Serial, stageCode = "RECEIVING", scanType = "out", deviceId = "sim-01" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            duplicateScan.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var duplicateProblem = await TestApi.ReadProblemAsync(duplicateScan);
            ProblemCode(duplicateProblem).Should().Be(ErrorCodes.TraceDuplicateScan);
            duplicateProblem.GetProperty("originalEventId").GetInt64().Should().Be(firstOutBody.EventId);
            duplicateProblem.GetProperty("originalOccurredAt").GetDateTimeOffset().Should().BeCloseTo(firstOutBody.OccurredAt, TimeSpan.FromSeconds(1));
            duplicateProblem.GetProperty("unitSerial").GetString().Should().Be(device1.Serial);
            duplicateProblem.GetProperty("stageCode").GetString().Should().Be("RECEIVING");
            // API-key clients are identified by their authenticated key identity; the payload DeviceId must be ignored.
            duplicateProblem.GetProperty("deviceId").GetString().Should().Be("apikey:MES & Sensor Gateway (demo)");
            duplicateProblem.GetProperty("exceptionNo").GetString().Should().StartWith("TEX-");
            var keyReuse = await SendScanAsync(new { serial = device1.Serial, stageCode = "KITTING", scanType = "out" }, outKey, apiKey: IamSeedContributor.DemoDeviceApiKey);
            keyReuse.StatusCode.Should().Be(HttpStatusCode.Conflict);
            ProblemCode(await TestApi.ReadProblemAsync(keyReuse)).Should().Be(ErrorCodes.TraceDuplicateScan);

            var unitAfterOut = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{device1.Serial}", operatorToken);
            unitAfterOut.Unit.StageCode.Should().Be("KITTING");
            unitAfterOut.Unit.LabelPrintCount.Should().Be(2);
            unitAfterOut.Ancestors.Select(item => item.Serial).Should().Contain(receipt.CartonSerial);
            unitAfterOut.Events.Select(item => item.ScanType).Should().Contain(["in", "out"]);

            // Hold blocks movement until released
            var hold = await PostOk<HoldResponse>("/api/v1/trace/holds", operatorToken, new
            {
                unitSerial = device2.Serial,
                stageCode = "RECEIVING",
                holdType = "documentation",
                reason = "Test certificate missing"
            });
            hold.Status.Should().Be("active");
            var blockedByHold = await SendScanAsync(new { serial = device2.Serial, stageCode = "RECEIVING", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            blockedByHold.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            var holdProblem = await TestApi.ReadProblemAsync(blockedByHold);
            ProblemCode(holdProblem).Should().Be(ErrorCodes.HoldActive);
            holdProblem.GetProperty("holdId").GetGuid().Should().Be(hold.Id);
            holdProblem.GetProperty("holdType").GetString().Should().Be("documentation");
            var releasedHold = await PostOk<HoldResponse>($"/api/v1/trace/holds/{hold.Id}/release", operatorToken, new { releaseReason = "Certificate received" });
            releasedHold.Status.Should().Be("released");

            // Advance device1 to TESTING and hit the QC gate
            await AdvanceOutAsync(device1.Serial, "KITTING");
            await AdvanceOutAsync(device1.Serial, "DISPATCH");
            await AdvanceOutAsync(device1.Serial, "INSTALL");
            var blockedByQc = await SendScanAsync(new { serial = device1.Serial, stageCode = "TESTING", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            blockedByQc.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            var qcProblem = await TestApi.ReadProblemAsync(blockedByQc);
            ProblemCode(qcProblem).Should().Be(ErrorCodes.QcGateBlocked);
            qcProblem.GetProperty("stageCode").GetString().Should().Be("TESTING");

            var inspection = await PostOk<InspectionResponse>("/api/v1/quality/inspections", operatorToken, new
            {
                unitSerial = device1.Serial,
                stageCode = "TESTING",
                templateId = QualitySeedContributor.TemplateTestingId,
                notes = "All functional checks passed",
                results = new object[]
                {
                    new { checkPoint = "Visual inspection", result = "pass" },
                    new { checkPoint = "Power-on self-test", result = "pass", measuredValue = "OK" },
                    new { checkPoint = "RF / VSWR check", result = "pass", measuredValue = "1.21:1" },
                    new { checkPoint = "Firmware version verified", result = "pass", measuredValue = "v4.2.1" }
                }
            });
            inspection.InspectionNo.Should().StartWith("QCI-");
            inspection.TemplateCode.Should().Be("TPL-TEST");
            inspection.Results.Should().HaveCount(4);
            inspection.Disposition.Should().BeNull();
            var stillBlocked = await SendScanAsync(new { serial = device1.Serial, stageCode = "TESTING", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            stillBlocked.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            ProblemCode(await TestApi.ReadProblemAsync(stillBlocked)).Should().Be(ErrorCodes.QcGateBlocked);

            var accepted = await PostOk<InspectionResponse>($"/api/v1/quality/inspections/{inspection.Id}/disposition", operatorToken, new { disposition = "accept", notes = "Accepted for acceptance testing" });
            accepted.Disposition.Should().Be("accept");
            accepted.NcmId.Should().BeNull();
            var secondDisposition = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/quality/inspections/{inspection.Id}/disposition", operatorToken, new { disposition = "reject" });
            secondDisposition.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var passedGate = await SendScanAsync(new { serial = device1.Serial, stageCode = "TESTING", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            var passedGateBody = await ReadOkContent<ScanResponse>(passedGate);
            passedGateBody.AssetTag.Should().MatchRegex(@"^AST-\d{4}-\d{6}$");
            var device1Detail = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{device1.Serial}", operatorToken);
            device1Detail.Unit.StageCode.Should().Be("ACCEPTANCE");
            device1Detail.Unit.AssetTag.Should().Be(passedGateBody.AssetTag);
            device1Detail.AssetSerialRange.Should().NotBeNull();
            device1Detail.AssetSerialRange!.FromSerial.Should().NotBeNullOrEmpty();

            // Failed inspection, auto NCM, CAPA lifecycle, Pareto and analytics
            await SendScanOkAsync(new { serial = device2.Serial, stageCode = "RECEIVING", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            await AdvanceOutAsync(device2.Serial, "KITTING");
            await AdvanceOutAsync(device2.Serial, "DISPATCH");
            await AdvanceOutAsync(device2.Serial, "INSTALL");
            var failedInspection = await PostOk<InspectionResponse>("/api/v1/quality/inspections", operatorToken, new
            {
                unitSerial = device2.Serial,
                stageCode = "TESTING",
                templateId = QualitySeedContributor.TemplateTestingId,
                defectCodeId = QualitySeedContributor.DefectFirmwareId,
                notes = "Firmware mismatch on boot",
                results = new object[]
                {
                    new { checkPoint = "Visual inspection", result = "pass" },
                    new { checkPoint = "Power-on self-test", result = "fail", measuredValue = "Boot loop" }
                }
            });
            var blockedInspection = await PostOk<InspectionResponse>($"/api/v1/quality/inspections/{failedInspection.Id}/disposition", operatorToken, new
            {
                disposition = "block",
                notes = "Unit blocked pending rework",
                defectCodeId = QualitySeedContributor.DefectFirmwareId
            });
            blockedInspection.NcmNo.Should().StartWith("NCM-");
            blockedInspection.NcmId.Should().NotBeNull();
            var ncms = await GetOk<List<NcmResponse>>("/api/v1/quality/ncm", operatorToken);
            var ncm = ncms.Single(item => item.NcmNo == blockedInspection.NcmNo);
            ncm.Status.Should().Be("open");
            ncm.UnitSerial.Should().Be(device2.Serial);
            ncm.DefectCode.Should().Be("DEF-FW");

            var withCapa = await PostOk<NcmResponse>($"/api/v1/quality/ncm/{ncm.Id}/capa", operatorToken, new
            {
                actionType = "corrective",
                description = "Re-flash firmware and verify checksum",
                rootCause = "Wrong firmware image used at testing",
                owner = "Quality Engineering",
                dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7))
            });
            withCapa.Capas.Should().ContainSingle();
            var capa = withCapa.Capas[0];
            capa.CapaNo.Should().StartWith("CAPA-");
            capa.Status.Should().Be("open");
            var closeWithoutEvidence = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/quality/capa/{capa.Id}/close", operatorToken, new { evidenceName = "", closureNotes = "" });
            closeWithoutEvidence.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var closedNcm = await PostOk<NcmResponse>($"/api/v1/quality/capa/{capa.Id}/close", operatorToken, new { evidenceName = "reflash-log.txt", closureNotes = "Verified boot and checksum" });
            closedNcm.Status.Should().Be("closed");
            closedNcm.Capas.Single().Status.Should().Be("closed");

            var pareto = await GetOk<QualityParetoResponse>("/api/v1/quality/pareto", operatorToken);
            pareto.Total.Should().BeGreaterThanOrEqualTo(1);
            var firmwareRow = pareto.Rows.Single(row => row.DefectCode == "DEF-FW");
            firmwareRow.Count.Should().BeGreaterThanOrEqualTo(1);
            pareto.Rows[^1].CumulativePercent.Should().Be(100m);
            var analytics = await GetOk<QualityAnalyticsResponse>("/api/v1/quality/analytics", operatorToken);
            analytics.InspectionsTotal.Should().BeGreaterThanOrEqualTo(2);
            analytics.InspectionsPassed.Should().BeGreaterThanOrEqualTo(1);
            analytics.PassRatePercent.Should().BeInRange(0m, 100m);
            analytics.CapasTotal.Should().BeGreaterThanOrEqualTo(1);
            analytics.CapasClosed.Should().BeGreaterThanOrEqualTo(1);
            analytics.Pareto.Should().Contain(row => row.DefectCode == "DEF-FW");
            analytics.Trend.Should().HaveCount(14);

            // Override: permission, step-up MFA, second approver, override and rescan outcomes
            var operatorOverride = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/overrides", operatorToken, new
            {
                unitSerial = device2.Serial,
                stageCode = "TESTING",
                scanType = "out",
                reason = "Rework completed offline",
                secondApproverEmail = approverUser.Email
            });
            operatorOverride.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var overrideBody = new
            {
                unitSerial = device2.Serial,
                stageCode = "TESTING",
                scanType = "out",
                reason = "Rework completed offline with QA witness",
                secondApproverEmail = approverUser.Email
            };
            var noStepUp = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/overrides", admin.AccessToken, overrideBody);
            noStepUp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var noStepUpProblem = await TestApi.ReadProblemAsync(noStepUp);
            ProblemCode(noStepUpProblem).Should().Be(ErrorCodes.MfaRequired);
            noStepUpProblem.GetProperty("stepUpRequired").GetBoolean().Should().BeTrue();

            var selfApproval = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/overrides", admin.AccessToken, new
            {
                unitSerial = device2.Serial,
                stageCode = "TESTING",
                scanType = "out",
                reason = "Self approval attempt",
                secondApproverEmail = admin.User.Email
            }, mfaToken: admin.StepUpToken);
            selfApproval.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var pendingOverride = await PostOk<OverrideResponse>("/api/v1/trace/overrides", admin.AccessToken, overrideBody, mfaToken: admin.StepUpToken);
            pendingOverride.Outcome.Should().Be("pending");
            pendingOverride.StageCode.Should().Be("TESTING");
            pendingOverride.Scan.Should().BeNull();
            pendingOverride.SecondApproverEmail.Should().Be(approverUser.Email.ToLowerInvariant());
            var device2Pending = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{device2.Serial}", operatorToken);
            device2Pending.Unit.StageCode.Should().Be("TESTING");
            device2Pending.Events.Should().NotContain(item => item.OverrideId == pendingOverride.Id);

            var selfApprover = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/trace/overrides/{pendingOverride.Id}/approve", admin.AccessToken);
            selfApprover.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            ProblemCode(await TestApi.ReadProblemAsync(selfApprover)).Should().Be(ErrorCodes.DutyConflict);
            var unauthorizedApprover = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/trace/overrides/{pendingOverride.Id}/approve", viewerToken);
            unauthorizedApprover.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var overridden = await PostOk<OverrideResponse>($"/api/v1/trace/overrides/{pendingOverride.Id}/approve", approverToken);
            overridden.Outcome.Should().Be("override");
            overridden.StageCode.Should().Be("TESTING");
            overridden.Scan.Should().NotBeNull();
            overridden.Scan!.EventStatus.Should().Be("override");
            overridden.Scan.UnitStatus.Should().Be("active");
            overridden.Scan.AssetTag.Should().MatchRegex(@"^AST-\d{4}-\d{6}$");
            overridden.SecondApproverEmail.Should().Be(approverUser.Email.ToLowerInvariant());
            var doubleApprove = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/trace/overrides/{pendingOverride.Id}/approve", approverToken);
            doubleApprove.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var device2AfterOverride = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{device2.Serial}", operatorToken);
            device2AfterOverride.Unit.StageCode.Should().Be("ACCEPTANCE");
            device2AfterOverride.Unit.AssetTag.Should().Be(overridden.Scan.AssetTag);
            device2AfterOverride.Events.Should().Contain(item => item.ScanType == "out" && item.Status == "override" && item.OverrideReason == overrideBody.reason && item.OverrideId == overridden.Id);

            var rescanPending = await PostOk<OverrideResponse>("/api/v1/trace/overrides", admin.AccessToken, overrideBody, mfaToken: admin.StepUpToken);
            rescanPending.Outcome.Should().Be("pending");
            rescanPending.Scan.Should().BeNull();
            var rescan = await PostOk<OverrideResponse>($"/api/v1/trace/overrides/{rescanPending.Id}/approve", approverToken);
            rescan.Outcome.Should().Be("rescan");
            rescan.Scan.Should().NotBeNull();
            rescan.Scan!.EventStatus.Should().Be("rescan");

            // Packing, cascade movement, duplicate consume guard, unpack
            var kit = await PostOk<TraceUnitSummary>("/api/v1/trace/units", operatorToken, new { unitType = "kit", productCode = "ITM-7000" });
            kit.Serial.Should().MatchRegex(@"^KIT-\d{4}-\d{6}$");
            kit.StageCode.Should().Be("RECEIVING");
            var secondReceipt = await PostOk<ReceiptResponse>("/api/v1/trace/receipts", operatorToken, new
            {
                productCode = "ITM-2000",
                declaredQuantity = 2,
                countedQuantity = 2,
                supplierName = "Northwind Telecom Supply"
            });
            secondReceipt.HasDiscrepancy.Should().BeFalse();
            var childA = secondReceipt.Children[0];
            var childB = secondReceipt.Children[1];

            var pack = await SendScanAsync(new { serial = kit.Serial, stageCode = "RECEIVING", scanType = "pack", childSerials = new[] { childA.Serial, childB.Serial } }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            var packBody = await ReadOkContent<ScanResponse>(pack);
            packBody.UnitStatus.Should().Be("packed");
            packBody.AffectedUnits.Should().Be(2);
            var kitDetail = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{kit.Serial}", operatorToken);
            kitDetail.Children.Should().HaveCount(2);
            kitDetail.Children.Should().OnlyContain(child => child.Status == "consumed");
            var childDetail = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{childA.Serial}", operatorToken);
            childDetail.Unit.Status.Should().Be("consumed");
            childDetail.Ancestors.Select(item => item.Serial).Should().Contain(kit.Serial);

            var secondKit = await PostOk<TraceUnitSummary>("/api/v1/trace/units", operatorToken, new { unitType = "kit", productCode = "ITM-7000" });
            var duplicateConsume = await SendScanAsync(new { serial = secondKit.Serial, stageCode = "RECEIVING", scanType = "pack", childSerials = new[] { childA.Serial } }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            duplicateConsume.StatusCode.Should().Be(HttpStatusCode.Conflict);
            var duplicateConsumeProblem = await TestApi.ReadProblemAsync(duplicateConsume);
            ProblemCode(duplicateConsumeProblem).Should().Be(ErrorCodes.TraceDuplicateScan);
            duplicateConsumeProblem.GetProperty("scanType").GetString().Should().Be("consume");

            var movedKit = await SendScanAsync(new { serial = kit.Serial, stageCode = "RECEIVING", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            var movedKitBody = await ReadOkContent<ScanResponse>(movedKit);
            movedKitBody.AffectedUnits.Should().Be(3);
            var childAfterCascade = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{childA.Serial}", operatorToken);
            childAfterCascade.Unit.StageCode.Should().Be("KITTING");
            var unpack = await SendScanAsync(new { serial = kit.Serial, stageCode = "KITTING", scanType = "unpack" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            var unpackBody = await ReadOkContent<ScanResponse>(unpack);
            unpackBody.UnitStatus.Should().Be("active");
            unpackBody.AffectedUnits.Should().Be(2);
            var childAfterUnpack = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{childA.Serial}", operatorToken);
            childAfterUnpack.Unit.Status.Should().Be("active");
            childAfterUnpack.Unit.ParentSerial.Should().BeNull();

            // Standalone consume via JWT operator and duplicate consume rejection
            var consumeUnit = await PostOk<TraceUnitSummary>("/api/v1/trace/units", operatorToken, new { unitType = "device", productCode = "ITM-2000" });
            var consumeEvent = await SendScanAsync(new { serial = consumeUnit.Serial, stageCode = "RECEIVING", scanType = "consume" }, Key(), bearer: operatorToken);
            var consumeBody = await ReadOkContent<ScanResponse>(consumeEvent);
            consumeBody.UnitStatus.Should().Be("consumed");
            var duplicateDirectConsume = await SendScanAsync(new { serial = consumeUnit.Serial, stageCode = "RECEIVING", scanType = "consume" }, Key(), bearer: operatorToken);
            duplicateDirectConsume.StatusCode.Should().Be(HttpStatusCode.Conflict);
            ProblemCode(await TestApi.ReadProblemAsync(duplicateDirectConsume)).Should().Be(ErrorCodes.TraceDuplicateScan);

            // Batch scans with per-item results
            var batchDevice = await PostOk<TraceUnitSummary>("/api/v1/trace/units", operatorToken, new { unitType = "device", productCode = "ITM-2000" });
            var batchResponse = await SendBatchAsync(new
            {
                items = new object[]
                {
                    new { serial = batchDevice.Serial, stageCode = "RECEIVING", scanType = "out" },
                    new { serial = "DV-2099-999999", stageCode = "RECEIVING", scanType = "in" }
                }
            }, $"batch-{Key()}");
            var batchBody = await ReadOkContent<BatchScanResponse>(batchResponse);
            batchBody.Total.Should().Be(2);
            batchBody.Succeeded.Should().Be(1);
            batchBody.Failed.Should().Be(1);
            batchBody.Results[0].Success.Should().BeTrue();
            batchBody.Results[1].ErrorCode.Should().Be(ErrorCodes.TraceUnknownUnit);

            // Decommission: QC confirmation required, governed record, closed unit rejects scans
            var noQcUnit = await PostOk<TraceUnitSummary>("/api/v1/trace/units", operatorToken, new { unitType = "device", productCode = "ITM-2000" });
            var missingQcDecommission = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/decommission-records", admin.AccessToken, new
            {
                unitSerial = noQcUnit.Serial,
                witnessName = "Site Supervisor",
                approverEmail = approverUser.Email,
                reason = "End of life",
                disposition = "scrap"
            });
            missingQcDecommission.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            ProblemCode(await TestApi.ReadProblemAsync(missingQcDecommission)).Should().Be(ErrorCodes.QcConfirmationRequired);

            var operatorDecommission = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/decommission-records", operatorToken, new
            {
                unitSerial = device2.Serial,
                witnessName = "Site Supervisor",
                approverEmail = approverUser.Email,
                reason = "End of life at site",
                disposition = "scrap"
            });
            operatorDecommission.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var decommissioned = await PostOk<DecommissionRecordResponse>("/api/v1/trace/decommission-records", admin.AccessToken, new
            {
                unitSerial = device2.Serial,
                witnessName = "Site Supervisor",
                approverEmail = approverUser.Email,
                reason = "End of life at site",
                disposition = "scrap",
                notes = "Recovered for parts"
            });
            decommissioned.FinalStageCode.Should().Be("DECOMMISSION");
            decommissioned.Disposition.Should().Be("scrap");
            var records = await GetOk<List<DecommissionRecordResponse>>("/api/v1/trace/decommission-records", approverToken);
            records.Should().Contain(record => record.Id == decommissioned.Id && record.UnitSerial == device2.Serial);
            var device2Closed = await GetOk<TraceUnitDetailResponse>($"/api/v1/trace/units/{device2.Serial}", operatorToken);
            device2Closed.Unit.Status.Should().Be("decommissioned");
            device2Closed.Unit.StageCode.Should().Be("DECOMMISSION");
            var closedUnitScan = await SendScanAsync(new { serial = device2.Serial, stageCode = "DECOMMISSION", scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
            closedUnitScan.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            ProblemCode(await TestApi.ReadProblemAsync(closedUnitScan)).Should().Be(ErrorCodes.TraceUnitClosed);

            // Control tower and reconciliation invariants
            var tower = await GetOk<ControlTowerResponse>("/api/v1/trace/control-tower", operatorToken);
            tower.Stages.Should().HaveCount(8);
            tower.Reconciliation.Should().OnlyContain(row => row.Variance == 0);
            tower.Kpis.DuplicateRejections.Should().BeGreaterThanOrEqualTo(2);
            tower.Kpis.OpenExceptions.Should().BeGreaterThan(0);
            tower.LiveFeed.Should().NotBeEmpty();
            var reconciliation = await GetOk<ReconciliationResponse>("/api/v1/trace/reconciliation", operatorToken);
            reconciliation.Rows.Should().HaveCount(8);
            reconciliation.Rows.Should().OnlyContain(row => row.Variance == 0);

            // Quality master creation and RBAC
            var createdDefect = await PostOk<DefectCodeResponse>("/api/v1/quality/defect-codes", operatorToken, new
            {
                code = $"DEF-T{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
                name = "Test cosmetic blemish",
                category = "cosmetic",
                severity = "minor"
            });
            createdDefect.Severity.Should().Be("minor");

            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/trace/units", viewerToken)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/trace/control-tower", viewerToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/trace/labels", viewerToken, new { serials = new[] { device1.Serial } })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/quality/defect-codes", outsiderToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/trace/control-tower", outsiderToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, operatorUser);
            await TestApi.CleanupUserAsync(fixture, approverUser);
            await TestApi.CleanupUserAsync(fixture, viewer);
            await TestApi.CleanupUserAsync(fixture, outsider);
            await TestApi.CleanupUserAsync(fixture, admin.User);
        }
    }

    private async Task<string> TokenAsync(TestUser user) =>
        (await TestApi.LoginAsync(fixture, user.Email)).AccessToken;

    private static string Key() => Guid.NewGuid().ToString("N");

    private static string? ProblemCode(JsonElement problem) =>
        problem.TryGetProperty("code", out var code) ? code.GetString() : null;

    private async Task<T> ReadOkContent<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<T>(body, JsonOptions)!;
    }

    private async Task<T> GetOk<T>(string url, string accessToken) =>
        await ReadOkContent<T>(await TestApi.SendAsync(fixture, HttpMethod.Get, url, accessToken));

    private async Task<T> PostOk<T>(string url, string accessToken, object? body = null, string? mfaToken = null) =>
        await ReadOkContent<T>(await TestApi.SendAsync(fixture, HttpMethod.Post, url, accessToken, body, mfaToken));

    private async Task<HttpResponseMessage> SendScanAsync(object body, string idempotencyKey, string? apiKey = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/trace/scans");
        if (apiKey is not null)
        {
            request.Headers.Add("X-Api-Key", apiKey);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        request.Headers.Add("Idempotency-Key", idempotencyKey);
        request.Content = JsonContent.Create(body);
        return await fixture.Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> SendBatchAsync(object body, string idempotencyKey)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/trace/scans/batch");
        request.Headers.Add("X-Api-Key", IamSeedContributor.DemoDeviceApiKey);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        request.Content = JsonContent.Create(body);
        return await fixture.Client.SendAsync(request);
    }

    private async Task SendScanOkAsync(object body, string idempotencyKey, string? apiKey = null, string? bearer = null)
    {
        var response = await SendScanAsync(body, idempotencyKey, apiKey, bearer);
        var payload = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, payload);
    }

    private Task AdvanceOutAsync(string serial, string stageCode) =>
        SendScanOkAsync(new { serial, stageCode, scanType = "out" }, Key(), apiKey: IamSeedContributor.DemoDeviceApiKey);
}
