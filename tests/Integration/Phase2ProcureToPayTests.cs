using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Shared.Errors;
using Xunit;

namespace Santechture.Tests.Integration;

[Collection("api")]
public sealed class Phase2ProcureToPayTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly Guid FiberItemId = Guid.Parse("60000000-0000-0000-0000-000000000001");
    private static readonly Guid AntennaItemId = Guid.Parse("60000000-0000-0000-0000-000000000002");
    private static readonly Guid ToolKitItemId = Guid.Parse("60000000-0000-0000-0000-000000000004");
    private static readonly Guid VendorId = Guid.Parse("70000000-0000-0000-0000-000000000001");
    private static readonly Guid CentralStoreId = Guid.Parse("62000000-0000-0000-0000-000000000001");
    private static readonly Guid CentralBinA1Id = Guid.Parse("63000000-0000-0000-0000-000000000001");
    private static readonly Guid FieldStoreId = Guid.Parse("62000000-0000-0000-0000-000000000002");
    private static readonly Guid FieldBinF1Id = Guid.Parse("63000000-0000-0000-0000-000000000003");

    [Fact]
    public async Task Procure_to_pay_flow_posts_stock_gl_and_reconciles_ap()
    {
        await fixture.EnsureSeededAsync();
        var year = DateTimeOffset.UtcNow.Year;
        var buyer = await TestApi.CreateUserAsync(fixture, ["procurement.vendor.read", "procurement.vendor.manage", "procurement.pr.create", "procurement.po.create", "workflow.task.read", "workflow.task.act"], fullName: "Phase2 Buyer");
        var manager = await TestApi.CreateUserAsync(fixture, ["workflow.task.read", "workflow.task.act"], fullName: "Phase2 Manager");
        var poConfirmer = await TestApi.CreateUserAsync(fixture, ["procurement.po.confirm", "procurement.po.create", "procurement.vendor.read"], fullName: "Phase2 PO Confirmer");
        var storekeeper = await TestApi.CreateUserAsync(fixture, ["procurement.grn.post", "procurement.po.create", "procurement.vendor.read", "inventory.stock.read"], fullName: "Phase2 Storekeeper");
        var apClerk = await TestApi.CreateUserAsync(fixture, ["procurement.invoice.capture", "procurement.vendor.read", "procurement.po.create"], fullName: "Phase2 AP Clerk");
        var apManager = await TestApi.CreateUserAsync(fixture, ["procurement.invoice.release", "procurement.invoice.capture", "procurement.vendor.read"], fullName: "Phase2 AP Manager");
        var treasury = await TestApi.CreateUserAsync(fixture, ["finance.payment.propose", "procurement.vendor.read", "workflow.task.read", "workflow.task.act"], fullName: "Phase2 Treasury");
        var payer = await TestApi.CreateUserAsync(fixture, ["finance.payment.approve", "procurement.vendor.read", "workflow.task.read", "workflow.task.act"], fullName: "Phase2 Payment Approver");
        var stockClerk = await TestApi.CreateUserAsync(fixture, ["inventory.stock.issue", "inventory.stock.read", "inventory.transfer.create", "inventory.transfer.approve", "inventory.count.manage", "inventory.count.approve", "procurement.pr.create"], fullName: "Phase2 Stock Clerk");
        var stockApprover = await TestApi.CreateUserAsync(fixture, ["inventory.transfer.approve", "inventory.count.approve", "inventory.stock.read"], fullName: "Phase2 Stock Approver");
        var financeReader = await TestApi.CreateUserAsync(fixture, ["finance.gl.read", "inventory.stock.read"], fullName: "Phase2 Finance Reader");
        var financeAdmin = await TestApi.CreateUserAsync(fixture, ["finance.coa.manage", "finance.period.manage", "finance.budget.manage", "finance.gl.read"], fullName: "Phase2 Finance Admin");
        try
        {
            var buyerToken = await TokenAsync(buyer);
            var managerToken = await TokenAsync(manager);
            var poConfirmerToken = await TokenAsync(poConfirmer);
            var storekeeperToken = await TokenAsync(storekeeper);
            var apClerkToken = await TokenAsync(apClerk);
            var apManagerToken = await TokenAsync(apManager);
            var treasuryToken = await TokenAsync(treasury);
            var payerToken = await TokenAsync(payer);
            var stockClerkToken = await TokenAsync(stockClerk);
            var stockApproverToken = await TokenAsync(stockApprover);
            var financeReaderToken = await TokenAsync(financeReader);
            var financeAdminToken = await TokenAsync(financeAdmin);

            // Budget availability and budget block
            var availability = await ReadOk<BudgetAvailabilityResponse>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/procurement/budget-availability?costCentre=CC-OPS&accountCode=6100&fiscalYear={year}",
                buyerToken));
            availability.HasBudget.Should().BeTrue();
            availability.BudgetAmount.Should().BeGreaterThanOrEqualTo(1_000_000m);
            availability.Available.Should().Be(availability.BudgetAmount - availability.Actual - availability.Committed);

            var overBudgetPr = await PostOk<PurchaseRequestResponse>("/api/v1/procurement/purchase-requests", buyerToken, new
            {
                title = "Over budget antenna order",
                costCentre = "CC-OPS",
                accountCode = "6100",
                attachmentName = "quote.pdf",
                lines = new[] { new { itemId = AntennaItemId, quantity = 5000m, unitPrice = 450m } }
            });
            var overBudgetSubmit = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/purchase-requests/{overBudgetPr.Id}/submit", buyerToken);
            overBudgetSubmit.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(overBudgetSubmit)).GetProperty("detail").GetString().Should().Contain("Budget exceeded");

            // Purchase requisition with mandatory attachment and maker-checker
            var pr = await PostOk<PurchaseRequestResponse>("/api/v1/procurement/purchase-requests", buyerToken, new
            {
                title = "Fiber optics and antenna for site upgrade",
                costCentre = "CC-OPS",
                accountCode = "6100",
                justification = "Site 42 upgrade",
                lines = new[]
                {
                    new { itemId = FiberItemId, quantity = 20m, unitPrice = 12.5m },
                    new { itemId = AntennaItemId, quantity = 2m, unitPrice = 450m }
                }
            });
            pr.Status.Should().Be("draft");
            pr.TotalAmount.Should().Be(1150m);
            pr.PrNo.Should().MatchRegex(@"^PR-\d{4}-\d{6}$");

            var missingAttachment = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/purchase-requests/{pr.Id}/submit", buyerToken);
            missingAttachment.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(missingAttachment)).GetProperty("detail").GetString().Should().Contain("attachment");

            var attached = await PostOk<PurchaseRequestResponse>($"/api/v1/procurement/purchase-requests/{pr.Id}/attachment", buyerToken, new { attachmentName = "supplier-quote.pdf" });
            attached.AttachmentName.Should().Be("supplier-quote.pdf");

            var submittedPr = await PostOk<PurchaseRequestResponse>($"/api/v1/procurement/purchase-requests/{pr.Id}/submit", buyerToken);
            submittedPr.Status.Should().Be("pending");
            submittedPr.WorkflowStatus.Should().Be("pending");
            submittedPr.WorkflowInstanceId.Should().NotBeNull();

            var prInstance = await ReadOk<WorkflowInstanceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/workflow-instances/{submittedPr.WorkflowInstanceId}", buyerToken));
            var prTask = prInstance.Tasks.Single(task => task.Status == "open");
            var selfApprove = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/approvals/{prTask.Id}/approve", buyerToken, new { reason = "self" });
            selfApprove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(selfApprove), ErrorCodes.DutyConflict, 403);

            await ApproveOpenTasksAsync(managerToken, submittedPr.WorkflowInstanceId!.Value);
            var requests = await ReadOk<List<PurchaseRequestResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/procurement/purchase-requests", buyerToken));
            requests.Single(request => request.Id == pr.Id).Status.Should().Be("approved");

            // Vendor blacklist validation
            var vendor = await PostOk<VendorResponse>("/api/v1/procurement/vendors", buyerToken, new
            {
                code = $"V-TEST-{Guid.NewGuid():N}"[..20].ToUpperInvariant(),
                name = "Test Vendor LLC",
                taxNumber = "TRN-999",
                category = "it",
                email = "test@vendor.local",
                phone = "+971-4-000-0000"
            });
            var blacklistNoReason = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/vendors/{vendor.Id}/blacklist", buyerToken, new { isBlacklisted = true, reason = " " });
            blacklistNoReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var blacklisted = await PostOk<VendorResponse>($"/api/v1/procurement/vendors/{vendor.Id}/blacklist", buyerToken, new { isBlacklisted = true, reason = "Compliance hold" });
            blacklisted.IsBlacklisted.Should().BeTrue();
            blacklisted.BlacklistReason.Should().Be("Compliance hold");
            var cleared = await PostOk<VendorResponse>($"/api/v1/procurement/vendors/{vendor.Id}/blacklist", buyerToken, new { isBlacklisted = false });
            cleared.IsBlacklisted.Should().BeFalse();
            cleared.BlacklistReason.Should().BeNull();

            // Purchase order from approved PR with pre-audit gate
            var po = await PostOk<PurchaseOrderResponse>("/api/v1/procurement/purchase-orders", buyerToken, new
            {
                prId = pr.Id,
                vendorId = VendorId,
                currency = "USD",
                incoterms = "CIF",
                lcReference = "LC-TEST-001",
                expectedDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)),
                notes = "Deliver to main store"
            });
            po.Status.Should().Be("draft");
            po.PoNo.Should().MatchRegex(@"^PO-\d{4}-\d{6}$");
            po.Lines.Should().HaveCount(2);
            po.TotalAmount.Should().Be(1150m);

            requests = await ReadOk<List<PurchaseRequestResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/procurement/purchase-requests", buyerToken));
            requests.Single(request => request.Id == pr.Id).Status.Should().Be("converted");

            var submittedPo = await PostOk<PurchaseOrderResponse>($"/api/v1/procurement/purchase-orders/{po.Id}/submit", buyerToken);
            submittedPo.Status.Should().Be("pending");
            submittedPo.WorkflowInstanceId.Should().NotBeNull();
            await ApproveOpenTasksAsync(managerToken, submittedPo.WorkflowInstanceId!.Value);

            var gate = await ReadOk<List<GateCheckResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/procurement/purchase-orders/{po.Id}/pre-audit", buyerToken));
            gate.Should().OnlyContain(check => check.Passed);
            gate.Select(check => check.Name).Should().Contain(["vendor_active", "vendor_blacklist", "budget", "fiscal_period"]);

            var confirmedPo = await PostOk<PurchaseOrderResponse>($"/api/v1/procurement/purchase-orders/{po.Id}/confirm", poConfirmerToken);
            confirmedPo.Status.Should().Be("confirmed");

            var orderLineFiber = confirmedPo.Lines.Single(line => line.ItemId == FiberItemId);
            var orderLineAntenna = confirmedPo.Lines.Single(line => line.ItemId == AntennaItemId);

            // Invoice captured before any receipt is blocked
            var invoiceA = await PostOk<VendorInvoiceResponse>("/api/v1/procurement/vendor-invoices", apClerkToken, new
            {
                orderId = po.Id,
                vendorInvoiceNo = "VINV-1001",
                invoiceDate = DateTimeOffset.UtcNow,
                dueDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
                taxAmount = 157.5m,
                lines = new[]
                {
                    new { orderLineId = orderLineFiber.Id, quantity = 12m, unitPrice = 12.5m },
                    new { orderLineId = orderLineAntenna.Id, quantity = 2m, unitPrice = 450m }
                }
            });
            invoiceA.Status.Should().Be("blocked");
            invoiceA.MatchResult.Should().Be("missing_receipt");
            invoiceA.GlPosted.Should().BeFalse();
            invoiceA.TotalAmount.Should().Be(1207.5m);

            var earlyRelease = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/vendor-invoices/{invoiceA.Id}/release", apManagerToken, new { reason = "Trying early" });
            earlyRelease.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // Goods receipts: partial, over-delivery block, balance receipt
            var grn1 = await PostOk<GoodsReceiptResponse>("/api/v1/procurement/goods-receipts", storekeeperToken, new
            {
                orderId = po.Id,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                notes = "First delivery",
                lines = new[]
                {
                    new { orderLineId = orderLineFiber.Id, quantity = 15m, batchNo = "B-FIB-01", expiryDate = new DateOnly(year + 1, 6, 30), qcHold = false }
                }
            });
            grn1.GrnNo.Should().MatchRegex(@"^GRN-\d{4}-\d{6}$");
            grn1.TotalAmount.Should().Be(187.5m);
            grn1.Lines.Should().ContainSingle();
            var batchFib01Id = grn1.Lines[0].BatchId!.Value;
            batchFib01Id.Should().NotBeEmpty();

            var poPartial = await ReadOk<PurchaseOrderResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/procurement/purchase-orders/{po.Id}", buyerToken));
            poPartial.Status.Should().Be("partially_received");
            poPartial.Lines.Single(line => line.Id == orderLineFiber.Id).ReceivedQuantity.Should().Be(15m);

            var stillBlocked = await ReadOk<VendorInvoiceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/procurement/vendor-invoices/{invoiceA.Id}", apClerkToken));
            stillBlocked.Status.Should().Be("blocked");

            var overDelivery = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/procurement/goods-receipts", storekeeperToken, new
            {
                orderId = po.Id,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                lines = new[]
                {
                    new { orderLineId = orderLineFiber.Id, quantity = 10m, batchNo = "B-OVER", qcHold = false }
                }
            });
            overDelivery.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(overDelivery)).GetProperty("detail").GetString().Should().Contain("Over-delivery");

            var grn2 = await PostOk<GoodsReceiptResponse>("/api/v1/procurement/goods-receipts", storekeeperToken, new
            {
                orderId = po.Id,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                notes = "Balance delivery",
                lines = new[]
                {
                    new { orderLineId = orderLineFiber.Id, quantity = 5m, batchNo = "B-FIB-02", expiryDate = new DateOnly(year + 1, 1, 31), qcHold = false },
                    new { orderLineId = orderLineAntenna.Id, quantity = 2m, batchNo = "B-ANT-01", expiryDate = new DateOnly(year + 2, 1, 1), qcHold = false }
                }
            });
            grn2.TotalAmount.Should().Be(962.5m);
            grn2.Lines.Single(line => line.BatchNo == "B-FIB-02").BatchId.Should().NotBeNull();
            grn2.Lines.Single(line => line.BatchNo == "B-ANT-01").BatchId.Should().NotBeNull();

            var poReceived = await ReadOk<PurchaseOrderResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/procurement/purchase-orders/{po.Id}", buyerToken));
            poReceived.Status.Should().Be("received");
            poReceived.Lines.Should().OnlyContain(line => line.ReceivedQuantity == line.Quantity);

            // Hold released automatically once receipts cover the invoice
            var refreshedInvoice = await ReadOk<VendorInvoiceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/procurement/vendor-invoices/{invoiceA.Id}", apClerkToken));
            refreshedInvoice.Status.Should().Be("released");
            refreshedInvoice.MatchResult.Should().Be("clean");
            refreshedInvoice.GlPosted.Should().BeTrue();
            refreshedInvoice.MatchLines.Should().NotBeNull();
            refreshedInvoice.MatchLines!.Should().OnlyContain(line => line.Status == "ok");

            // Stock ledger is append-only
            await AssertStockLedgerRejectsMutationAsync();

            var centralFiberBeforeLanded = await ReadOk<List<StockOnHandRow>>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/inventory/stock?itemId={FiberItemId}&storeId={CentralStoreId}",
                storekeeperToken));
            centralFiberBeforeLanded.Should().Contain(row => row.BatchNo == "B-FIB-01" && row.Status == "unrestricted" && row.Quantity == 15m && row.Value == 187.5m);
            centralFiberBeforeLanded.Should().Contain(row => row.BatchNo == "B-FIB-02" && row.Status == "unrestricted" && row.Quantity == 5m && row.Value == 62.5m);

            // Landed cost allocation by quantity updates stock value and GL clearing
            var landed = await PostOk<LandedCostResponse>("/api/v1/procurement/landed-costs", buyerToken, new
            {
                orderId = po.Id,
                description = "Freight and customs",
                amount = 100m,
                allocationMethod = "quantity"
            });
            landed.CostNo.Should().MatchRegex(@"^LC-\d{4}-\d{6}$");
            landed.Allocations.Sum(allocation => allocation.AllocatedAmount).Should().Be(100m);
            landed.Allocations.Should().OnlyContain(allocation => allocation.AllocatedAmount > 0);
            landed.Allocations.Where(allocation => allocation.ItemId == FiberItemId).Sum(allocation => allocation.AllocatedAmount).Should().Be(90.91m);

            var centralFiberAfterLanded = await ReadOk<List<StockOnHandRow>>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/inventory/stock?itemId={FiberItemId}&storeId={CentralStoreId}",
                storekeeperToken));
            centralFiberAfterLanded.Where(row => row.Status == "unrestricted").Sum(row => row.Value).Should().Be(340.91m);

            // Price tolerance hold and release with reason
            var invoiceB = await PostOk<VendorInvoiceResponse>("/api/v1/procurement/vendor-invoices", apClerkToken, new
            {
                orderId = po.Id,
                vendorInvoiceNo = "VINV-1002",
                taxAmount = 4.05m,
                lines = new[]
                {
                    new { orderLineId = orderLineFiber.Id, quantity = 2m, unitPrice = 13.5m }
                }
            });
            invoiceB.Status.Should().Be("hold");
            invoiceB.MatchResult.Should().Be("price_variance");
            invoiceB.VarianceAmount.Should().Be(2m);
            invoiceB.HoldReason.Should().Contain("Price variance");
            invoiceB.GlPosted.Should().BeFalse();

            var releaseWithoutReason = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/vendor-invoices/{invoiceB.Id}/release", apManagerToken, new { reason = " " });
            releaseWithoutReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var releasedInvoiceB = await PostOk<VendorInvoiceResponse>($"/api/v1/procurement/vendor-invoices/{invoiceB.Id}/release", apManagerToken, new { reason = "Contract addendum approved by CFO" });
            releasedInvoiceB.Status.Should().Be("released");
            releasedInvoiceB.MatchResult.Should().Be("override");
            releasedInvoiceB.ReleaseReason.Should().Be("Contract addendum approved by CFO");
            releasedInvoiceB.GlPosted.Should().BeTrue();

            // Quantity variance hold
            var invoiceC = await PostOk<VendorInvoiceResponse>("/api/v1/procurement/vendor-invoices", apClerkToken, new
            {
                orderId = po.Id,
                vendorInvoiceNo = "VINV-1003",
                lines = new[]
                {
                    new { orderLineId = orderLineFiber.Id, quantity = 10m, unitPrice = 12.5m }
                }
            });
            invoiceC.Status.Should().Be("hold");
            invoiceC.MatchResult.Should().Be("qty_variance");
            invoiceC.GlPosted.Should().BeFalse();

            var expectedOutstanding = refreshedInvoice.TotalAmount + releasedInvoiceB.TotalAmount;
            expectedOutstanding.Should().Be(1238.55m);
            var reconciliationBeforePayment = await ReadOk<ApReconciliationResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/finance/ap-reconciliation", financeReaderToken));
            reconciliationBeforePayment.GlAccountCode.Should().Be("2100");
            reconciliationBeforePayment.GlBalance.Should().Be(expectedOutstanding);
            reconciliationBeforePayment.SubledgerBalance.Should().Be(expectedOutstanding);
            reconciliationBeforePayment.Difference.Should().Be(0m);
            reconciliationBeforePayment.InvoiceCount.Should().Be(2);

            // Payment proposal with maker-checker and payment posting
            var proposal = await PostOk<PaymentProposalResponse>("/api/v1/procurement/payment-proposals", treasuryToken, new
            {
                invoiceIds = new[] { refreshedInvoice.Id, releasedInvoiceB.Id },
                notes = "Weekly payment run"
            });
            proposal.Status.Should().Be("draft");
            proposal.ProposalNo.Should().MatchRegex(@"^PP-\d{4}-\d{6}$");
            proposal.TotalAmount.Should().Be(expectedOutstanding);
            proposal.Lines.Should().HaveCount(2);

            var duplicateProposal = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/procurement/payment-proposals", treasuryToken, new { invoiceIds = new[] { refreshedInvoice.Id } });
            duplicateProposal.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var submittedProposal = await PostOk<PaymentProposalResponse>($"/api/v1/procurement/payment-proposals/{proposal.Id}/submit", treasuryToken);
            submittedProposal.Status.Should().Be("pending");
            submittedProposal.WorkflowInstanceId.Should().NotBeNull();

            var payTooEarly = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/payment-proposals/{proposal.Id}/pay", payerToken);
            payTooEarly.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var proposalInstance = await ReadOk<WorkflowInstanceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/workflow-instances/{submittedProposal.WorkflowInstanceId}", treasuryToken));
            var proposalTask = proposalInstance.Tasks.Single(task => task.Status == "open");
            var selfPaymentApprove = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/approvals/{proposalTask.Id}/approve", treasuryToken, new { reason = "self" });
            selfPaymentApprove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(selfPaymentApprove), ErrorCodes.DutyConflict, 403);

            await ApproveOpenTasksAsync(payerToken, submittedProposal.WorkflowInstanceId!.Value, "Payment run approved");
            var paidProposal = await PostOk<PaymentProposalResponse>($"/api/v1/procurement/payment-proposals/{proposal.Id}/pay", payerToken);
            paidProposal.Status.Should().Be("paid");
            paidProposal.PaidAt.Should().NotBeNull();

            var payments = await ReadOk<List<PaymentResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/procurement/payments", treasuryToken));
            var runPayments = payments.Where(payment => payment.ProposalId == proposal.Id).ToList();
            runPayments.Should().HaveCount(2);
            runPayments.Should().Contain(payment => payment.InvoiceId == refreshedInvoice.Id && payment.Amount == refreshedInvoice.TotalAmount);
            runPayments.Should().Contain(payment => payment.InvoiceId == releasedInvoiceB.Id && payment.Amount == releasedInvoiceB.TotalAmount);
            runPayments.Should().OnlyContain(payment => payment.PaymentNo.StartsWith("PAY-"));

            var invoicesAfterPayment = await ReadOk<List<VendorInvoiceResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/procurement/vendor-invoices", treasuryToken));
            invoicesAfterPayment.Single(invoice => invoice.Id == refreshedInvoice.Id).Status.Should().Be("paid");
            invoicesAfterPayment.Single(invoice => invoice.Id == releasedInvoiceB.Id).Status.Should().Be("paid");
            invoicesAfterPayment.Single(invoice => invoice.Id == invoiceC.Id).Status.Should().Be("hold");

            var reconciliationAfterPayment = await ReadOk<ApReconciliationResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/finance/ap-reconciliation", financeReaderToken));
            reconciliationAfterPayment.Difference.Should().Be(0m);
            reconciliationAfterPayment.GlBalance.Should().Be(0m);
            reconciliationAfterPayment.SubledgerBalance.Should().Be(0m);
            reconciliationAfterPayment.InvoiceCount.Should().Be(0);

            // Inventory: FEFO issue, status change, transfer with scan and duty checks, cycle count adjustment
            var trialBeforeIssue = await ReadOk<TrialBalanceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/finance/trial-balance?year={year}", financeReaderToken));
            var inventoryDebitBeforeIssue = trialBeforeIssue.Rows.SingleOrDefault(row => row.AccountCode == "1300")?.Debit ?? 0m;
            var consumptionDebitBeforeIssue = trialBeforeIssue.Rows.SingleOrDefault(row => row.AccountCode == "5100")?.Debit ?? 0m;
            var issue = await PostOk<IssueStockResponse>("/api/v1/inventory/issues", stockClerkToken, new
            {
                itemId = FiberItemId,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                quantity = 6m,
                mode = "fefo",
                costCentre = "CC-OPS",
                notes = "Site 42 consumption"
            });
            issue.IssueNo.Should().MatchRegex(@"^ISS-\d{4}-\d{6}$");
            issue.Lines.Should().HaveCount(2);
            issue.Lines[0].BatchNo.Should().Be("B-FIB-02");
            issue.Lines[0].Quantity.Should().Be(5m);
            issue.Lines[1].BatchNo.Should().Be("B-FIB-01");
            issue.Lines[1].Quantity.Should().Be(1m);
            issue.TotalCost.Should().Be(issue.Lines.Sum(line => line.Cost));
            issue.TotalCost.Should().BeGreaterThan(100m);
            issue.JournalId.Should().NotBeNull();

            var statusChange = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/inventory/status-change", stockClerkToken, new
            {
                itemId = FiberItemId,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                batchId = batchFib01Id,
                fromStatus = "unrestricted",
                toStatus = "qc_hold",
                quantity = 2m,
                reason = "Damaged cartons awaiting inspection"
            });
            statusChange.StatusCode.Should().Be(HttpStatusCode.NoContent);

            var stockAfterStatus = await ReadOk<List<StockOnHandRow>>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/inventory/stock?itemId={FiberItemId}&storeId={CentralStoreId}",
                stockClerkToken));
            stockAfterStatus.Should().Contain(row => row.BatchNo == "B-FIB-01" && row.Status == "unrestricted" && row.Quantity == 12m);
            stockAfterStatus.Should().Contain(row => row.BatchNo == "B-FIB-01" && row.Status == "qc_hold" && row.Quantity == 2m);

            var transfer = await PostOk<TransferResponse>("/api/v1/inventory/transfers", stockClerkToken, new
            {
                itemId = FiberItemId,
                batchId = batchFib01Id,
                fromStoreId = CentralStoreId,
                fromBinId = CentralBinA1Id,
                toStoreId = FieldStoreId,
                toBinId = FieldBinF1Id,
                quantity = 4m,
                scanCode = "ITM-1000",
                reason = "Field team replenishment"
            });
            transfer.Status.Should().Be("pending");
            transfer.TransferNo.Should().MatchRegex(@"^TRF-\d{4}-\d{6}$");

            var selfApproveTransfer = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/inventory/transfers/{transfer.Id}/approve", stockClerkToken);
            selfApproveTransfer.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(selfApproveTransfer), ErrorCodes.DutyConflict, 403);

            var badTransfer = await PostOk<TransferResponse>("/api/v1/inventory/transfers", stockClerkToken, new
            {
                itemId = FiberItemId,
                fromStoreId = CentralStoreId,
                fromBinId = CentralBinA1Id,
                toStoreId = FieldStoreId,
                toBinId = FieldBinF1Id,
                quantity = 1m,
                scanCode = "WRONG-SCAN"
            });
            var badTransferApprove = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/inventory/transfers/{badTransfer.Id}/approve", stockApproverToken);
            badTransferApprove.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(badTransferApprove)).GetProperty("detail").GetString().Should().Contain("does not match");

            var approvedTransfer = await PostOk<TransferResponse>($"/api/v1/inventory/transfers/{transfer.Id}/approve", stockApproverToken);
            approvedTransfer.Status.Should().Be("completed");
            approvedTransfer.ApprovedAt.Should().NotBeNull();

            var fieldStock = await ReadOk<List<StockOnHandRow>>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/inventory/stock?itemId={FiberItemId}&storeId={FieldStoreId}",
                stockApproverToken));
            fieldStock.Should().Contain(row => row.BinCode == "BIN-F1" && row.BatchNo == "B-FIB-01" && row.Status == "unrestricted" && row.Quantity == 4m);

            var createdCount = await PostOk<List<CycleCountResponse>>("/api/v1/inventory/cycle-counts", stockClerkToken, new
            {
                itemId = FiberItemId,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                countedQuantity = 7m
            });
            var cycleCount = createdCount.First();
            cycleCount.CountNo.Should().MatchRegex(@"^CNT-\d{4}-\d{6}$");
            cycleCount.Status.Should().Be("counted");
            cycleCount.SystemQuantity.Should().Be(8m);
            cycleCount.CountedQuantity.Should().Be(7m);
            cycleCount.Variance.Should().Be(-1m);

            var selfCountApprove = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/inventory/cycle-counts/{cycleCount.Id}/approve-adjustment", stockClerkToken, new { reason = "self" });
            selfCountApprove.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            TestApi.ShouldBeProblem(await TestApi.ReadProblemAsync(selfCountApprove), ErrorCodes.DutyConflict, 403);

            var approvedCounts = await ReadOk<List<CycleCountResponse>>(TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/inventory/cycle-counts/{cycleCount.Id}/approve-adjustment", stockApproverToken, new { reason = "Shrink confirmed by supervisor" }));
            var adjustedCount = approvedCounts.Single(count => count.Id == cycleCount.Id);
            adjustedCount.Status.Should().Be("adjusted");
            adjustedCount.Reason.Should().Be("Shrink confirmed by supervisor");

            var stockAfterCount = await ReadOk<List<StockOnHandRow>>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/inventory/stock?itemId={FiberItemId}&storeId={CentralStoreId}",
                stockClerkToken));
            stockAfterCount.Should().Contain(row => row.BatchNo == "B-FIB-01" && row.Status == "unrestricted" && row.Quantity == 7m);

            // Replenishment suggestions, alerts and draft requisition from replenishment
            var suggestions = await ReadOk<List<ReplenishmentSuggestion>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/inventory/replenishment", stockClerkToken));
            suggestions.Should().Contain(suggestion => suggestion.ItemId == FiberItemId && suggestion.OnHand == 11m && suggestion.SuggestedQuantity == 189m);
            suggestions.Should().Contain(suggestion => suggestion.ItemId == ToolKitItemId && suggestion.OnHand == 0m && suggestion.SuggestedQuantity == 10m && suggestion.EstimatedCost == 1500m);

            var alerts = await ReadOk<List<InventoryAlertResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/inventory/alerts?type=min", stockClerkToken));
            alerts.Should().Contain(alert => alert.ItemId == ToolKitItemId && alert.Type == "min" && alert.Severity == "critical");

            var replenishmentPr = await PostOk<PurchaseRequestResponse>("/api/v1/procurement/purchase-requests/from-replenishment", stockClerkToken, new
            {
                costCentre = "CC-OPS",
                accountCode = "6100",
                itemIds = new[] { ToolKitItemId }
            });
            replenishmentPr.Status.Should().Be("draft");
            replenishmentPr.AttachmentName.Should().BeNull();
            replenishmentPr.TotalAmount.Should().Be(1500m);
            replenishmentPr.Lines.Should().ContainSingle(line => line.ItemId == ToolKitItemId && line.Quantity == 10m && line.UnitPrice == 150m);

            var submitDraft = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/procurement/purchase-requests/{replenishmentPr.Id}/submit", stockClerkToken);
            submitDraft.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var attachReplenishment = await PostOk<PurchaseRequestResponse>($"/api/v1/procurement/purchase-requests/{replenishmentPr.Id}/attachment", stockClerkToken, new { attachmentName = "supplier-quote.pdf" });
            attachReplenishment.AttachmentName.Should().Be("supplier-quote.pdf");
            var submittedReplenishment = await PostOk<PurchaseRequestResponse>($"/api/v1/procurement/purchase-requests/{replenishmentPr.Id}/submit", stockClerkToken);
            await ApproveOpenTasksAsync(managerToken, submittedReplenishment.WorkflowInstanceId!.Value);
            var finalRequests = await ReadOk<List<PurchaseRequestResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/procurement/purchase-requests", buyerToken));
            finalRequests.Single(request => request.Id == replenishmentPr.Id).Status.Should().Be("approved");

            // Finance: journals, trial balance, masters, budgets and period lock
            var journals = await ReadOk<List<JournalResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/finance/journals?take=200", financeReaderToken));
            journals.Should().OnlyContain(journal => journal.TotalDebit == journal.TotalCredit);
            journals.Select(journal => journal.SourceType).Distinct().Should().Contain(["grn_accrual", "landed_cost", "vendor_invoice", "payment", "stock_issue", "inventory_adjustment"]);
            var paymentJournal = journals.Single(journal => journal.SourceType == "payment" && journal.SourceId == proposal.Id);
            paymentJournal.Lines.Should().Contain(line => line.AccountCode == "2100" && line.Debit == expectedOutstanding);
            paymentJournal.Lines.Should().Contain(line => line.AccountCode == "1000" && line.Credit == expectedOutstanding);
            var landedJournal = journals.Single(journal => journal.SourceType == "landed_cost" && journal.SourceId == landed.Id);
            landedJournal.Lines.Should().Contain(line => line.AccountCode == "1300" && line.CostCentre == "CC-OPS" && line.Debit == 100m);
            landedJournal.Lines.Should().Contain(line => line.AccountCode == "2160" && line.Credit == 100m);

            var trial = await ReadOk<TrialBalanceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/finance/trial-balance?year={year}", financeReaderToken));
            trial.Balanced.Should().BeTrue();
            trial.TotalDebit.Should().Be(trial.TotalCredit);
            trial.Rows.Should().Contain(row => row.AccountCode == "1300" && row.Debit == inventoryDebitBeforeIssue && row.Credit > 0m);
            trial.Rows.Should().Contain(row => row.AccountCode == "2100" && row.Debit == expectedOutstanding && row.Credit == expectedOutstanding && row.Balance == 0m);
            trial.Rows.Should().Contain(row => row.AccountCode == "5100" && row.Debit == consumptionDebitBeforeIssue + issue.TotalCost);
            trial.Rows.Should().Contain(row => row.AccountCode == "5200" && row.Debit > 0m);
            trial.Rows.Should().Contain(row => row.AccountCode == "2160" && row.Credit == 100m);

            var accounts = await ReadOk<List<AccountResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/finance/accounts", financeReaderToken));
            accounts.Select(account => account.Code).Should().Contain(["1000", "1300", "1400", "2100", "2150", "2160", "5100", "5200", "6100"]);
            var taxRules = await ReadOk<List<TaxRuleResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/finance/tax-rules", financeReaderToken));
            taxRules.Should().Contain(rule => rule.Code == "VAT15" && rule.RatePercent == 15m);

            var createdAccount = await PostOk<AccountResponse>("/api/v1/finance/accounts", financeAdminToken, new { code = "7100", name = "Travel & Entertainment", type = "expense" });
            createdAccount.IsActive.Should().BeTrue();
            var duplicateAccount = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/finance/accounts", financeAdminToken, new { code = "7100", name = "Duplicate", type = "expense" });
            duplicateAccount.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var createdTaxRule = await PostOk<TaxRuleResponse>("/api/v1/finance/tax-rules", financeAdminToken, new { code = "VAT5", name = "Reduced VAT 5%", ratePercent = 5m });
            createdTaxRule.RatePercent.Should().Be(5m);

            var createdBudget = await PostOk<BudgetResponse>("/api/v1/finance/budgets", financeAdminToken, new { fiscalYear = year, costCentre = "cc-test", accountCode = "6100", amount = 500m });
            createdBudget.CostCentre.Should().Be("CC-TEST");
            createdBudget.AccountCode.Should().Be("6100");
            createdBudget.Amount.Should().Be(500m);
            var budgets = await ReadOk<List<BudgetResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/finance/budget-vs-actual?fiscalYear={year}", financeReaderToken));
            budgets.Should().Contain(budget => budget.CostCentre == "CC-TEST" && budget.AccountCode == "6100" && budget.Amount == 500m && budget.Actual == 0m && budget.Variance == 500m);

            var testBudget = await ReadOk<BudgetAvailabilityResponse>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/procurement/budget-availability?costCentre=CC-TEST&accountCode=6100&fiscalYear={year}",
                buyerToken));
            testBudget.HasBudget.Should().BeTrue();
            testBudget.Available.Should().Be(500m);

            var forbiddenFinance = await TestApi.SendAsync(fixture, HttpMethod.Get, "/api/v1/finance/accounts", managerToken);
            forbiddenFinance.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            var forbiddenTrialBalance = await TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/finance/trial-balance?year={year}", stockClerkToken);
            forbiddenTrialBalance.StatusCode.Should().Be(HttpStatusCode.Forbidden);

            var periods = await ReadOk<List<PeriodResponse>>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/finance/periods?year={year}", financeReaderToken));
            periods.Should().HaveCount(12);
            var currentPeriod = periods.Single(period => period.Month == DateTimeOffset.UtcNow.Month);
            currentPeriod.Status.Should().Be("open");

            var closeNoReason = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/finance/periods/{currentPeriod.Id}/close", financeAdminToken, new { reason = " " });
            closeNoReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var closedPeriod = await PostOk<PeriodResponse>($"/api/v1/finance/periods/{currentPeriod.Id}/close", financeAdminToken, new { reason = "Month-end close" });
            closedPeriod.Status.Should().Be("closed");
            closedPeriod.CloseReason.Should().Be("Month-end close");

            var blockedIssue = await TestApi.SendAsync(fixture, HttpMethod.Post, "/api/v1/inventory/issues", stockClerkToken, new
            {
                itemId = FiberItemId,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                quantity = 1m,
                mode = "fifo",
                costCentre = "CC-OPS"
            });
            blockedIssue.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await TestApi.ReadProblemAsync(blockedIssue)).GetProperty("detail").GetString().Should().Contain("closed for posting");

            var stockAfterBlockedIssue = await ReadOk<List<StockOnHandRow>>(TestApi.SendAsync(
                fixture,
                HttpMethod.Get,
                $"/api/v1/inventory/stock?itemId={FiberItemId}&storeId={CentralStoreId}",
                stockClerkToken));
            stockAfterBlockedIssue.Should().Contain(row => row.BatchNo == "B-FIB-01" && row.Status == "unrestricted" && row.Quantity == 7m);

            var reopenedPeriod = await PostOk<PeriodResponse>($"/api/v1/finance/periods/{currentPeriod.Id}/reopen", financeAdminToken, new { reason = "Accrual correction" });
            reopenedPeriod.Status.Should().Be("open");

            var issueAfterReopen = await PostOk<IssueStockResponse>("/api/v1/inventory/issues", stockClerkToken, new
            {
                itemId = FiberItemId,
                storeId = CentralStoreId,
                binId = CentralBinA1Id,
                quantity = 1m,
                mode = "fifo",
                costCentre = "CC-OPS",
                notes = "Post-reopen issue"
            });
            issueAfterReopen.TotalCost.Should().BeGreaterThan(0m);
        }
        finally
        {
            foreach (var user in new[] { buyer, manager, poConfirmer, storekeeper, apClerk, apManager, treasury, payer, stockClerk, stockApprover, financeReader, financeAdmin })
            {
                await TestApi.CleanupUserAsync(fixture, user);
            }
        }
    }

    [Fact]
    public async Task Ledger_rejects_unbalanced_and_unknown_account_journals()
    {
        await fixture.WithDbAsync(async (_, services) =>
        {
            var ledger = services.GetRequiredService<LedgerService>();
            var unbalanced = async () => await ledger.PostAsync(new JournalPostingRequest(
                DateTimeOffset.UtcNow,
                "manual",
                null,
                "TEST",
                "Unbalanced journal",
                [
                    new JournalPostingLine("1300", null, "Debit", 100m, 0m),
                    new JournalPostingLine("1000", null, "Credit", 0m, 90m)
                ]));
            await unbalanced.Should().ThrowAsync<AppException>().WithMessage("*not balanced*");

            var unknownAccount = async () => await ledger.PostAsync(new JournalPostingRequest(
                DateTimeOffset.UtcNow,
                "manual",
                null,
                "TEST",
                "Unknown account",
                [
                    new JournalPostingLine("9999", null, "Debit", 100m, 0m),
                    new JournalPostingLine("1000", null, "Credit", 0m, 100m)
                ]));
            await unknownAccount.Should().ThrowAsync<AppException>().WithMessage("*Unknown or inactive GL account*");

            var doubleSided = async () => await ledger.PostAsync(new JournalPostingRequest(
                DateTimeOffset.UtcNow,
                "manual",
                null,
                "TEST",
                "Double sided line",
                [
                    new JournalPostingLine("1300", null, "Both", 100m, 100m)
                ]));
            await doubleSided.Should().ThrowAsync<AppException>().WithMessage("*either a positive debit or a positive credit*");
            return 0;
        });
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

    private async Task<T> PostOk<T>(string url, string accessToken, object? body = null) =>
        await ReadOk<T>(TestApi.SendAsync(fixture, HttpMethod.Post, url, accessToken, body));

    private async Task ApproveOpenTasksAsync(string approverToken, Guid instanceId, string reason = "Approved")
    {
        var instance = await ReadOk<WorkflowInstanceResponse>(TestApi.SendAsync(fixture, HttpMethod.Get, $"/api/v1/workflow-instances/{instanceId}", approverToken));
        instance.Status.Should().Be("pending");
        foreach (var task in instance.Tasks.Where(task => task.Status == "open").ToList())
        {
            var response = await TestApi.SendAsync(fixture, HttpMethod.Post, $"/api/v1/approvals/{task.Id}/approve", approverToken, new { reason });
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        }
    }

    private async Task AssertStockLedgerRejectsMutationAsync()
    {
        await fixture.WithDbAsync(async (db, _) =>
        {
            await using var connection = db.Database.GetDbConnection();
            await connection.OpenAsync();
            foreach (var sql in new[] { "UPDATE inventory.stock_ledger_entries SET quantity = quantity", "DELETE FROM inventory.stock_ledger_entries", "TRUNCATE inventory.stock_ledger_entries" })
            {
                await using var command = connection.CreateCommand();
                command.CommandText = sql;
                var execute = async () => await command.ExecuteNonQueryAsync();
                await execute.Should().ThrowAsync<PostgresException>().Where(exception => exception.SqlState == "42501");
            }

            return 0;
        });
    }
}
