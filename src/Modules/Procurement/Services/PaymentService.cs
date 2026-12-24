using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Services;
using Santechture.Modules.Procurement.Contracts;
using Santechture.Modules.Procurement.Entities;
using Santechture.Modules.Workflow.Contracts;
using Santechture.Modules.Workflow.Services;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Procurement.Services;

public sealed class PaymentService(
    SantechtureDbContext db,
    DocumentNumberService numbers,
    WorkflowService workflow,
    LedgerService ledger)
{
    public async Task<List<PaymentProposalResponse>> ListProposalsAsync(CancellationToken cancellationToken = default)
    {
        var proposals = await db.Set<PaymentProposal>().AsNoTracking()
            .Include(proposal => proposal.Lines)
            .OrderByDescending(proposal => proposal.CreatedAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        return await MapProposalsAsync(proposals, cancellationToken);
    }

    public async Task<List<PaymentResponse>> ListPaymentsAsync(CancellationToken cancellationToken = default)
    {
        var payments = await db.Set<Payment>().AsNoTracking()
            .OrderByDescending(payment => payment.PaidAt)
            .Take(200)
            .ToListAsync(cancellationToken);
        var invoiceIds = payments.Select(payment => payment.InvoiceId).Distinct().ToList();
        var invoices = await db.Set<VendorInvoice>().AsNoTracking().Where(invoice => invoiceIds.Contains(invoice.Id)).ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
        var vendorIds = payments.Select(payment => payment.VendorId).Distinct().ToList();
        var vendors = await db.Set<Vendor>().AsNoTracking().Where(vendor => vendorIds.Contains(vendor.Id)).ToDictionaryAsync(vendor => vendor.Id, cancellationToken);
        return payments.Select(payment => new PaymentResponse(
            payment.Id,
            payment.PaymentNo,
            payment.ProposalId,
            payment.ProposalNo,
            payment.InvoiceId,
            invoices.GetValueOrDefault(payment.InvoiceId)?.InvoiceNo ?? "?",
            payment.VendorId,
            vendors.GetValueOrDefault(payment.VendorId)?.Name ?? "?",
            payment.Amount,
            payment.PaidAt)).ToList();
    }

    public async Task<PaymentProposalResponse> CreateProposalAsync(CreatePaymentProposalRequest request, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (request.InvoiceIds is null || request.InvoiceIds.Count == 0)
        {
            throw AppException.Validation("Select at least one released invoice for the payment proposal.");
        }

        var invoiceIds = request.InvoiceIds.Distinct().ToList();
        var invoices = await db.Set<VendorInvoice>()
            .Where(invoice => invoiceIds.Contains(invoice.Id))
            .ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
        if (invoices.Count != invoiceIds.Count)
        {
            throw AppException.Validation("One or more invoices were not found.");
        }

        foreach (var invoiceId in invoiceIds)
        {
            var invoice = invoices[invoiceId];
            if (invoice.Status != "released")
            {
                throw AppException.Validation($"Invoice {invoice.InvoiceNo} is not released for payment (status: {invoice.Status}).");
            }
        }

        var existing = await (
            from line in db.Set<PaymentProposalLine>()
            join existingProposal in db.Set<PaymentProposal>() on line.ProposalId equals existingProposal.Id
            join invoice in db.Set<VendorInvoice>() on line.InvoiceId equals invoice.Id
            where invoiceIds.Contains(line.InvoiceId) && (existingProposal.Status == "draft" || existingProposal.Status == "submitted")
            select new { invoice.InvoiceNo, existingProposal.ProposalNo }
        ).ToListAsync(cancellationToken);
        if (existing.Count > 0)
        {
            var duplicate = existing[0];
            throw AppException.Validation($"Invoice {duplicate.InvoiceNo} is already included in payment proposal {duplicate.ProposalNo}.");
        }

        var proposal = new PaymentProposal
        {
            ProposalNo = await numbers.NextAsync("PP", cancellationToken),
            Status = "draft",
            CreatedBy = actorUserId,
            TotalAmount = invoiceIds.Sum(id => invoices[id].TotalAmount),
            Notes = ProcurementHelpers.TrimOrNull(request.Notes, 500),
            Lines = invoiceIds.Select(id => new PaymentProposalLine
            {
                ProposalId = Guid.Empty,
                InvoiceId = id,
                VendorId = invoices[id].VendorId,
                Amount = invoices[id].TotalAmount
            }).ToList()
        };
        foreach (var line in proposal.Lines)
        {
            line.ProposalId = proposal.Id;
        }

        db.Set<PaymentProposal>().Add(proposal);
        await db.SaveChangesAsync(cancellationToken);
        return (await MapProposalsAsync([proposal], cancellationToken)).Single();
    }

    public async Task<PaymentProposalResponse> SubmitProposalAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var proposal = await db.Set<PaymentProposal>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Payment proposal not found.");
        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, proposal.Status, proposal.WorkflowInstanceId, cancellationToken);
        if (effective is not ("draft" or "rejected"))
        {
            throw AppException.Validation($"Only draft or rejected payment proposals can be submitted (current status: {effective}).");
        }

        var invoiceIds = proposal.Lines.Select(line => line.InvoiceId).ToList();
        var invoices = await db.Set<VendorInvoice>().AsNoTracking().Where(invoice => invoiceIds.Contains(invoice.Id)).ToListAsync(cancellationToken);
        if (invoices.Count != invoiceIds.Count || invoices.Any(invoice => invoice.Status != "released"))
        {
            throw AppException.Validation("All invoices in the proposal must still be released for payment.");
        }

        var instance = await workflow.SubmitAsync(
            new SubmitWorkflowRequest(
                "payment-proposal",
                ProcurementHelpers.Trim($"Payment {proposal.ProposalNo} - {proposal.Lines.Count} invoice(s)", 200),
                "WF",
                new Dictionary<string, JsonElement> { ["amount"] = JsonSerializer.SerializeToElement(proposal.TotalAmount) }),
            actorUserId,
            cancellationToken);
        proposal.WorkflowInstanceId = instance.Id;
        proposal.Status = "submitted";
        await db.SaveChangesAsync(cancellationToken);
        return (await MapProposalsAsync([proposal], cancellationToken)).Single();
    }

    public async Task<PaymentProposalResponse> PayProposalAsync(Guid id, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        await using var ownedTransaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        await DbLocks.AcquireAsync(db, DbLocks.PaymentProposalKey(id), cancellationToken);
        var proposal = await db.Set<PaymentProposal>().Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken)
            ?? throw AppException.NotFound("Payment proposal not found.");
        var invoiceIds = proposal.Lines.Select(line => line.InvoiceId).Distinct().OrderBy(invoiceId => invoiceId).ToList();
        foreach (var invoiceId in invoiceIds)
        {
            await DbLocks.AcquireAsync(db, DbLocks.VendorInvoiceKey(invoiceId), cancellationToken);
        }

        var effective = await ProcurementHelpers.EffectiveStatusAsync(db, proposal.Status, proposal.WorkflowInstanceId, cancellationToken);
        if (effective != "approved")
        {
            throw AppException.Validation($"Payment proposal must be approved before payment (current status: {effective}).");
        }

        var invoices = await db.Set<VendorInvoice>().Where(invoice => invoiceIds.Contains(invoice.Id)).ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
        if (invoices.Count != invoiceIds.Count)
        {
            throw AppException.Validation("One or more invoices in the proposal were not found.");
        }

        foreach (var invoiceId in invoiceIds)
        {
            var invoice = invoices[invoiceId];
            if (invoice.Status != "released")
            {
                throw AppException.Validation($"Invoice {invoice.InvoiceNo} is not released for payment (status: {invoice.Status}).");
            }
        }

        var now = DateTimeOffset.UtcNow;
        await ledger.RequireOpenPeriodAsync(now, cancellationToken);
        var proposalLines = proposal.Lines.ToList();
        var paymentNumbers = await numbers.NextManyAsync("PAY", proposalLines.Count, cancellationToken);
        for (var index = 0; index < proposalLines.Count; index++)
        {
            var line = proposalLines[index];
            var invoice = invoices[line.InvoiceId];
            invoice.Status = "paid";
            invoice.PaidAt = now;
            db.Set<Payment>().Add(new Payment
            {
                PaymentNo = paymentNumbers[index],
                ProposalId = proposal.Id,
                ProposalNo = proposal.ProposalNo,
                InvoiceId = invoice.Id,
                VendorId = invoice.VendorId,
                Amount = line.Amount,
                PaidAt = now,
                PaidBy = actorUserId
            });
        }

        proposal.Status = "paid";
        proposal.PaidAt = now;
        proposal.PaidBy = actorUserId;
        if (proposal.TotalAmount > 0)
        {
            await ledger.PostAsync(
                new JournalPostingRequest(
                    now,
                    "payment",
                    proposal.Id,
                    proposal.ProposalNo,
                    $"Payment run {proposal.ProposalNo}",
                    [
                        new JournalPostingLine("2100", null, $"Payment {proposal.ProposalNo}", proposal.TotalAmount, 0),
                        new JournalPostingLine("1000", null, $"Payment {proposal.ProposalNo}", 0, proposal.TotalAmount)
                    ]),
                cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }

        return (await MapProposalsAsync([proposal], cancellationToken)).Single();
    }

    private async Task<List<PaymentProposalResponse>> MapProposalsAsync(IReadOnlyList<PaymentProposal> proposals, CancellationToken cancellationToken)
    {
        var workflowStatuses = await ProcurementHelpers.WorkflowStatusesAsync(db, proposals.Select(proposal => proposal.WorkflowInstanceId), cancellationToken);
        var invoiceIds = proposals.SelectMany(proposal => proposal.Lines).Select(line => line.InvoiceId).Distinct().ToList();
        var invoices = await db.Set<VendorInvoice>().AsNoTracking().Where(invoice => invoiceIds.Contains(invoice.Id)).ToDictionaryAsync(invoice => invoice.Id, cancellationToken);
        var vendorIds = proposals.SelectMany(proposal => proposal.Lines).Select(line => line.VendorId).Distinct().ToList();
        var vendors = await db.Set<Vendor>().AsNoTracking().Where(vendor => vendorIds.Contains(vendor.Id)).ToDictionaryAsync(vendor => vendor.Id, cancellationToken);
        return proposals.Select(proposal =>
        {
            var workflowStatus = ProcurementHelpers.WorkflowStatusOf(workflowStatuses, proposal.WorkflowInstanceId);
            return new PaymentProposalResponse(
                proposal.Id,
                proposal.ProposalNo,
                ProcurementHelpers.EffectiveStatus(proposal.Status, workflowStatus),
                workflowStatus,
                proposal.WorkflowInstanceId,
                proposal.TotalAmount,
                proposal.Notes,
                proposal.CreatedAt,
                proposal.PaidAt,
                proposal.Lines.Select(line =>
                {
                    invoices.TryGetValue(line.InvoiceId, out var invoice);
                    vendors.TryGetValue(line.VendorId, out var vendor);
                    return new PaymentProposalLineResponse(
                        line.Id,
                        line.InvoiceId,
                        invoice?.InvoiceNo ?? "?",
                        invoice?.VendorInvoiceNo ?? "?",
                        line.VendorId,
                        vendor?.Name ?? "?",
                        line.Amount);
                }).ToList());
        }).ToList();
    }
}
