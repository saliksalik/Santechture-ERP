using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Santechture.Modules.Finance.Contracts;
using Santechture.Modules.Finance.Seeding;
using Santechture.Modules.Finance.Services;
using Santechture.Shared.Modules;
using Santechture.Shared.Security;
using Santechture.Shared.Seeding;

namespace Santechture.Modules.Finance;

public sealed class FinanceModule : IModule
{
    private static readonly string[] AccountReadPermissions = ["finance.gl.read", "procurement.pr.create", "procurement.po.create", "finance.coa.manage", "finance.budget.manage"];
    private static readonly string[] TaxRuleReadPermissions = ["finance.gl.read", "procurement.invoice.capture", "finance.coa.manage"];
    private static readonly string[] PeriodReadPermissions = ["finance.gl.read", "finance.period.manage"];
    private static readonly string[] BudgetReadPermissions = ["finance.gl.read", "finance.budget.manage", "procurement.pr.create", "procurement.po.create"];
    private static readonly string[] FixedAssetReadPermissions = ["finance.fixedasset.manage", "finance.gl.read", "reporting.read"];

    public void Add(IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<LedgerService>();
        services.AddScoped<FinanceService>();
        services.AddScoped<FixedAssetService>();
        services.AddScoped<ISeedContributor, FinanceSeedContributor>();
        services.AddScoped<ISeedContributor, FixedAssetSeedContributor>();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/finance").WithTags("Finance").RequireAuthorization();

        group.MapGet("/accounts", ListAccountsAsync).RequireAnyPermission(AccountReadPermissions);
        group.MapPost("/accounts", CreateAccountAsync).RequirePermission("finance.coa.manage");

        group.MapGet("/tax-rules", ListTaxRulesAsync).RequireAnyPermission(TaxRuleReadPermissions);
        group.MapPost("/tax-rules", CreateTaxRuleAsync).RequirePermission("finance.coa.manage");

        group.MapGet("/periods", ListPeriodsAsync).RequireAnyPermission(PeriodReadPermissions);
        group.MapPost("/periods/{id:guid}/close", ClosePeriodAsync).RequirePermission("finance.period.manage");
        group.MapPost("/periods/{id:guid}/reopen", ReopenPeriodAsync).RequirePermission("finance.period.manage");

        group.MapGet("/budgets", ListBudgetsAsync).RequireAnyPermission(BudgetReadPermissions);
        group.MapPost("/budgets", UpsertBudgetAsync).RequirePermission("finance.budget.manage");
        group.MapGet("/budget-vs-actual", ListBudgetsAsync).RequireAnyPermission(BudgetReadPermissions);

        group.MapGet("/journals", ListJournalsAsync).RequirePermission("finance.gl.read");
        group.MapGet("/trial-balance", GetTrialBalanceAsync).RequirePermission("finance.gl.read");
        group.MapGet("/ap-reconciliation", GetApReconciliationAsync).RequirePermission("finance.gl.read");

        group.MapGet("/fixed-assets", ListFixedAssetsAsync).RequireAnyPermission(FixedAssetReadPermissions);
        group.MapGet("/fixed-assets/depreciation", ListDepreciationAsync).RequireAnyPermission(FixedAssetReadPermissions);
        group.MapPost("/fixed-assets", CapitalizeAssetAsync).RequirePermission("finance.fixedasset.manage");
        group.MapPatch("/fixed-assets/{id:guid}/custody", AssignCustodyAsync).RequirePermission("finance.fixedasset.manage");
        group.MapPost("/fixed-assets/depreciation/run", RunDepreciationAsync).RequirePermission("finance.fixedasset.manage");
        group.MapPost("/fixed-assets/{id:guid}/dispose", DisposeAssetAsync).RequirePermission("finance.fixedasset.manage");
    }

    private static Task<List<AccountResponse>> ListAccountsAsync(FinanceService finance, CancellationToken cancellationToken) =>
        finance.ListAccountsAsync(cancellationToken);

    private static Task<AccountResponse> CreateAccountAsync(CreateAccountRequest request, FinanceService finance, CancellationToken cancellationToken) =>
        finance.CreateAccountAsync(request, cancellationToken);

    private static Task<List<TaxRuleResponse>> ListTaxRulesAsync(FinanceService finance, CancellationToken cancellationToken) =>
        finance.ListTaxRulesAsync(cancellationToken);

    private static Task<TaxRuleResponse> CreateTaxRuleAsync(CreateTaxRuleRequest request, FinanceService finance, CancellationToken cancellationToken) =>
        finance.CreateTaxRuleAsync(request, cancellationToken);

    private static Task<List<PeriodResponse>> ListPeriodsAsync(int? year, FinanceService finance, CancellationToken cancellationToken) =>
        finance.ListPeriodsAsync(year, cancellationToken);

    private static Task<PeriodResponse> ClosePeriodAsync(Guid id, PeriodActionRequest? request, HttpContext httpContext, FinanceService finance, CancellationToken cancellationToken) =>
        finance.ClosePeriodAsync(id, httpContext.User.GetUserId(), request ?? new PeriodActionRequest(null), cancellationToken);

    private static Task<PeriodResponse> ReopenPeriodAsync(Guid id, PeriodActionRequest? request, HttpContext httpContext, FinanceService finance, CancellationToken cancellationToken) =>
        finance.ReopenPeriodAsync(id, httpContext.User.GetUserId(), request ?? new PeriodActionRequest(null), cancellationToken);

    private static Task<List<BudgetResponse>> ListBudgetsAsync(int? fiscalYear, FinanceService finance, CancellationToken cancellationToken) =>
        finance.ListBudgetsAsync(fiscalYear, cancellationToken);

    private static Task<BudgetResponse> UpsertBudgetAsync(CreateBudgetRequest request, FinanceService finance, CancellationToken cancellationToken) =>
        finance.UpsertBudgetAsync(request, cancellationToken);

    private static Task<List<JournalResponse>> ListJournalsAsync(
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? sourceType,
        int? take,
        FinanceService finance,
        CancellationToken cancellationToken) =>
        finance.ListJournalsAsync(from, to, sourceType, take, cancellationToken);

    private static Task<TrialBalanceResponse> GetTrialBalanceAsync(int? year, int? month, FinanceService finance, CancellationToken cancellationToken) =>
        finance.GetTrialBalanceAsync(year, month, cancellationToken);

    private static Task<ApReconciliationResponse> GetApReconciliationAsync(FinanceService finance, CancellationToken cancellationToken) =>
        finance.GetApReconciliationAsync(cancellationToken);

    private static Task<List<FixedAssetResponse>> ListFixedAssetsAsync(FixedAssetService assets, CancellationToken cancellationToken) =>
        assets.ListAssetsAsync(cancellationToken);

    private static Task<List<DepreciationEntryResponse>> ListDepreciationAsync(int? year, int? month, FixedAssetService assets, CancellationToken cancellationToken) =>
        assets.ListDepreciationAsync(year, month, cancellationToken);

    private static Task<FixedAssetResponse> CapitalizeAssetAsync(CapitalizeAssetRequest request, FixedAssetService assets, CancellationToken cancellationToken) =>
        assets.CapitalizeAsync(request, cancellationToken);

    private static Task<FixedAssetResponse> AssignCustodyAsync(Guid id, AssignCustodyRequest request, FixedAssetService assets, CancellationToken cancellationToken) =>
        assets.AssignCustodyAsync(id, request, cancellationToken);

    private static Task<RunDepreciationResponse> RunDepreciationAsync(RunDepreciationRequest? request, FixedAssetService assets, CancellationToken cancellationToken) =>
        assets.RunDepreciationAsync(request, cancellationToken);

    private static Task<FixedAssetResponse> DisposeAssetAsync(Guid id, DisposeAssetRequest request, FixedAssetService assets, CancellationToken cancellationToken) =>
        assets.DisposeAsync(id, request, cancellationToken);
}
