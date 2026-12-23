using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Numbering;
using Santechture.Shared.Persistence;

namespace Santechture.Modules.Finance.Services;

/// <summary>Double-entry posting engine: every stock or invoice event posts a balanced journal into an open fiscal period.</summary>
public sealed class LedgerService(SantechtureDbContext db, DocumentNumberService numbers)
{
    public async Task<Journal> PostAsync(JournalPostingRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Lines.Count == 0)
        {
            throw AppException.Validation("Journal must contain at least one line.");
        }

        var lines = request.Lines
            .Select(line => line with { Debit = decimal.Round(line.Debit, 2), Credit = decimal.Round(line.Credit, 2) })
            .ToList();
        if (lines.Any(line => line.Debit < 0 || line.Credit < 0 || (line.Debit == 0 && line.Credit == 0) || (line.Debit > 0 && line.Credit > 0)))
        {
            throw AppException.Validation("Each journal line must have either a positive debit or a positive credit.");
        }

        var totalDebit = lines.Sum(line => line.Debit);
        var totalCredit = lines.Sum(line => line.Credit);
        if (totalDebit <= 0 || totalDebit != totalCredit)
        {
            throw AppException.Validation($"Journal is not balanced (debit {totalDebit:0.00} vs credit {totalCredit:0.00}).");
        }

        var period = await RequireOpenPeriodAsync(request.JournalDate, cancellationToken);
        var codes = lines.Select(line => line.AccountCode).Distinct(StringComparer.Ordinal).ToList();
        var accounts = await db.Set<Account>()
            .Where(account => codes.Contains(account.Code) && account.IsActive)
            .ToListAsync(cancellationToken);
        var missing = codes.Except(accounts.Select(account => account.Code), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw AppException.Validation($"Unknown or inactive GL account(s): {string.Join(", ", missing)}.");
        }

        var journal = new Journal
        {
            JournalNo = await numbers.NextAsync("JE", cancellationToken),
            JournalDate = request.JournalDate,
            FiscalYear = period.Year,
            FiscalMonth = period.Month,
            SourceType = request.SourceType,
            SourceId = request.SourceId,
            SourceNo = request.SourceNo,
            Description = request.Description,
            Status = "posted"
        };
        foreach (var line in lines)
        {
            var account = accounts.Single(item => item.Code == line.AccountCode);
            journal.Lines.Add(new JournalLine
            {
                JournalId = journal.Id,
                AccountId = account.Id,
                CostCentre = line.CostCentre,
                Description = line.Description,
                Debit = line.Debit,
                Credit = line.Credit
            });
        }

        db.Set<Journal>().Add(journal);
        await db.SaveChangesAsync(cancellationToken);
        return journal;
    }

    public async Task<FiscalPeriod> RequireOpenPeriodAsync(DateTimeOffset date, CancellationToken cancellationToken = default)
    {
        var year = date.Year;
        var month = date.Month;
        var period = await db.Set<FiscalPeriod>()
            .SingleOrDefaultAsync(item => item.Year == year && item.Month == month, cancellationToken)
            ?? throw AppException.Validation($"Fiscal period {year}-{month:D2} is not configured.");
        if (period.Status != "open")
        {
            throw AppException.Validation($"Fiscal period {year}-{month:D2} is closed for posting.");
        }

        return period;
    }

    public Task<decimal> GetActualAsync(Guid accountId, string costCentre, int fiscalYear, CancellationToken cancellationToken = default) =>
        (
            from line in db.Set<JournalLine>()
            join journal in db.Set<Journal>() on line.JournalId equals journal.Id
            where line.AccountId == accountId
                  && line.CostCentre == costCentre
                  && journal.FiscalYear == fiscalYear
                  && journal.Status == "posted"
            select line.Debit - line.Credit
        ).SumAsync(cancellationToken);

    public async Task<decimal> GetAccountBalanceAsync(string accountCode, CancellationToken cancellationToken = default)
    {
        var account = await db.Set<Account>().SingleOrDefaultAsync(item => item.Code == accountCode, cancellationToken)
            ?? throw AppException.Validation($"GL account '{accountCode}' not found.");
        return await (
            from line in db.Set<JournalLine>()
            join journal in db.Set<Journal>() on line.JournalId equals journal.Id
            where line.AccountId == account.Id && journal.Status == "posted"
            select line.Credit - line.Debit
        ).SumAsync(cancellationToken);
    }
}
