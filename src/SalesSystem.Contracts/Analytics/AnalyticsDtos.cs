using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Analytics;

public sealed record AnalyticsFilterRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? WarehouseId { get; init; }
    public int? FinancialYear { get; init; }
}

public sealed record DashboardKpisDto(
    decimal TotalSales,
    decimal GrossSales,
    decimal SalesReturns,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal GrossProfitMargin,
    decimal OperatingExpenses,
    decimal NetProfit,
    decimal NetProfitMargin,
    decimal CustomerReceivables,
    decimal SupplierPayables,
    decimal InventoryValue,
    decimal CashTreasuryBalance,
    decimal BankBalances,
    decimal TotalLiquidity,
    int InvoicesCount,
    DateOnly PeriodStartDate,
    DateOnly PeriodEndDate,
    decimal AssignedCollections = 0m,
    decimal UnassignedCollections = 0m,
    decimal TotalCollections = 0m,
    bool AreOperatingExpensesCompanyWide = true);

public sealed record MonthlyTrendPointDto(
    string MonthKey,
    string MonthNameAr,
    string MonthNameEn,
    decimal SalesAmount,
    decimal PurchasesAmount,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal OperatingExpenses,
    decimal NetProfit);

public sealed record TopRepresentativeDto(
    int RepresentativeId,
    string RepresentativeCode,
    string RepresentativeNameAr,
    string RepresentativeNameEn,
    decimal SalesAmount,
    decimal CollectionsAmount,
    decimal ReturnsAmount,
    decimal CustomerReceivables,
    int InvoicesCount,
    decimal ContributionPercentage);

public sealed record TopCustomerDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    decimal SalesAmount,
    int InvoicesCount,
    decimal AverageInvoiceValue,
    decimal CurrentReceivable,
    decimal CreditLimit,
    decimal CreditUtilizationPercentage,
    decimal ContributionPercentage,
    string AbcClassification);

public sealed record TopProductDto(
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string CategoryNameAr,
    string CategoryNameEn,
    decimal QuantitySold,
    decimal SalesValue,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal ProfitMarginPercentage,
    int Ranking);

public sealed record CategorySalesBreakdownDto(
    int CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    decimal SalesValue,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal ProfitMarginPercentage,
    decimal ContributionPercentage);

public sealed record WarehouseSalesBreakdownDto(
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    decimal SalesValue,
    int InvoicesCount,
    decimal InventoryValue,
    decimal ContributionPercentage);

public sealed record ExpenseCategoryBreakdownDto(
    int CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    decimal TotalAmount,
    int ExpensesCount,
    decimal ContributionPercentage,
    OperatingExpenseSourceType SourceType = OperatingExpenseSourceType.Expense);

public sealed record SlowMovingProductDto(
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string CategoryNameAr,
    string CategoryNameEn,
    decimal QuantityOnHand,
    decimal AverageCost,
    decimal StockValue,
    decimal QuantitySoldInPeriod,
    int DaysWithoutSale);

public sealed record NearExpiryBatchDto(
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string BatchNumber,
    DateOnly? ExpirationDate,
    int DaysUntilExpiry,
    decimal QuantityOnHand,
    decimal StockValue,
    string WarehouseNameAr,
    string WarehouseNameEn);

public sealed record InventoryAnalysisDto(
    decimal TotalInventoryValue,
    int TotalItemsCount,
    decimal AvailableQuantity,
    decimal DamagedQuantity,
    decimal DamagedValue,
    decimal ExpiredQuantity,
    decimal ExpiredValue,
    decimal NearExpiryQuantity,
    decimal NearExpiryValue,
    int SlowMovingItemsCount,
    decimal SlowMovingStockValue,
    decimal StockTurnoverRatio,
    decimal DaysSalesOfInventory,
    IReadOnlyList<SlowMovingProductDto> SlowMovingProducts,
    IReadOnlyList<NearExpiryBatchDto> NearExpiryBatches);

public sealed record CustomerCreditRiskDto(
    decimal TotalCreditLimitGranted,
    decimal TotalReceivablesUtilized,
    decimal TotalAvailableCredit,
    decimal OverallCreditUtilizationPercentage,
    int CustomersOverCreditLimitCount,
    int CustomersNearCreditLimitCount,
    IReadOnlyList<TopCustomerDto> HighRiskCustomers);

public sealed record DashboardAnalyticsDto(
    AnalyticsFilterRequest Filter,
    DashboardKpisDto Kpis,
    IReadOnlyList<MonthlyTrendPointDto> MonthlyTrends,
    IReadOnlyList<TopRepresentativeDto> TopRepresentatives,
    IReadOnlyList<TopCustomerDto> TopCustomers,
    IReadOnlyList<TopProductDto> TopProducts,
    IReadOnlyList<TopProductDto> LowPerformingProducts,
    IReadOnlyList<CategorySalesBreakdownDto> CategorySales,
    IReadOnlyList<WarehouseSalesBreakdownDto> WarehouseSales,
    IReadOnlyList<ExpenseCategoryBreakdownDto> ExpenseBreakdown,
    InventoryAnalysisDto InventoryAnalysis,
    CustomerCreditRiskDto CustomerCreditRisk);
