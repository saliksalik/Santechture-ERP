using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Reporting.Contracts;
using Santechture.Modules.Sales.Contracts;
using Santechture.Modules.Sales.Seeding;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class Phase5OrderToCashReportingTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Guid CentralStoreId = Guid.Parse("62000000-0000-0000-0000-000000000001");
    private static readonly Guid AntennaItemId = Guid.Parse("60000000-0000-0000-0000-000000000002");

    [Fact]
    public async Task Order_to_cash_fixed_assets_and_reporting_flow()
    {
        await fixture.EnsureSeededAsync();
        var salesUser = await TestApi.CreateUserAsync(
            fixture,
            [
                "sales.customer.manage", "sales.quotation.manage", "sales.order.manage", "sales.credit.release",
                "sales.delivery.manage", "sales.invoice.manage", "sales.receipt.manage", "sales.complaint.manage",
                "finance.fixedasset.manage", "finance.gl.read", "reporting.read", "reporting.refresh",
                "inventory.stock.read", "inventory.master.manage"
            ],
            fullName: "Phase5 Sales Controller");
        var reporter = await TestApi.CreateUserAsync(fixture, ["reporting.read"], fullName: "Phase5 Reporter");
        var outsider = await TestApi.CreateUserAsync(fixture, ["procurement.vendor.read"], fullName: "Phase5 Outsider");
        try
        {
            var salesToken = await TokenAsync(salesUser);
            var reporterToken = await TokenAsync(reporter);
            var outsiderToken = await TokenAsync(outsider);

            // Customers and seeded price list
            var customers = await GetOk<List<CustomerResponse>>("/api/v1/sales/customers", salesToken);
            customers.Select(customer => customer.Code).Should().Contain(["CUST-1001", "CUST-1002", "CUST-1003"]);
            var priceList = await GetOk<List<PriceListResponse>>($"/api/v1/sales/price-lists?customerId={SalesSeedContributor.CustomerDesertId}", salesToken);
            priceList.Should().Contain(row => row.ItemCode == "ITM-2000" && row.UnitPrice == 640m);

            // Quotation uses active price list; conversion triggers a credit-limit hold
            var quotation = await PostOk<QuotationResponse>("/api/v1/sales/quotations", salesToken, new
            {
                customerId = SalesSeedContributor.CustomerDesertId,
                validUntil = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)),
                notes = "Phase 5 site expansion quotation",
                lines = new[] { new { itemId = AntennaItemId, quantity = 13m, unitPrice = (decimal?)null } }
            });
            quotation.QuotationNo.Should().MatchRegex(@"^QTN-\d{4}-\d{6}$");
            quotation.Subtotal.Should().Be(8320m);
            quotation.Lines.Should().ContainSingle(line => line.UnitPrice == 640m && line.LineTotal == 8320m);

            var order = await PostOk<SalesOrderResponse>($"/api/v1/sales/quotations/{quotation.Id}/convert", salesToken, new { advanceReceived = (decimal?)null, notes = (string?)null });
            order.OrderNo.Should().MatchRegex(@"^SO-\d{4}-\d{6}$");
            order.Status.Should().Be("credit_hold");
            order.CreditHoldReason.Should().Contain("Credit limit exceeded");
            var convertAgain = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/sales/quotations/{quotation.Id}/convert", salesToken, new { });
            convertAgain.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var exposureBefore = await GetOk<CustomerExposureResponse>($"/api/v1/sales/customers/{SalesSeedContributor.CustomerDesertId}/exposure", salesToken);
            exposureBefore.CreditLimit.Should().Be(8000m);
            exposureBefore.OpenOrderTotal.Should().Be(0m);
            exposureBefore.AvailableCredit.Should().Be(8000m);

            var outsiderRelease = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/sales/orders/{order.Id}/release-credit", outsiderToken, new { notes = "No access" });
            outsiderRelease.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var released = await PostOk<SalesOrderResponse>($"/api/v1/sales/orders/{order.Id}/release-credit", salesToken, new { notes = "Approved credit override — strategic account", advanceReceived = (decimal?)null });
            released.Status.Should().Be("confirmed");
            released.CreditHoldReason.Should().BeNull();
            released.ReleasedBy.Should().NotBeNull();

            // Dispatch creates a delivery note via FIFO stock issue and posts COGS
            var delivery = await PostOk<DeliveryNoteResponse>("/api/v1/sales/deliveries", salesToken, new
            {
                salesOrderId = order.Id,
                storeId = CentralStoreId,
                carrier = "Suntech Logistics",
                trackingNo = "TRK-5001",
                notes = "Phase 5 dispatch"
            });
            delivery.DeliveryNo.Should().MatchRegex(@"^DN-\d{4}-\d{6}$");
            delivery.Status.Should().Be("dispatched");
            delivery.Lines.Should().ContainSingle(line => line.ItemCode == "ITM-2000" && line.Quantity == 13m);
            var orderAfterDelivery = await GetOk<SalesOrderResponse>($"/api/v1/sales/orders/{order.Id}", salesToken);
            orderAfterDelivery.Status.Should().Be("fulfilled");
            orderAfterDelivery.Lines.Single().DeliveredQuantity.Should().Be(13m);
            var dispatchJournals = await GetOk<List<JournalResponse>>("/api/v1/finance/journals?sourceType=sales_dispatch&take=50", salesToken);
            var dispatchJournal = dispatchJournals.Single(journal => journal.SourceNo == delivery.DeliveryNo);
            var cogsLine = dispatchJournal.Lines.Single(line => line.AccountCode == "5100");
            cogsLine.Debit.Should().BeGreaterThan(0m);
            dispatchJournal.Lines.Should().Contain(line => line.AccountCode == "1300" && line.Credit == cogsLine.Debit);

            // Invoice applies VAT 15% and WHT 1% and posts AR / revenue / tax / WHT
            var invoice = await PostOk<SalesInvoiceResponse>("/api/v1/sales/invoices", salesToken, new { deliveryNoteId = delivery.Id, salesTaxPercent = (decimal?)null, whtPercent = (decimal?)null });
            invoice.InvoiceNo.Should().MatchRegex(@"^SINV-\d{4}-\d{6}$");
            invoice.Subtotal.Should().Be(8320m);
            invoice.SalesTaxPercent.Should().Be(15m);
            invoice.SalesTaxAmount.Should().Be(1248m);
            invoice.WhtPercent.Should().Be(1m);
            invoice.WhtAmount.Should().Be(83.2m);
            invoice.TotalAmount.Should().Be(9484.8m);
            invoice.OutstandingAmount.Should().Be(9484.8m);
            invoice.JournalId.Should().NotBeNull();
            var duplicateInvoice = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/sales/invoices", salesToken, new { deliveryNoteId = delivery.Id });
            duplicateInvoice.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var invoiceJournals = await GetOk<List<JournalResponse>>("/api/v1/finance/journals?sourceType=sales_invoice&take=50", salesToken);
            var invoiceJournal = invoiceJournals.Single(journal => journal.SourceNo == invoice.InvoiceNo);
            invoiceJournal.Lines.Should().Contain(line => line.AccountCode == "1200" && line.Debit == 9484.8m);
            invoiceJournal.Lines.Should().Contain(line => line.AccountCode == "1450" && line.Debit == 83.2m);
            invoiceJournal.Lines.Should().Contain(line => line.AccountCode == "4100" && line.Credit == 8320m);
            invoiceJournal.Lines.Should().Contain(line => line.AccountCode == "2200" && line.Credit == 1248m);
            var orderAfterInvoice = await GetOk<SalesOrderResponse>($"/api/v1/sales/orders/{order.Id}", salesToken);
            orderAfterInvoice.Status.Should().Be("invoiced");

            // AR ageing and statement reflect the open invoice
            var ageing = await GetOk<ArAgeingResponse>("/api/v1/sales/ar-ageing", salesToken);
            ageing.TotalOutstanding.Should().BeGreaterThanOrEqualTo(9484.8m);
            var desertRow = ageing.Rows.Single(row => row.CustomerCode == "CUST-1002");
            desertRow.Bucket0To30.Should().BeGreaterThanOrEqualTo(9484.8m);
            var statement = await GetOk<CustomerStatementResponse>($"/api/v1/sales/customers/{SalesSeedContributor.CustomerDesertId}/statement", salesToken);
            statement.OutstandingInvoices.Should().BeGreaterThanOrEqualTo(9484.8m);
            statement.Invoices.Should().Contain(row => row.InvoiceNo == invoice.InvoiceNo && row.Status == "open");

            // Cash collection: partial then full auto-allocation oldest-first, plus an unallocated advance
            var partialReceipt = await PostOk<CustomerReceiptResponse>("/api/v1/sales/receipts", salesToken, new
            {
                customerId = SalesSeedContributor.CustomerDesertId,
                amount = 5000m,
                method = "bank_transfer",
                reference = "TT-9001",
                notes = "Part payment",
                allocations = (object?)null
            });
            partialReceipt.ReceiptNo.Should().MatchRegex(@"^RCPT-\d{4}-\d{6}$");
            partialReceipt.Allocations.Should().ContainSingle(allocation => allocation.InvoiceNo == invoice.InvoiceNo && allocation.Amount == 5000m);
            partialReceipt.UnallocatedAmount.Should().Be(0m);
            var invoicesAfterPartial = await GetOk<List<SalesInvoiceResponse>>("/api/v1/sales/invoices", salesToken);
            var partialInvoice = invoicesAfterPartial.Single(row => row.Id == invoice.Id);
            partialInvoice.Status.Should().Be("partial");
            partialInvoice.OutstandingAmount.Should().Be(4484.8m);

            var finalReceipt = await PostOk<CustomerReceiptResponse>("/api/v1/sales/receipts", salesToken, new
            {
                customerId = SalesSeedContributor.CustomerDesertId,
                amount = 4484.8m,
                method = "bank_transfer",
                reference = "TT-9002",
                notes = "Final settlement",
                allocations = (object?)null
            });
            finalReceipt.Allocations.Should().ContainSingle(allocation => allocation.InvoiceNo == invoice.InvoiceNo && allocation.Amount == 4484.8m);
            var paidInvoice = (await GetOk<List<SalesInvoiceResponse>>("/api/v1/sales/invoices", salesToken)).Single(row => row.Id == invoice.Id);
            paidInvoice.Status.Should().Be("paid");
            paidInvoice.OutstandingAmount.Should().Be(0m);

            var advanceReceipt = await PostOk<CustomerReceiptResponse>("/api/v1/sales/receipts", salesToken, new
            {
                customerId = SalesSeedContributor.CustomerDesertId,
                amount = 100m,
                method = "cash",
                reference = "CASH-1",
                notes = "On-account advance",
                allocations = (object?)null
            });
            advanceReceipt.AllocatedAmount().Should().Be(0m);
            advanceReceipt.UnallocatedAmount.Should().Be(100m);
            var receiptJournals = await GetOk<List<JournalResponse>>("/api/v1/finance/journals?sourceType=customer_receipt&take=50", salesToken);
            var advanceJournal = receiptJournals.Single(journal => journal.SourceNo == advanceReceipt.ReceiptNo);
            advanceJournal.Lines.Should().Contain(line => line.AccountCode == "1000" && line.Debit == 100m);
            advanceJournal.Lines.Should().Contain(line => line.AccountCode == "2300" && line.Credit == 100m);
            var invalidAllocation = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/sales/receipts", salesToken, new
            {
                customerId = SalesSeedContributor.CustomerDesertId,
                amount = 50m,
                method = "cash",
                reference = (string?)null,
                notes = (string?)null,
                allocations = new[] { new { invoiceId = invoice.Id, amount = 50m } }
            });
            invalidAllocation.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Complaint log linked to batch and order
            var complaint = await PostOk<ComplaintResponse>("/api/v1/sales/complaints", salesToken, new
            {
                customerId = SalesSeedContributor.CustomerDesertId,
                salesOrderId = order.Id,
                invoiceId = invoice.Id,
                batchNo = "OPENING-P3-PROD",
                description = "Damaged packaging on arrival at site store",
                severity = "high"
            });
            complaint.ComplaintNo.Should().MatchRegex(@"^CMP-\d{4}-\d{6}$");
            complaint.Status.Should().Be("open");
            complaint.OrderNo.Should().Be(order.OrderNo);
            var resolvedComplaint = await PostOk<ComplaintResponse>($"/api/v1/sales/complaints/{complaint.Id}/resolve", salesToken, new { resolutionNotes = "Replacement packaging issued and carrier claim raised." });
            resolvedComplaint.Status.Should().Be("resolved");

            // Fixed assets: register, capitalise, custody, depreciation run and disposal
            var seededAssets = await GetOk<List<FixedAssetResponse>>("/api/v1/finance/fixed-assets", salesToken);
            seededAssets.Should().Contain(asset => asset.Name == "5G Test Bench Spectrum Analyser" && asset.PurchaseCost == 18000m);

            var asset = await PostOk<FixedAssetResponse>("/api/v1/finance/fixed-assets", salesToken, new
            {
                name = "Site Power Rectifier",
                category = "equipment",
                sourceGrnNo = "GRN-2026-000001",
                sourcePoNo = "PO-2026-000001",
                itemId = (Guid?)null,
                purchaseCost = 12000m,
                usefulLifeMonths = 48,
                salvageValue = 1200m,
                acquisitionDate = DateOnly.FromDateTime(DateTime.UtcNow),
                custodian = "Field Ops",
                location = "Site 42"
            });
            asset.AssetNo.Should().MatchRegex(@"^FA-\d{4}-\d{6}$");
            asset.MonthlyDepreciation.Should().Be(225m);
            asset.NetBookValue.Should().Be(12000m);
            asset.QrPayload.Should().StartWith($"FA|{asset.AssetNo}|");
            asset.SourceGrnNo.Should().Be("GRN-2026-000001");

            var custody = await SendJsonAsync<FixedAssetResponse>(HttpMethod.Patch, $"/api/v1/finance/fixed-assets/{asset.Id}/custody", salesToken, new { custodian = "Riyadh Field Team", location = "Shelter S-42" });
            custody.Custodian.Should().Be("Riyadh Field Team");
            custody.Location.Should().Be("Shelter S-42");

            var year = DateTimeOffset.UtcNow.Year;
            var month = DateTimeOffset.UtcNow.Month;
            var depreciation = await PostOk<RunDepreciationResponse>("/api/v1/finance/fixed-assets/depreciation/run", salesToken, new { year, month });
            depreciation.RunNo.Should().MatchRegex(@"^DEP-\d{4}-\d{6}$");
            depreciation.AssetsProcessed.Should().BeGreaterThanOrEqualTo(2);
            depreciation.TotalDepreciation.Should().BeGreaterThanOrEqualTo(475m);
            depreciation.JournalId.Should().NotBeNull();
            depreciation.Entries.Should().Contain(entry => entry.AssetId == asset.Id && entry.Amount == 225m && entry.Year == year && entry.Month == month);
            var secondRun = await PostOk<RunDepreciationResponse>("/api/v1/finance/fixed-assets/depreciation/run", salesToken, new { year, month });
            secondRun.AssetsProcessed.Should().Be(0);
            secondRun.TotalDepreciation.Should().Be(0m);
            var depreciationJournals = await GetOk<List<JournalResponse>>($"/api/v1/finance/journals?sourceType=depreciation&take=50", salesToken);
            var depreciationJournal = depreciationJournals.Single(journal => journal.SourceNo == depreciation.RunNo);
            depreciationJournal.Lines.Should().Contain(line => line.AccountCode == "5300" && line.Debit == depreciation.TotalDepreciation);
            depreciationJournal.Lines.Should().Contain(line => line.AccountCode == "1590" && line.Credit == depreciation.TotalDepreciation);

            var assetsAfterDepreciation = await GetOk<List<FixedAssetResponse>>("/api/v1/finance/fixed-assets", salesToken);
            var depreciated = assetsAfterDepreciation.Single(item => item.Id == asset.Id);
            depreciated.AccumulatedDepreciation.Should().Be(225m);
            depreciated.NetBookValue.Should().Be(11775m);
            var entries = await GetOk<List<DepreciationEntryResponse>>($"/api/v1/finance/fixed-assets/depreciation?year={year}&month={month}", salesToken);
            entries.Should().Contain(entry => entry.AssetId == asset.Id && entry.Amount == 225m);

            var disposed = await PostOk<FixedAssetResponse>($"/api/v1/finance/fixed-assets/{asset.Id}/dispose", salesToken, new
            {
                proceeds = 11000m,
                reason = "Replaced by next-generation rectifier",
                disposalDate = DateOnly.FromDateTime(DateTime.UtcNow)
            });
            disposed.Status.Should().Be("disposed");
            disposed.GainLoss.Should().Be(-775m);
            disposed.DisposalProceeds.Should().Be(11000m);
            var disposeAgain = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/finance/fixed-assets/{asset.Id}/dispose", salesToken, new { proceeds = 100m, reason = "Again" });
            disposeAgain.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var disposalJournals = await GetOk<List<JournalResponse>>("/api/v1/finance/journals?sourceType=asset_disposal&take=50", salesToken);
            var disposalJournal = disposalJournals.Single(journal => journal.SourceNo == asset.AssetNo);
            disposalJournal.Lines.Should().Contain(line => line.AccountCode == "1500" && line.Credit == 12000m);
            disposalJournal.Lines.Should().Contain(line => line.AccountCode == "4950" && line.Debit == 775m);

            // Reporting snapshot refresh + executive metrics + drilldown reports
            var refreshed = await PostOk<ExecutiveDashboardResponse>("/api/v1/reporting/refresh", salesToken);
            refreshed.Metrics.RevenueYtd.Should().BeGreaterThanOrEqualTo(8320m);
            refreshed.Metrics.InventoryValue.Should().BeGreaterThan(0m);
            refreshed.Metrics.TraceTotalUnits.Should().BeGreaterThanOrEqualTo(3);
            refreshed.Metrics.QualityPassRatePercent.Should().BeInRange(0m, 100m);
            refreshed.Metrics.AverageMachineAvailabilityPercent.Should().BeInRange(0m, 100m);

            var executive = await GetOk<ExecutiveDashboardResponse>("/api/v1/reporting/executive", reporterToken);
            executive.GeneratedAt.Should().BeCloseTo(refreshed.GeneratedAt, TimeSpan.FromSeconds(2));
            executive.Metrics.InventoryValue.Should().Be(refreshed.Metrics.InventoryValue);

            var procurementReport = await GetOk<ProcurementReportResponse>("/api/v1/reporting/procurement", reporterToken);
            procurementReport.PurchaseOrders.Should().NotBeNull();
            procurementReport.TotalSpend.Should().BeGreaterThanOrEqualTo(0m);
            var inventoryReport = await GetOk<InventoryReportResponse>("/api/v1/reporting/inventory", reporterToken);
            inventoryReport.TotalValue.Should().BeGreaterThan(0m);
            inventoryReport.Items.Should().Contain(item => item.ItemCode == "ITM-2000");
            var productionReport = await GetOk<ProductionReportResponse>("/api/v1/reporting/production", reporterToken);
            productionReport.AverageYieldPercent.Should().BeInRange(0m, 100m);
            var maintenanceReport = await GetOk<Santechture.Modules.Maintenance.Contracts.ReliabilityResponse>("/api/v1/reporting/maintenance", reporterToken);
            maintenanceReport.Assets.Should().HaveCountGreaterThanOrEqualTo(7);
            var qualityReport = await GetOk<Santechture.Modules.Quality.Contracts.QualityAnalyticsResponse>("/api/v1/reporting/quality", reporterToken);
            qualityReport.Trend.Should().HaveCount(14);
            var traceReport = await GetOk<Santechture.Modules.Trace.Contracts.ControlTowerResponse>("/api/v1/reporting/trace", reporterToken);
            traceReport.Stages.Should().HaveCount(8);
            var reportingAgeing = await GetOk<ArAgeingResponse>("/api/v1/reporting/ar-ageing", reporterToken);
            reportingAgeing.Rows.Should().NotBeNull();

            // RBAC
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/sales/customers", outsiderToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/reporting/executive", outsiderToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/reporting/executive", reporterToken)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/reporting/refresh", reporterToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/sales/customers", reporterToken, new { code = "X", name = "No access", creditLimit = 0m, paymentTermsDays = 30 })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }
        finally
        {
            await TestApi.CleanupUserAsync(fixture, salesUser);
            await TestApi.CleanupUserAsync(fixture, reporter);
            await TestApi.CleanupUserAsync(fixture, outsider);
        }
    }

    private async Task<string> TokenAsync(TestUser user) =>
        (await TestApi.LoginAsync(fixture, user.Email)).AccessToken;

    private async Task<T> ReadOkContent<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonSerializer.Deserialize<T>(body, JsonOptions)!;
    }

    private async Task<T> GetOk<T>(string url, string accessToken) =>
        await ReadOkContent<T>(await TestApi.SendAsync(fixture, HttpMethod.Get, url, accessToken));

    private async Task<T> PostOk<T>(string url, string accessToken, object? body = null) =>
        await ReadOkContent<T>(await TestApi.SendAsync(fixture, HttpMethod.Post, url, accessToken, body));

    private async Task<T> SendJsonAsync<T>(HttpMethod method, string url, string accessToken, object body)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = JsonContent.Create(body);
        return await ReadOkContent<T>(await fixture.Client.SendAsync(request));
    }
}

internal static class Phase5TestExtensions
{
    public static decimal AllocatedAmount(this CustomerReceiptResponse receipt) =>
        receipt.Allocations.Sum(allocation => allocation.Amount);
}
