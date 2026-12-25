using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Finance.Entities;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Procurement.Services;
using Santechture.Modules.Trace.Contracts;
using Santechture.Modules.Trace.Entities;
using Santechture.Modules.Trace.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Xunit;

namespace Santechture.Tests.Integration;

/// <summary>
/// Record-level authorization regression tests: cross-user document actions (PR/PO) must be rejected
/// and API-key scan devices cannot spoof their identity through the payload.
/// </summary>
[Collection("api")]
public sealed class AuthorizationOwnershipTests(ApiFixture fixture)
{
    private static void ShouldBeForbidden(Action action)
    {
        var exception = Record.Exception(action);
        exception.Should().BeOfType<AppException>("cross-user document actions must be rejected server-side");
        ((AppException)exception!).Code.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task Requisition_cross_user_actions_are_rejected()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var requisitions = services.GetRequiredService<RequisitionService>();
            var owner = Guid.CreateVersion7();
            var outsider = Guid.CreateVersion7();
            var item = await db.Set<Modules.Inventory.Entities.Item>().AsNoTracking().FirstAsync();
            var account = await db.Set<Account>().AsNoTracking().FirstAsync();

            var request = new PurchaseRequest
            {
                PrNo = $"PRT-{Guid.CreateVersion7():N}",
                Title = "Ownership audit requisition",
                CostCentre = "audit",
                AccountId = account.Id,
                Status = "draft",
                RequestedBy = owner,
                Lines = [new PurchaseRequestLine { ItemId = item.Id, Quantity = 1m, UnitPrice = 10m }]
            };
            db.Set<PurchaseRequest>().Add(request);
            await db.SaveChangesAsync();

            var attach = await requisitions.AttachAsync(request.Id, new AttachRequisitionRequest("audit.pdf"), owner);
            attach.Id.Should().Be(request.Id);

            ShouldBeForbidden(() => requisitions.AttachAsync(request.Id, new AttachRequisitionRequest("evil.pdf"), outsider).GetAwaiter().GetResult());
            ShouldBeForbidden(() => requisitions.SubmitAsync(request.Id, outsider).GetAwaiter().GetResult());
            ShouldBeForbidden(() => requisitions.CancelAsync(request.Id, outsider).GetAwaiter().GetResult());

            var cancelled = await requisitions.CancelAsync(request.Id, owner);
            var effectiveStatus = await db.Set<PurchaseRequest>().AsNoTracking().Where(item => item.Id == request.Id).Select(item => item.Status).FirstAsync();
            effectiveStatus.Should().Be("cancelled", "the owner can still cancel their own draft");
            cancelled.Id.Should().Be(request.Id);
            return 0;
        });
    }

    [Fact]
    public async Task Purchase_order_cross_user_actions_are_rejected()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var orders = services.GetRequiredService<PurchaseOrderService>();
            var owner = Guid.CreateVersion7();
            var outsider = Guid.CreateVersion7();
            var item = await db.Set<Modules.Inventory.Entities.Item>().AsNoTracking().FirstAsync();
            var account = await db.Set<Account>().AsNoTracking().FirstAsync();
            var vendor = await db.Set<Vendor>().AsNoTracking().FirstAsync();

            var order = new PurchaseOrder
            {
                PoNo = $"POT-{Guid.CreateVersion7():N}",
                VendorId = vendor.Id,
                AccountId = account.Id,
                Status = "draft",
                RequestedBy = owner,
                TotalAmount = 10m,
                Lines = [new PurchaseOrderLine { ItemId = item.Id, Quantity = 1m, UnitPrice = 10m }]
            };
            db.Set<PurchaseOrder>().Add(order);
            await db.SaveChangesAsync();

            ShouldBeForbidden(() => orders.SubmitAsync(order.Id, outsider).GetAwaiter().GetResult());
            ShouldBeForbidden(() => orders.CancelAsync(order.Id, outsider).GetAwaiter().GetResult());
            ShouldBeForbidden(() => orders.CloseAsync(order.Id, outsider).GetAwaiter().GetResult());

            var cancelled = await orders.CancelAsync(order.Id, owner);
            cancelled.Id.Should().Be(order.Id);
            return 0;
        });
    }

    [Fact]
    public async Task Scan_device_identity_cannot_be_spoofed_by_api_key_clients()
    {
        await fixture.EnsureSeededAsync();
        await fixture.WithDbAsync(async (db, services) =>
        {
            var trace = services.GetRequiredService<TraceService>();
            const string authenticatedDevice = "apikey:demo-device-key";
            const string idempotencyKey = "authz-scan-spoof-0001";

            // Unknown unit -> the scan fails but persists a TraceException carrying the RESOLVED device identity.
            var exception = Record.Exception(() => trace.ScanAsync(
                new ScanRequest("NO-SUCH-SERIAL", "RECEIVING", "in", null, "FORGED-DEVICE-ID", null, null),
                idempotencyKey,
                authenticatedDevice,
                operatorId: null,
                deviceIdFromApiKey: true).GetAwaiter().GetResult());
            exception.Should().BeOfType<AppException>();
            ((AppException)exception!).Code.Should().Be(ErrorCodes.TraceUnknownUnit);

            var extension = ((AppException)exception).Extensions!["exceptionNo"]!.ToString();
            var traceException = await db.Set<TraceException>().AsNoTracking().SingleAsync(item => item.ExceptionNo == extension);
            traceException.DeviceId.Should().Be(authenticatedDevice, "the authenticated API-key identity must win over the client-supplied DeviceId");
            return 0;
        });
    }
}
