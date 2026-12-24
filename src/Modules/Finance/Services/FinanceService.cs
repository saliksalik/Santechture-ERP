using Microsoft.EntityFrameworkCore;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Entities;
using Santechture.Shared.Errors;
using Santechture.Shared.Persistence;
using Santechture.Shared.Text;

namespace Santechture.Modules.Finance.Services;

public sealed class FinanceService(
    SantechtureDbContext db,
    LedgerService ledger,
    IEnumerable<IApSubledgerProvider> subledgerProviders)
{
    private static readonly HashSet<string> AccountTypes = new(StringComparer.OrdinalIgnoreCase) { "asset", "liability", "equity", "revenue", "expense" };

    public Task<List<AccountResponse>> ListAccountsAsync(CancellationToken cancellationToken = default) =>
        db.Set<Account>().AsNoTracking()
            .OrderBy(account => account.Code)
            .Take(500)
            .Select(account => new AccountResponse(account.Id, account.Code, account.Name, account.Type, account.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<AccountResponse> CreateAccountAsync(CreateAccountRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code?.Trim() ?? string.Empty;
        var name = request.Name?.Trim() ?? string.Empty;
        var type = request.Type?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code) || code.Length > 20)
        {
            throw AppException.Validation("Account code is required and must be 20 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Account name is required and must be 150 characters or fewer.");
        }

        if (!AccountTypes.Contains(type))
        {
            throw AppException.Validation("Account type must be asset, liability, equity, revenue or expense.");
        }

        if (await db.Set<Account>().AnyAsync(account => account.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Account '{code}' already exists.");
        }

        var account = new Account { Code = code, Name = name, Type = type };
        db.Set<Account>().Add(account);
        await db.SaveChangesAsync(cancellationToken);
        return new AccountResponse(account.Id, account.Code, account.Name, account.Type, account.IsActive);
    }

    public async Task<List<PeriodResponse>> ListPeriodsAsync(int? year, CancellationToken cancellationToken = default)
    {
        var targetYear = year ?? DateTimeOffset.UtcNow.Year;
        return await db.Set<FiscalPeriod>().AsNoTracking()
            .Where(period => period.Year == targetYear)
            .OrderBy(period => period.Month)
            .Take(12)
            .Select(period => new PeriodResponse(period.Id, period.Year, period.Month, period.Status, period.ClosedAt, period.CloseReason))
            .ToListAsync(cancellationToken);
    }

    public async Task<PeriodResponse> ClosePeriodAsync(Guid id, Guid actorUserId, PeriodActionRequest request, CancellationToken cancellationToken = default)
    {
        var period = await RequirePeriodAsync(id, cancellationToken);
        if (period.Status == "closed")
        {
            throw AppException.Validation("Fiscal period is already closed.");
        }

        var reason = RequireReason(request.Reason, "Closing a period requires a reason.");
        period.Status = "closed";
        period.ClosedAt = DateTimeOffset.UtcNow;
        period.ClosedBy = actorUserId;
        period.CloseReason = reason;
        await db.SaveChangesAsync(cancellationToken);
        return ToPeriodResponse(period);
    }

    public async Task<PeriodResponse> ReopenPeriodAsync(Guid id, Guid actorUserId, PeriodActionRequest request, CancellationToken cancellationToken = default)
    {
        var period = await RequirePeriodAsync(id, cancellationToken);
        if (period.Status == "open")
        {
            throw AppException.Validation("Fiscal period is already open.");
        }

        var reason = RequireReason(request.Reason, "Reopening a period requires a reason.");
        period.Status = "open";
        period.ClosedAt = null;
        period.ClosedBy = actorUserId;
        period.CloseReason = reason;
        await db.SaveChangesAsync(cancellationToken);
        return ToPeriodResponse(period);
    }

    public async Task<List<BudgetResponse>> ListBudgetsAsync(int? fiscalYear, CancellationToken cancellationToken = default)
    {
        var year = fiscalYear ?? DateTimeOffset.UtcNow.Year;
        var budgets = await (
            from budget in db.Set<Budget>().AsNoTracking()
            join account in db.Set<Account>() on budget.AccountId equals account.Id
            where budget.FiscalYear == year
            orderby budget.CostCentre, account.Code
            select new { Budget = budget, Account = account }
        ).Take(500).ToListAsync(cancellationToken);

        var actuals = await (
            from line in db.Set<JournalLine>()
            join journal in db.Set<Journal>() on line.JournalId equals journal.Id
            where journal.FiscalYear == year && journal.Status == "posted" && line.CostCentre != null
            group line by new { line.AccountId, line.CostCentre }
            into grouped
            select new { grouped.Key.AccountId, CostCentre = grouped.Key.CostCentre!, Net = grouped.Sum(line => line.Debit - line.Credit) }
        ).Take(5000).ToListAsync(cancellationToken);
        var actualLookup = actuals.ToDictionary(item => (item.AccountId, item.CostCentre), item => item.Net);

        return budgets
            .Select(item => ToBudgetResponse(item.Budget, item.Account, actualLookup.GetValueOrDefault((item.Budget.AccountId, item.Budget.CostCentre))))
            .ToList();
    }

    public async Task<BudgetResponse> UpsertBudgetAsync(CreateBudgetRequest request, CancellationToken cancellationToken = default)
    {
        var costCentre = request.CostCentre?.Trim().ToUpperInvariant() ?? string.Empty;
        var accountCode = request.AccountCode?.Trim() ?? string.Empty;
        if (request.FiscalYear < 2000 || request.FiscalYear > 2100)
        {
            throw AppException.Validation("A valid fiscal year is required.");
        }

        if (string.IsNullOrWhiteSpace(costCentre) || costCentre.Length > 64)
        {
            throw AppException.Validation("Cost centre is required and must be 64 characters or fewer.");
        }

        if (request.Amount < 0)
        {
            throw AppException.Validation("Budget amount cannot be negative.");
        }

        var account = await db.Set<Account>().SingleOrDefaultAsync(item => item.Code == accountCode && item.IsActive, cancellationToken)
            ?? throw AppException.Validation($"Unknown or inactive GL account '{accountCode}'.");
        var budget = await db.Set<Budget>().SingleOrDefaultAsync(
            item => item.FiscalYear == request.FiscalYear && item.CostCentre == costCentre && item.AccountId == account.Id,
            cancellationToken);
        if (budget is null)
        {
            budget = new Budget { FiscalYear = request.FiscalYear, CostCentre = costCentre, AccountId = account.Id, Amount = request.Amount };
            db.Set<Budget>().Add(budget);
        }
        else
        {
            budget.Amount = request.Amount;
        }

        await db.SaveChangesAsync(cancellationToken);
        var actual = await ledger.GetActualAsync(account.Id, costCentre, request.FiscalYear, cancellationToken);
        return ToBudgetResponse(budget, account, actual);
    }

    public Task<List<TaxRuleResponse>> ListTaxRulesAsync(CancellationToken cancellationToken = default) =>
        db.Set<TaxRule>().AsNoTracking()
            .OrderBy(rule => rule.Code)
            .Take(500)
            .Select(rule => new TaxRuleResponse(rule.Id, rule.Code, rule.Name, rule.RatePercent, rule.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<TaxRuleResponse> CreateTaxRuleAsync(CreateTaxRuleRequest request, CancellationToken cancellationToken = default)
    {
        var code = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        var name = request.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code) || code.Length > 20)
        {
            throw AppException.Validation("Tax rule code is required and must be 20 characters or fewer.");
        }

        if (string.IsNullOrWhiteSpace(name) || name.Length > 150)
        {
            throw AppException.Validation("Tax rule name is required and must be 150 characters or fewer.");
        }

        if (request.RatePercent < 0 || request.RatePercent > 100)
        {
            throw AppException.Validation("Tax rate must be between 0 and 100.");
        }

        if (await db.Set<TaxRule>().AnyAsync(rule => rule.Code == code, cancellationToken))
        {
            throw AppException.Validation($"Tax rule '{code}' already exists.");
        }

        var created = new TaxRule { Code = code, Name = name, RatePercent = decimal.Round(request.RatePercent, 2) };
        db.Set<TaxRule>().Add(created);
        await db.SaveChangesAsync(cancellationToken);
        return new TaxRuleResponse(created.Id, created.Code, created.Name, created.RatePercent, created.IsActive);
    }

    public async Task<List<JournalResponse>> ListJournalsAsync(
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? sourceType,
        int? take,
        CancellationToken cancellationToken = default)
    {
        var query = db.Set<Journal>().AsNoTracking().Include(journal => journal.Lines).AsQueryable();
        if (from is { } fromValue)
        {
            query = query.Where(journal => journal.JournalDate >= fromValue);
        }

        if (to is { } toValue)
        {
            query = query.Where(journal => journal.JournalDate <= toValue);
        }

        if (!string.IsNullOrWhiteSpace(sourceType))
        {
            var normalized = sourceType.Trim().ToLowerInvariant();
            query = query.Where(journal => journal.SourceType == normalized);
        }

        var journals = await query
            .OrderByDescending(journal => journal.JournalDate)
            .ThenByDescending(journal => journal.JournalNo)
            .Take(Math.Clamp(take ?? 100, 1, 500))
            .ToListAsync(cancellationToken);
        var accountIds = journals.SelectMany(journal => journal.Lines).Select(line => line.AccountId).Distinct().ToList();
        var accounts = await db.Set<Account>().AsNoTracking()
            .Where(account => accountIds.Contains(account.Id))
            .ToDictionaryAsync(account => account.Id, cancellationToken);
        return journals.Select(journal =>
        {
            var lines = journal.Lines.Select(line =>
            {
                accounts.TryGetValue(line.AccountId, out var account);
                return new JournalLineResponse(
                    line.Id,
                    line.AccountId,
                    account?.Code ?? "?",
                    account?.Name ?? "?",
                    line.CostCentre,
                    line.Description,
                    line.Debit,
                    line.Credit);
            }).ToList();
            return new JournalResponse(
                journal.Id,
                journal.JournalNo,
                journal.JournalDate,
                journal.SourceType,
                journal.SourceId,
                journal.SourceNo,
                journal.Description,
                journal.Status,
                lines.Sum(line => line.Debit),
                lines.Sum(line => line.Credit),
                lines);
        }).ToList();
    }

    public async Task<TrialBalanceResponse> GetTrialBalanceAsync(int? year, int? month, CancellationToken cancellationToken = default)
    {
        var fiscalYear = year ?? DateTimeOffset.UtcNow.Year;
        int? fiscalMonth = month is >= 1 and <= 12 ? month : null;
        var rows = await (
            from line in db.Set<JournalLine>()
            join journal in db.Set<Journal>() on line.JournalId equals journal.Id
            join account in db.Set<Account>() on line.AccountId equals account.Id
            where journal.Status == "posted" && journal.FiscalYear == fiscalYear && (fiscalMonth == null || journal.FiscalMonth == fiscalMonth)
            group line by new { account.Id, account.Code, account.Name, account.Type }
            into grouped
            select new TrialBalanceRow(
                grouped.Key.Id,
                grouped.Key.Code,
                grouped.Key.Name,
                grouped.Key.Type,
                grouped.Sum(line => line.Debit),
                grouped.Sum(line => line.Credit),
                grouped.Sum(line => line.Debit - line.Credit))
        ).ToListAsync(cancellationToken);
        var ordered = rows.OrderBy(row => row.AccountCode, StringComparer.Ordinal).ToList();
        var totalDebit = ordered.Sum(row => row.Debit);
        var totalCredit = ordered.Sum(row => row.Credit);
        return new TrialBalanceResponse(fiscalYear, fiscalMonth, ordered, totalDebit, totalCredit, totalDebit == totalCredit);
    }

    public async Task<ApReconciliationResponse> GetApReconciliationAsync(CancellationToken cancellationToken = default)
    {
        var glBalance = decimal.Round(await ledger.GetAccountBalanceAsync("2100", cancellationToken), 2);
        var provider = subledgerProviders.FirstOrDefault();
        var snapshot = provider is null ? new ApSubledgerSnapshot(0m, 0) : await provider.GetOutstandingAsync(cancellationToken);

        return new ApReconciliationResponse(
            "2100",
            glBalance,
            decimal.Round(snapshot.Outstanding, 2),
            decimal.Round(glBalance - snapshot.Outstanding, 2),
            snapshot.InvoiceCount,
            DateTimeOffset.UtcNow);
    }

    private async Task<FiscalPeriod> RequirePeriodAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Set<FiscalPeriod>().SingleOrDefaultAsync(period => period.Id == id, cancellationToken)
        ?? throw AppException.NotFound("Fiscal period not found.");

    private static string RequireReason(string? reason, string message)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            throw AppException.Validation(message);
        }

        return trimmed.Truncate(300) ?? trimmed;
    }

    private static BudgetResponse ToBudgetResponse(Budget budget, Account account, decimal actual)
    {
        var variance = budget.Amount - actual;
        var utilization = budget.Amount > 0 ? Math.Round(actual / budget.Amount * 100m, 1) : 0m;
        return new BudgetResponse(
            budget.Id,
            budget.FiscalYear,
            budget.CostCentre,
            budget.AccountId,
            account.Code,
            account.Name,
            budget.Amount,
            actual,
            variance,
            utilization);
    }

    private static PeriodResponse ToPeriodResponse(FiscalPeriod period) =>
        new(period.Id, period.Year, period.Month, period.Status, period.ClosedAt, period.CloseReason);
}
