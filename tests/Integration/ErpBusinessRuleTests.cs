using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Iam.Entities;
using Santechture.Modules.Inventory.Contracts;
using Santechture.Modules.Inventory.Entities;
using Santechture.Modules.Inventory.Services;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;
using Xunit;

namespace Santechture.Tests.Integration;

/// <summary>
/// ERP business-rule regression tests: anti-overselling, transaction atomicity,
/// state-machine rejection, document-number uniqueness, negative-stock rejection
/// and approval bypass. These lock in rules whose failure corrupts money or stock.
/// </summary>
[Collection("api")]
public sealed class ErpBusinessRuleTests(ApiFixture fixture)
{
    private static AppException ShouldThrowAppException(Action action, string? expectedCode = null)
    {
        var exception = Record.Exception(action);
        exception.Should().BeOfType<AppException>("the business rule must be rejected server-side");
        var appException = (AppException)exception!;
        if (expectedCode is not null)
        {
            appException.Code.Should().Be(expectedCode);
        }

        return appException;
    }

    private static async Task<decimal> OnHandAsync(SantechtureDbContext db, Guid itemId, Guid storeId, Guid binId, CancellationToken cancellationToken = default) =>
        await db.Set<StockLedgerEntry>().AsNoTracking()
            .Where(entry => entry.ItemId == itemId && entry.StoreId == storeId && entry.BinId == binId)
            .SumAsync(entry => entry.Quantity, cancellationToken);

    [Fact]
    public async Task Anti_overselling_issue_rejects_when_quantity_exceeds_stock()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var stock = services.GetRequiredService<StockService>();
            var item = await db.Set<Item>().AsNoTracking().FirstAsync();
            var store = await db.Set<Store>().AsNoTracking().FirstAsync();
            var bin = await db.Set<Bin>().AsNoTracking().FirstAsync(bin => bin.StoreId == store.Id);

            var before = await OnHandAsync(db, item.Id, store.Id, bin.Id);
            await stock.ReceiveAsync(new StockReceiptRequest(
                item.Id, store.Id, bin.Id, null, null, 100m, 10m, "unrestricted",
                "erp_test", null, "ERPT-IN-1", "anti-oversell audit", null));
            var afterReceive = await OnHandAsync(db, item.Id, store.Id, bin.Id);
            (afterReceive - before).Should().Be(100m, "receiving 100 must add exactly 100 to the on-hand balance");

            ShouldThrowAppException(
                () => stock.IssueAsync(new IssueStockRequest(item.Id, store.Id, bin.Id, 200m, null, null, null), Guid.CreateVersion7()).GetAwaiter().GetResult(),
                ErrorCodes.ValidationFailed);

            var afterFailedIssue = await OnHandAsync(db, item.Id, store.Id, bin.Id);
            (afterFailedIssue - before).Should().Be(100m, "a failed issue must not change the on-hand balance (anti-overselling)");

            var issue = await stock.IssueAsync(new IssueStockRequest(item.Id, store.Id, bin.Id, 30m, null, null, null), Guid.CreateVersion7());
            issue.Lines.Sum(line => line.Quantity).Should().Be(30m, "a successful issue must consume exactly the requested quantity");
            issue.TotalCost.Should().BeGreaterThan(0m, "FIFO issue must carry a positive cost");
            var afterIssue = await OnHandAsync(db, item.Id, store.Id, bin.Id);
            (afterIssue - before).Should().Be(70m, "issuing 30 from 100 must leave exactly 70 on hand");
            return 0;
        });
    }

    [Fact]
    public async Task Closed_period_issue_rolls_back_stock_and_ledger()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var stock = services.GetRequiredService<StockService>();
            var item = await db.Set<Item>().AsNoTracking().FirstAsync();
            var store = await db.Set<Store>().AsNoTracking().FirstAsync();
            var bin = await db.Set<Bin>().AsNoTracking().FirstAsync(bin => bin.StoreId == store.Id);

            var before = await OnHandAsync(db, item.Id, store.Id, bin.Id);
            await stock.ReceiveAsync(new StockReceiptRequest(
                item.Id, store.Id, bin.Id, null, null, 10m, 5m, "unrestricted",
                "erp_test", null, "ERPT-IN-2", "atomicity audit", null));
            var afterReceive = await OnHandAsync(db, item.Id, store.Id, bin.Id);
            (afterReceive - before).Should().Be(10m);

            var now = DateTimeOffset.UtcNow;
            var period = await db.Set<FiscalPeriod>()
                .SingleOrDefaultAsync(period => period.Year == now.Year && period.Month == now.Month);
            if (period is null)
            {
                period = new FiscalPeriod { Year = now.Year, Month = now.Month, Status = "open" };
                db.Set<FiscalPeriod>().Add(period);
                await db.SaveChangesAsync();
            }

            period.Status = "closed";
            period.ClosedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();

            try
            {
                ShouldThrowAppException(
                    () => stock.IssueAsync(new IssueStockRequest(item.Id, store.Id, bin.Id, 1m, null, null, null), Guid.CreateVersion7()).GetAwaiter().GetResult(),
                    ErrorCodes.ValidationFailed);

                var afterFailedIssue = await OnHandAsync(db, item.Id, store.Id, bin.Id);
                (afterFailedIssue - before).Should().Be(10m, "a failed issue with a closed period must roll back both stock AND ledger (no partial commit)");
            }
            finally
            {
                period.Status = "open";
                period.ClosedAt = null;
                await db.SaveChangesAsync();
            }

            return 0;
        });
    }

    [Fact]
    public async Task Cycle_count_state_machine_and_maker_checker_are_enforced()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var stock = services.GetRequiredService<StockService>();
            var item = await db.Set<Item>().AsNoTracking().FirstAsync();
            var store = await db.Set<Store>().AsNoTracking().FirstAsync();
            var bin = await db.Set<Bin>().AsNoTracking().FirstAsync(bin => bin.StoreId == store.Id);
            var counter = Guid.CreateVersion7();
            var approver = Guid.CreateVersion7();

            var count = await stock.CreateCycleCountAsync(
                new CreateCycleCountRequest(item.Id, null, store.Id, bin.Id, 0m), counter);
            count.CountNo.Should().NotBeNullOrWhiteSpace();
            count.Status.Should().Be("counted");

            // Rule: the counter cannot approve their own adjustment (maker-checker).
            ShouldThrowAppException(
                () => stock.ApproveCycleCountAsync(count.Id, "audit", counter).GetAwaiter().GetResult(),
                ErrorCodes.DutyConflict);

            // Rule: approval is legal for an independent approver exactly once.
            await stock.ApproveCycleCountAsync(count.Id, "audit", approver);

            // Rule: state machine - a second approval on the same count must be rejected.
            ShouldThrowAppException(
                () => stock.ApproveCycleCountAsync(count.Id, "audit", approver).GetAwaiter().GetResult(),
                ErrorCodes.ValidationFailed);
            return 0;
        });
    }

    [Fact]
    public async Task Document_numbers_are_unique_and_sequential()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var numbers = services.GetRequiredService<DocumentNumberService>();
            var first = await numbers.NextAsync("ERPT");
            var second = await numbers.NextAsync("ERPT");
            first.Should().NotBe(second, "two documents of the same type must never share a number");
            var firstSeq = long.Parse(first[(first.LastIndexOf('-') + 1)..]);
            var secondSeq = long.Parse(second[(second.LastIndexOf('-') + 1)..]);
            secondSeq.Should().Be(firstSeq + 1, "the suffix must increment by exactly one per document");

            var stock = services.GetRequiredService<StockService>();
            var item = await db.Set<Item>().AsNoTracking().FirstAsync();
            var store = await db.Set<Store>().AsNoTracking().FirstAsync();
            var bin = await db.Set<Bin>().AsNoTracking().FirstAsync(bin => bin.StoreId == store.Id);
            var countA = await stock.CreateCycleCountAsync(new CreateCycleCountRequest(item.Id, null, store.Id, bin.Id, 0m), Guid.CreateVersion7());
            var countB = await stock.CreateCycleCountAsync(new CreateCycleCountRequest(item.Id, null, store.Id, bin.Id, 0m), Guid.CreateVersion7());
            countA.CountNo.Should().NotBe(countB.CountNo, "two cycle counts must have distinct document numbers");
            return 0;
        });
    }

    [Fact]
    public async Task Negative_counted_quantity_is_rejected()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var stock = services.GetRequiredService<StockService>();
            var item = await db.Set<Item>().AsNoTracking().FirstAsync();
            var store = await db.Set<Store>().AsNoTracking().FirstAsync();
            var bin = await db.Set<Bin>().AsNoTracking().FirstAsync(bin => bin.StoreId == store.Id);

            ShouldThrowAppException(
                () => stock.CreateCycleCountAsync(new CreateCycleCountRequest(item.Id, null, store.Id, bin.Id, -1m), Guid.CreateVersion7()).GetAwaiter().GetResult(),
                ErrorCodes.ValidationFailed);
            return 0;
        });
    }

    [Fact]
    public async Task Workflow_requester_cannot_approve_their_own_request()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var workflow = services.GetRequiredService<WorkflowService>();
            var requester = Guid.CreateVersion7();
            db.Set<User>().Add(new User
            {
                Id = requester,
                Email = $"erp-audit-{requester:N}@santechture.local",
                FullName = "ERP Audit Requester",
                PasswordHash = "not-used-in-this-test",
                PasswordChangedAt = DateTimeOffset.UtcNow,
                IsActive = true
            });
            await db.SaveChangesAsync();
            var instance = await workflow.SubmitAsync(
                new SubmitWorkflowRequest(
                    "purchase-requisition",
                    "ERP approval bypass test",
                    "WF",
                    new Dictionary<string, JsonElement> { ["amount"] = JsonSerializer.SerializeToElement(1m) }),
                requester,
                default);
            var task = instance.Tasks.Single(candidate => candidate.Status == "open");

            // Rule: the requester cannot approve their own request, even with direct service access.
            ShouldThrowAppException(
                () => workflow.ActAsync(task.Id, "approve", requester, [], null, default).GetAwaiter().GetResult(),
                ErrorCodes.DutyConflict);
            return 0;
        });
    }
}
