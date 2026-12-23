namespace Santechture.Modules.Finance.Contracts;

public sealed record AccountResponse(Guid Id, string Code, string Name, string Type, bool IsActive);

public sealed record CreateAccountRequest(string Code, string Name, string Type);

public sealed record PeriodResponse(Guid Id, int Year, int Month, string Status, DateTimeOffset? ClosedAt, string? CloseReason);

public sealed record PeriodActionRequest(string? Reason);

public sealed record BudgetResponse(
    Guid Id,
    int FiscalYear,
    string CostCentre,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    decimal Amount,
    decimal Actual,
    decimal Variance,
    decimal UtilizationPercent);

public sealed record CreateBudgetRequest(int FiscalYear, string CostCentre, string AccountCode, decimal Amount);

public sealed record TaxRuleResponse(Guid Id, string Code, string Name, decimal RatePercent, bool IsActive);

public sealed record CreateTaxRuleRequest(string Code, string Name, decimal RatePercent);

public sealed record JournalLineResponse(
    Guid Id,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string? CostCentre,
    string Description,
    decimal Debit,
    decimal Credit);

public sealed record JournalResponse(
    Guid Id,
    string JournalNo,
    DateTimeOffset JournalDate,
    string SourceType,
    Guid? SourceId,
    string SourceNo,
    string Description,
    string Status,
    decimal TotalDebit,
    decimal TotalCredit,
    IReadOnlyList<JournalLineResponse> Lines);

public sealed record TrialBalanceRow(
    Guid AccountId,
    string AccountCode,
    string AccountName,
    string Type,
    decimal Debit,
    decimal Credit,
    decimal Balance);

public sealed record TrialBalanceResponse(
    int FiscalYear,
    int? Month,
    IReadOnlyList<TrialBalanceRow> Rows,
    decimal TotalDebit,
    decimal TotalCredit,
    bool Balanced);

public sealed record ApSubledgerSnapshot(decimal Outstanding, int InvoiceCount);

public sealed record ApReconciliationResponse(
    string GlAccountCode,
    decimal GlBalance,
    decimal SubledgerBalance,
    decimal Difference,
    int InvoiceCount,
    DateTimeOffset AsOf);

public interface IApSubledgerProvider
{
    Task<ApSubledgerSnapshot> GetOutstandingAsync(CancellationToken cancellationToken = default);
}

public sealed record JournalPostingLine(string AccountCode, string? CostCentre, string Description, decimal Debit, decimal Credit);

public sealed record JournalPostingRequest(
    DateTimeOffset JournalDate,
    string SourceType,
    Guid? SourceId,
    string SourceNo,
    string Description,
    IReadOnlyList<JournalPostingLine> Lines);
