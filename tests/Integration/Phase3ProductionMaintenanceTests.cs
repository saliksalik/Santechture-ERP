using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Santechture.Modules.Iam.Seeding;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Maintenance.Contracts;
using Santechture.Modules.Maintenance.Seeding;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Production.Contracts;
using Santechture.Modules.Production.Seeding;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class Phase3ProductionMaintenanceTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Guid CentralStoreId = Guid.Parse("62000000-0000-0000-0000-000000000001");
    private static readonly Guid CentralBinA1Id = Guid.Parse("63000000-0000-0000-0000-000000000001");

    [Fact]
    public async Task Production_costing_orders_mes_and_maintenance_cbm_flow()
    {
        await fixture.EnsureSeededAsync();
        var planner = await TestApi.CreateUserAsync(
            fixture,
            ["production.bom.manage", "production.order.read", "production.order.manage", "inventory.stock.read", "finance.gl.read", "procurement.pr.create"],
            fullName: "Phase3 Production Planner");
        var technician = await TestApi.CreateUserAsync(
            fixture,
            ["maintenance.asset.manage", "maintenance.workorder.read", "maintenance.workorder.manage", "inventory.stock.read"],
            fullName: "Phase3 Maintenance Tech");
        var viewer = await TestApi.CreateUserAsync(
            fixture,
            ["production.order.read", "maintenance.workorder.read"],
            fullName: "Phase3 Read Only");
        var outsider = await TestApi.CreateUserAsync(
            fixture,
            ["procurement.vendor.read"],
            fullName: "Phase3 Outsider");
        try
        {
            var plannerToken = await TokenAsync(planner);
            var technicianToken = await TokenAsync(technician);
            var viewerToken = await TokenAsync(viewer);
            var outsiderToken = await TokenAsync(outsider);

            // Work centres, BOM list and cost roll-up
            var centres = await GetOk<List<WorkCentreResponse>>("/api/v1/production/work-centres", plannerToken);
            centres.Select(centre => centre.Code).Should().Contain(["WC-ASSY", "WC-TEST", "WC-SITE"]);

            var rollup = await PostOk<CostRollupResponse>($"/api/v1/production/boms/{ProductionSeedContributor.SiteKitBomId}/roll-up", plannerToken);
            rollup.BomCode.Should().Be("BOM-FG");
            rollup.MaterialCost.Should().Be(896.0088m);
            rollup.LabourCost.Should().Be(67.5m);
            rollup.OverheadCost.Should().Be(25m);
            rollup.TotalCost.Should().Be(988.5088m);
            rollup.Lines.Should().Contain(line => line.ItemCode == "ITM-8000" && line.FromSubAssembly && line.UnitCost == 83.44m);
            rollup.Operations.Should().HaveCount(2);

            var boms = await GetOk<List<BomResponse>>("/api/v1/production/boms", plannerToken);
            boms.Single(bom => bom.Code == "BOM-FG").Route.Should().Be("cell-site-build");
            boms.Single(bom => bom.Code == "BOM-SUB").Lines.Should().HaveCount(2);

            // BOM editor create + roll-up
            var testBomCode = $"BOM-T{Guid.NewGuid():N}"[..14].ToUpperInvariant();
            var createdBom = await PostOk<BomResponse>("/api/v1/production/boms", plannerToken, new
            {
                code = testBomCode,
                name = "Test spare kit BOM",
                productItemId = MaintenanceSeedContributor.SpareFanItemId,
                route = "equipment-integration",
                projectType = "equipment-integration",
                scrapPercent = 0m,
                lines = new[] { new { itemId = ProductionSeedContributor.BracketPlateItemId, quantity = 2m } },
                operations = new[] { new { sequence = 0, name = "Inspect plate", workCentreId = ProductionSeedContributor.WorkCentreAssemblyId, standardMinutes = 15m } }
            });
            createdBom.StandardMaterialCost.Should().Be(90m);
            createdBom.StandardLabourCost.Should().Be(10m);
            createdBom.StandardOverheadCost.Should().Be(3.75m);
            createdBom.StandardTotalCost.Should().Be(103.75m);

            // MRP-lite explodes multi-level BOM and one-click draft PR
            var mrp = await GetOk<MrpResponse>($"/api/v1/production/mrp?bomId={ProductionSeedContributor.SiteKitBomId}&quantity=60&horizonDays=30", plannerToken);
            mrp.Lines.Should().NotContain(line => line.ItemCode == "ITM-8000");
            var bracketPlate = mrp.Lines.Single(line => line.ItemCode == "ITM-8001");
            bracketPlate.RequiredQuantity.Should().BeGreaterThan(60m);
            mrp.Lines.Should().Contain(line => line.ItemCode == "ITM-2000");
            mrp.Lines.Should().Contain(line => line.ItemCode == "ITM-8002");
            mrp.Lines.All(line => line.ShortageQuantity == Math.Max(0m, line.RequiredQuantity - line.OnHandQuantity - line.OpenPoQuantity)).Should().BeTrue();
            mrp.EstimatedShortageCost.Should().BeGreaterThan(0m);

            var draftPr = await PostOk<PurchaseRequestResponse>("/api/v1/production/mrp/draft-pr", plannerToken, new
            {
                bomId = ProductionSeedContributor.SiteKitBomId,
                quantity = 60m,
                costCentre = "CC-OPS",
                accountCode = "6100"
            });
            draftPr.Status.Should().Be("draft");
            draftPr.PrNo.Should().MatchRegex(@"^PR-\d{4}-\d{6}$");
            draftPr.Title.Should().Contain("MRP draft");
            draftPr.Lines.Count.Should().Be(mrp.Lines.Count(line => line.ShortageQuantity > 0));

            // Production order lifecycle
            var order = await PostOk<ProductionOrderResponse>("/api/v1/production/orders", plannerToken, new
            {
                bomId = ProductionSeedContributor.SiteKitBomId,
                quantityPlanned = 2m,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                costCentre = "CC-OPS",
                dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)),
                notes = "Phase 3 production order"
            });
            order.OrderNo.Should().MatchRegex(@"^PRO-\d{4}-\d{6}$");
            order.Status.Should().Be("planned");
            order.StandardTotalCost.Should().Be(988.5088m);
            order.Operations.Should().HaveCount(2);
            order.Materials.Should().HaveCount(4);
            var bracketKitMaterial = order.Materials.Single(material => material.ItemCode == "ITM-8000");
            bracketKitMaterial.QuantityPerUnit.Should().Be(1.02m);
            bracketKitMaterial.RequiredQuantity.Should().Be(2.04m);

            var earlyReceive = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/production/orders/{order.Id}/receive", plannerToken, new { goodQuantity = 1m, scrapQuantity = 0m });
            earlyReceive.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var released = await PostOk<ProductionOrderResponse>($"/api/v1/production/orders/{order.Id}/release", plannerToken);
            released.Status.Should().Be("released");

            var receiveBeforeMaterials = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/production/orders/{order.Id}/receive", plannerToken, new { goodQuantity = 2m, scrapQuantity = 0m });
            receiveBeforeMaterials.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(receiveBeforeMaterials)).GetProperty("detail").GetString().Should().Contain("Issue all required materials");

            var issued = await PostOk<ProductionOrderResponse>($"/api/v1/production/orders/{order.Id}/issue-materials", plannerToken);
            issued.Status.Should().Be("in_progress");
            issued.Materials.All(material => material.IssuedQuantity == material.RequiredQuantity).Should().BeTrue();
            issued.ActualMaterialCost.Should().BeGreaterThan(0m);
            var issueAgain = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/production/orders/{order.Id}/issue-materials", plannerToken);
            issueAgain.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var journals = await GetOk<List<Santechture.Modules.Finance.Contracts.JournalResponse>>($"/api/v1/finance/journals?sourceType=production_issue&take=20", plannerToken);
            journals.Should().Contain(journal => journal.SourceNo == order.OrderNo && journal.Lines.Any(line => line.AccountCode == "1410" && line.Debit > 0));

            var firstOperation = issued.Operations.OrderBy(operation => operation.Sequence).First();
            var afterFirstConfirm = await PostOk<ProductionOrderResponse>(
                $"/api/v1/production/orders/{order.Id}/operations/{firstOperation.Id}/confirm",
                plannerToken,
                new { actualMinutes = 66m });
            var confirmedFirst = afterFirstConfirm.Operations.Single(operation => operation.Id == firstOperation.Id);
            confirmedFirst.Status.Should().Be("done");
            confirmedFirst.LabourCost.Should().Be(44m);
            confirmedFirst.OverheadCost.Should().Be(16.5m);
            var duplicateConfirm = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/production/orders/{order.Id}/operations/{firstOperation.Id}/confirm", plannerToken, new { actualMinutes = 60m });
            duplicateConfirm.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var secondOperation = issued.Operations.OrderBy(operation => operation.Sequence).Last();
            var afterSecondConfirm = await PostOk<ProductionOrderResponse>(
                $"/api/v1/production/orders/{order.Id}/operations/{secondOperation.Id}/confirm",
                plannerToken,
                new { actualMinutes = 30m });
            afterSecondConfirm.ActualLabourCost.Should().Be(71.5m);
            afterSecondConfirm.ActualOverheadCost.Should().Be(26.5m);

            var received = await PostOk<ProductionOrderResponse>($"/api/v1/production/orders/{order.Id}/receive", plannerToken, new
            {
                goodQuantity = 2m,
                scrapQuantity = 0.06m,
                batchNo = "LOT-P3-01",
                notes = "2% target scrap exceeded"
            });
            received.Status.Should().Be("received");
            received.QuantityGood.Should().Be(2m);
            received.QuantityScrap.Should().Be(0.06m);
            var expectedTotal = received.ActualMaterialCost + 71.5m + 26.5m;
            received.ActualTotalCost.Should().Be(expectedTotal);
            received.UnitActualCost.Should().Be(Math.Round(expectedTotal / 2m, 4));

            var finishedStock = await GetOk<List<StockOnHandRow>>($"/api/v1/inventory/stock?itemId={ProductionSeedContributor.SiteKitItemId}", plannerToken);
            finishedStock.Should().Contain(row => row.BatchNo == "LOT-P3-01" && row.Quantity == 2m && row.Status == "unrestricted");

            var variance = await GetOk<ProductionVarianceResponse>($"/api/v1/production/orders/{order.Id}/variance", plannerToken);
            variance.Lines.Should().HaveCount(4);
            variance.PriceVariance.Should().BeLessThan(0m);
            variance.YieldVariance.Should().BeLessThan(0m);
            variance.TotalVariance.Should().Be(variance.MaterialVariance + variance.RateVariance);
            variance.Lines.Should().Contain(line => line.ItemCode == "ITM-2000" && line.PriceVariance < 0m);
            variance.RateVariance.Should().Be(87m);

            var closed = await PostOk<ProductionOrderResponse>($"/api/v1/production/orders/{order.Id}/close", plannerToken);
            closed.Status.Should().Be("closed");
            var closeAgain = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/production/orders/{order.Id}/close", plannerToken);
            closeAgain.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // MES-lite postback (device API key) and OEE-lite
            var noKeyPostback = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/mes/postback", body: new
            {
                productionOrderId = order.Id,
                crew = "Crew A",
                goodCount = 10,
                rejectCount = 1,
                downtimeMinutes = 30m
            });
            noKeyPostback.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var postback = await SendDeviceAsync(HttpMethod.Post, "/api/v1/mes/postback", IamSeedContributor.DemoDeviceApiKey, new
            {
                productionOrderId = order.Id,
                crew = "Crew A",
                workCentre = "WC-ASSY",
                goodCount = 10,
                rejectCount = 1,
                downtimeMinutes = 30m
            });
            postback.StatusCode.Should().Be(HttpStatusCode.OK);
            var postbackBody = JsonSerializer.Deserialize<MesPostbackResponse>(await postback.Content.ReadAsStringAsync(), JsonOptions)!;
            postbackBody.OrderNo.Should().Be(order.OrderNo);
            postbackBody.GoodCount.Should().Be(10);

            // Replayed MES telemetry with identical payload and timestamp is idempotent; future timestamps are rejected
            var postbackReplayPayload = new
            {
                productionOrderId = order.Id,
                crew = "Crew Replay",
                workCentre = "WC-ASSY",
                goodCount = 4,
                rejectCount = 0,
                downtimeMinutes = 5m,
                recordedAt = DateTimeOffset.UtcNow.AddMinutes(-1)
            };
            var firstPostbackReplay = await SendDeviceAsync(HttpMethod.Post, "/api/v1/mes/postback", IamSeedContributor.DemoDeviceApiKey, postbackReplayPayload);
            firstPostbackReplay.StatusCode.Should().Be(HttpStatusCode.OK);
            var firstPostbackReplayBody = JsonSerializer.Deserialize<MesPostbackResponse>(await firstPostbackReplay.Content.ReadAsStringAsync(), JsonOptions)!;
            var duplicatePostback = await SendDeviceAsync(HttpMethod.Post, "/api/v1/mes/postback", IamSeedContributor.DemoDeviceApiKey, postbackReplayPayload);
            duplicatePostback.StatusCode.Should().Be(HttpStatusCode.OK);
            var duplicatePostbackBody = JsonSerializer.Deserialize<MesPostbackResponse>(await duplicatePostback.Content.ReadAsStringAsync(), JsonOptions)!;
            duplicatePostbackBody.Id.Should().Be(firstPostbackReplayBody.Id);
            var futurePostback = await SendDeviceAsync(HttpMethod.Post, "/api/v1/mes/postback", IamSeedContributor.DemoDeviceApiKey, new
            {
                productionOrderId = order.Id,
                crew = "Crew Replay",
                workCentre = "WC-ASSY",
                goodCount = 1,
                rejectCount = 0,
                downtimeMinutes = 0m,
                recordedAt = DateTimeOffset.UtcNow.AddHours(1)
            });
            futurePostback.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var oee = await GetOk<List<OeeRowResponse>>("/api/v1/production/oee", plannerToken);
            var oeeRow = oee.Single(row => row.ProductionOrderId == order.Id && row.Crew == "Crew A");
            oeeRow.QualityPercent.Should().Be(90.9m);
            oeeRow.PlannedMinutes.Should().Be(180m);
            oeeRow.AvailabilityPercent.Should().BeLessThan(100m);
            oeeRow.OeePercent.Should().BeGreaterThan(0m);

            // Asset register and hierarchy
            var assets = await GetOk<List<AssetResponse>>("/api/v1/maintenance/assets", technicianToken);
            assets.Select(asset => asset.Code).Should().Contain(["RG-NORTH", "SITE-42", "TWR-42", "SHL-42", "EQ-GNB-42", "CMP-FAN-42", "EQ-GEN-42"]);
            assets.Single(asset => asset.Code == "EQ-GNB-42").ParentCode.Should().Be("SHL-42");

            var newAsset = await PostOk<AssetResponse>("/api/v1/maintenance/assets", technicianToken, new
            {
                code = $"EQ-ANT-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
                name = "Microwave Antenna",
                type = "equipment",
                parentId = MaintenanceSeedContributor.ShelterId,
                criticality = "medium",
                status = "operational",
                manufacturer = "Ericsson",
                model = "MINI-LINK",
                serialNo = "SN-ANT-99",
                operatingHours = 720m,
                monitoredMetric = "temperature",
                alertThreshold = 70m,
                thresholdDirection = "above"
            });
            newAsset.ParentCode.Should().Be("SHL-42");
            var updatedAsset = await SendJsonAsync<AssetResponse>(HttpMethod.Patch, $"/api/v1/maintenance/assets/{newAsset.Id}", technicianToken, new { operatingHours = 800m, criticality = "high" });
            updatedAsset.OperatingHours.Should().Be(800m);
            updatedAsset.Criticality.Should().Be("high");

            // Breakdown work order lifecycle with spare-part issue and RCA
            var workOrder = await PostOk<MaintenanceWorkOrderResponse>("/api/v1/maintenance/work-orders", technicianToken, new
            {
                assetId = MaintenanceSeedContributor.RadioUnitId,
                type = "breakdown",
                title = "Radio unit overheating",
                description = "Fan failure during peak load",
                priority = "critical",
                scheduledDate = DateOnly.FromDateTime(DateTime.UtcNow),
                assignedTo = "Field Crew A"
            });
            workOrder.WorkOrderNo.Should().MatchRegex(@"^MWO-\d{4}-\d{6}$");
            workOrder.Status.Should().Be("open");

            var started = await PostOk<MaintenanceWorkOrderResponse>($"/api/v1/maintenance/work-orders/{workOrder.Id}/start", technicianToken);
            started.Status.Should().Be("in_progress");
            var assetAfterStart = (await GetOk<List<AssetResponse>>("/api/v1/maintenance/assets", technicianToken)).Single(asset => asset.Id == MaintenanceSeedContributor.RadioUnitId);
            assetAfterStart.Status.Should().Be("down");

            var withPart = await PostOk<MaintenanceWorkOrderResponse>($"/api/v1/maintenance/work-orders/{workOrder.Id}/parts", technicianToken, new
            {
                itemId = MaintenanceSeedContributor.SpareFanItemId,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                quantity = 1m,
                notes = "Replace failed fan"
            });
            withPart.Parts.Should().ContainSingle(part => part.ItemCode == "ITM-9000" && part.TotalCost == 35m);
            withPart.PartsCost.Should().Be(35m);

            var completeWithoutRca = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/maintenance/work-orders/{workOrder.Id}/complete", technicianToken, new
            {
                actualHours = 2m,
                downtimeMinutes = 150m,
                failureCode = "FAN_FAIL"
            });
            completeWithoutRca.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var completed = await PostOk<MaintenanceWorkOrderResponse>($"/api/v1/maintenance/work-orders/{workOrder.Id}/complete", technicianToken, new
            {
                actualHours = 2m,
                downtimeMinutes = 150m,
                failureCode = "FAN_FAIL",
                causeCode = "BEARING_WEAR",
                rcaText = "Fan bearing seized due to dust ingress; replaced fan and cleaned filter."
            });
            completed.Status.Should().Be("completed");
            completed.LabourCost.Should().Be(90m);
            completed.TotalCost.Should().Be(125m);
            completed.DowntimeMinutes.Should().Be(150m);
            var assetAfterComplete = (await GetOk<List<AssetResponse>>("/api/v1/maintenance/assets", technicianToken)).Single(asset => asset.Id == MaintenanceSeedContributor.RadioUnitId);
            assetAfterComplete.Status.Should().Be("operational");

            var closedWorkOrder = await PostOk<MaintenanceWorkOrderResponse>($"/api/v1/maintenance/work-orders/{workOrder.Id}/close", technicianToken);
            closedWorkOrder.Status.Should().Be("closed");
            closedWorkOrder.ClosedAt.Should().NotBeNull();

            // Reliability metrics
            var reliability = await GetOk<ReliabilityResponse>("/api/v1/maintenance/reliability", technicianToken);
            var radioReliability = reliability.Assets.Single(row => row.AssetId == MaintenanceSeedContributor.RadioUnitId);
            radioReliability.Breakdowns.Should().BeGreaterThanOrEqualTo(1);
            radioReliability.DowntimeHours.Should().BeGreaterThanOrEqualTo(2.5m);
            radioReliability.MtbfHours.Should().NotBeNull();
            radioReliability.MttrHours.Should().BeGreaterThan(0m);
            radioReliability.AvailabilityPercent.Should().BeInRange(0m, 100m);
            radioReliability.MaintenanceCost.Should().BeGreaterThanOrEqualTo(125m);
            reliability.TotalMaintenanceCost.Should().BeGreaterThanOrEqualTo(125m);
            reliability.TotalBreakdowns.Should().BeGreaterThanOrEqualTo(1);

            // Preventive schedule -> generated work order
            var schedules = await GetOk<List<PreventiveScheduleResponse>>("/api/v1/maintenance/preventive-schedules", technicianToken);
            var radioSchedule = schedules.Single(schedule => schedule.Id == MaintenanceSeedContributor.RadioScheduleId);
            radioSchedule.NextDueAt.Should().BeOnOrBefore(DateOnly.FromDateTime(DateTime.UtcNow));
            var run = await PostOk<RunPreventiveResponse>("/api/v1/maintenance/preventive/run", technicianToken);
            run.GeneratedCount.Should().BeGreaterThanOrEqualTo(1);
            run.Generated.Should().Contain(order => order.Type == "preventive" && order.AssetCode == "EQ-GNB-42" && order.Source == "pm_schedule");
            var schedulesAfter = await GetOk<List<PreventiveScheduleResponse>>("/api/v1/maintenance/preventive-schedules", technicianToken);
            schedulesAfter.Single(schedule => schedule.Id == MaintenanceSeedContributor.RadioScheduleId).NextDueAt.Should().BeAfter(DateOnly.FromDateTime(DateTime.UtcNow));

            // CBM sensor reading -> breach auto-creates corrective work order
            var noKeySensor = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/maintenance/sensor-readings", body: new
            {
                assetCode = "EQ-GNB-42",
                metric = "temperature",
                value = 82m,
                unit = "C"
            });
            noKeySensor.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

            var safeReading = await SendDeviceJsonAsync<SensorReadingResponse>("/api/v1/maintenance/sensor-readings", IamSeedContributor.DemoDeviceApiKey, new
            {
                assetCode = "EQ-GNB-42",
                metric = "temperature",
                value = 62m,
                unit = "C"
            });
            safeReading.Breached.Should().BeFalse();
            safeReading.WorkOrderId.Should().BeNull();

            var breachedReading = await SendDeviceJsonAsync<SensorReadingResponse>("/api/v1/maintenance/sensor-readings", IamSeedContributor.DemoDeviceApiKey, new
            {
                assetCode = "EQ-GNB-42",
                metric = "temperature",
                value = 82m,
                unit = "C"
            });
            breachedReading.Breached.Should().BeTrue();
            breachedReading.WorkOrderId.Should().NotBeNull();
            breachedReading.WorkOrderNo.Should().StartWith("MWO-");
            breachedReading.Threshold.Should().Be(75m);

            var workOrdersAfter = await GetOk<List<MaintenanceWorkOrderResponse>>("/api/v1/maintenance/work-orders", technicianToken);
            workOrdersAfter.Should().Contain(order => order.Id == breachedReading.WorkOrderId && order.Source == "sensor" && order.Type == "corrective" && order.FailureCode == "CBM");

            // Duplicate sensor payload is idempotent; repeated breach within the cooldown reuses the open work order
            var sensorReplayPayload = new
            {
                assetCode = "EQ-GNB-42",
                metric = "temperature",
                value = 77m,
                unit = "C",
                recordedAt = DateTimeOffset.UtcNow.AddMinutes(-1)
            };
            var firstSensorReplay = await SendDeviceJsonAsync<SensorReadingResponse>("/api/v1/maintenance/sensor-readings", IamSeedContributor.DemoDeviceApiKey, sensorReplayPayload);
            var duplicateSensor = await SendDeviceJsonAsync<SensorReadingResponse>("/api/v1/maintenance/sensor-readings", IamSeedContributor.DemoDeviceApiKey, sensorReplayPayload);
            duplicateSensor.Id.Should().Be(firstSensorReplay.Id);
            duplicateSensor.WorkOrderId.Should().Be(breachedReading.WorkOrderId);
            var futureSensor = await SendDeviceAsync(HttpMethod.Post, "/api/v1/maintenance/sensor-readings", IamSeedContributor.DemoDeviceApiKey, new
            {
                assetCode = "EQ-GNB-42",
                metric = "temperature",
                value = 90m,
                unit = "C",
                recordedAt = DateTimeOffset.UtcNow.AddHours(1)
            });
            futureSensor.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Permission checks
            var outsiderCreate = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/production/orders", outsiderToken, new
            {
                bomId = ProductionSeedContributor.SiteKitBomId,
                quantityPlanned = 1m,
                storeId = CentralStoreId,
                binId = CentralBinA1Id
            });
            outsiderCreate.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/production/orders", viewerToken)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/production/orders", viewerToken, new { bomId = ProductionSeedContributor.SiteKitBomId, quantityPlanned = 1m, storeId = CentralStoreId, binId = CentralBinA1Id })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/maintenance/work-orders", viewerToken)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/maintenance/assets", viewerToken, new { code = "X-1", name = "No access", type = "equipment" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, planner);
            await TestApi.CleanupUserAsync(fixture, technician);
            await TestApi.CleanupUserAsync(fixture, viewer);
            await TestApi.CleanupUserAsync(fixture, outsider);
        }
    }

    private async Task<string> TokenAsync(TestUser user) =>
        (await TestApi.LoginAsync(fixture, user.Email)).AccessToken;

    private static async Task<T> ReadOk<T>(Task<HttpResponseMessage> pending)
    {
        var response = await pending;
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<T>(body, JsonOptions)!;
    }

    private async Task<T> GetOk<T>(string url, string accessToken) =>
        await ReadOk<T>(TestApi.SendAsync(fixture, HttpMethod.Get, url, accessToken));

    private async Task<T> PostOk<T>(string url, string accessToken, object? body = null) =>
        await ReadOk<T>(TestApi.SendAsync(fixture, HttpMethod.Post, url, accessToken, body));

    private async Task<HttpResponseMessage> SendDeviceAsync(HttpMethod method, string url, string apiKey, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Add("X-Api-Key", apiKey);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await fixture.Client.SendAsync(request);
    }

    private async Task<T> SendDeviceJsonAsync<T>(string url, string apiKey, object body)
    {
        var response = await SendDeviceAsync(HttpMethod.Post, url, apiKey, body);
        var payload = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, payload);
        return JsonSerializer.Deserialize<T>(payload, JsonOptions)!;
    }

    private async Task<T> SendJsonAsync<T>(HttpMethod method, string url, string accessToken, object body) where T : class
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        var response = await fixture.Client.SendAsync(request);
        var payload = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, payload);
        var mapped = JsonSerializer.Deserialize<T>(payload, JsonOptions)!;
        return mapped;
    }
}
