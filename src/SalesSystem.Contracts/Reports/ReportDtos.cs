using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Reports;

#region 1. Representative Performance Report

public sealed class RepresentativePerformanceFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? RepresentativeId { get; init; }
    public int? WarehouseId { get; init; }
}

public sealed record RepresentativePerformanceRowDto(
    int RepresentativeId,
    string RepresentativeCode,
    string RepresentativeNameAr,
    string RepresentativeNameEn,
    string? PhoneNumber,
    int? AssignedWarehouseId,
    string? AssignedWarehouseNameAr,
    string? AssignedWarehouseNameEn,
    int InvoicesCount,
    decimal GrossSales,
    decimal ReturnsAmount,
    decimal NetSales,
    decimal CollectionsAmount,
    decimal OutstandingCustomerBalance,
    // Customers breakdown (Activity rule: 3 months)
    int TotalCustomersCount = 0,
    int ActiveCustomersCount = 0,
    int InactiveCustomersCount = 0,
    // Targets & Achievement
    decimal? TargetAmount = null,
    decimal? AchievementPercentage = null,
    decimal? RemainingTargetAmount = null,
    bool IsTargetDefined = false,
    // Financial & Management Contribution
    decimal? SalaryCost = null,
    bool IsSalaryDataAvailable = false,
    decimal? IncentivesAmount = null,
    bool IsIncentiveDataAvailable = false,
    decimal ApprovedVehicleExpenses = 0m,
    decimal GrossProfit = 0m,
    decimal? NetContribution = null,
    // Products Performance (Net sold quantity = Sold - Returned)
    string? TopSellingProductCode = null,
    string? TopSellingProductNameAr = null,
    string? TopSellingProductNameEn = null,
    decimal TopSellingProductNetQuantity = 0m,
    string? LeastSellingProductCode = null,
    string? LeastSellingProductNameAr = null,
    string? LeastSellingProductNameEn = null,
    decimal LeastSellingProductNetQuantity = 0m,
    decimal DiscountsAmount = 0m);

public sealed record RepresentativePerformanceSummaryDto(
    int TotalRepresentatives,
    int TotalInvoicesCount,
    decimal TotalGrossSales,
    decimal TotalReturnsAmount,
    decimal TotalNetSales,
    decimal TotalCollectionsAmount,
    decimal TotalOutstandingCustomerBalances,
    // Extended Metrics
    int TotalCustomersCount = 0,
    int TotalActiveCustomersCount = 0,
    int TotalInactiveCustomersCount = 0,
    decimal? TotalTargetAmount = null,
    decimal? OverallAchievementPercentage = null,
    decimal? TotalRemainingTargetAmount = null,
    bool IsTargetDefined = false,
    decimal? TotalSalaryCost = null,
    bool IsSalaryDataAvailable = false,
    decimal? TotalIncentivesAmount = null,
    bool IsIncentiveDataAvailable = false,
    decimal TotalApprovedVehicleExpenses = 0m,
    decimal TotalGrossProfit = 0m,
    decimal? TotalNetRepresentativeContribution = null,
    decimal AssignedCollectionsAmount = 0m,
    decimal UnassignedCollectionsAmount = 0m,
    decimal TotalDiscountsAmount = 0m);

public sealed record RepresentativePerformanceReportDto(
    RepresentativePerformanceSummaryDto Summary,
    PagedResult<RepresentativePerformanceRowDto> PagedRows);

#endregion

#region 2. Customer Performance Report

public sealed class CustomerPerformanceFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? CustomerId { get; init; }
    public int? RepresentativeId { get; init; }
    public int? AreaId { get; init; }
    public int? CityId { get; init; }
}

public sealed record CustomerPerformanceRowDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    string? Phone,
    string? AreaNameAr,
    string? AreaNameEn,
    int InvoicesCount,
    decimal TotalPurchases,
    decimal ReturnsAmount,
    decimal NetPurchases,
    decimal CollectionsAmount,
    decimal OutstandingBalance,
    DateOnly? LastPurchaseDate,
    decimal DiscountsAmount = 0m);

public sealed record CustomerPerformanceSummaryDto(
    int TotalCustomers,
    int TotalInvoicesCount,
    decimal TotalPurchases,
    decimal TotalReturnsAmount,
    decimal TotalNetPurchases,
    decimal TotalCollectionsAmount,
    decimal TotalOutstandingBalance,
    decimal TotalDiscountsAmount = 0m);

public sealed record CustomerPerformanceReportDto(
    CustomerPerformanceSummaryDto Summary,
    PagedResult<CustomerPerformanceRowDto> PagedRows);

#endregion

#region 3. Product Performance Report

public sealed class ProductPerformanceFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? ProductId { get; init; }
    public int? CategoryId { get; init; }
    public int? WarehouseId { get; init; }
}

public sealed record ProductPerformanceRowDto(
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string CategoryNameAr,
    string CategoryNameEn,
    string BaseUnitNameAr,
    string BaseUnitNameEn,
    decimal QuantitySold,
    decimal SalesValue,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal ProfitMarginPercentage,
    int ProfitabilityRank,
    int? TopSalesRepresentativeId = null,
    string? TopSalesRepresentativeCode = null,
    string? TopSalesRepresentativeNameAr = null,
    string? TopSalesRepresentativeNameEn = null,
    decimal TopRepresentativeSoldQuantity = 0m);

public sealed record ProductRepresentativeSalesDetailDto(
    int? SalesRepresentativeId,
    string? SalesRepresentativeCode,
    string SalesRepresentativeNameAr,
    string SalesRepresentativeNameEn,
    decimal GrossSoldQuantity,
    decimal ReturnedQuantity,
    decimal NetSoldQuantity,
    decimal GrossSalesAmount,
    decimal ReturnedAmount,
    decimal NetSalesAmount,
    int InvoiceCount,
    decimal SalesPercentage);

public sealed record ProductPerformanceSummaryDto(
    int TotalProducts,
    decimal TotalQuantitySold,
    decimal TotalSalesValue,
    decimal TotalCostOfGoodsSold,
    decimal TotalGrossProfit,
    decimal OverallProfitMarginPercentage);

public sealed record ProductPerformanceReportDto(
    ProductPerformanceSummaryDto Summary,
    PagedResult<ProductPerformanceRowDto> PagedRows);

#endregion

#region 4. Sales Report

public sealed class SalesReportFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? CustomerId { get; init; }
    public int? RepresentativeId { get; init; }
    public int? WarehouseId { get; init; }
    public SalesPaymentType? PaymentType { get; init; }
    public DocumentStatus? Status { get; init; }
}

public sealed record SalesReportRowDto(
    int InvoiceId,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    string? RepresentativeNameAr,
    string? RepresentativeNameEn,
    string WarehouseNameAr,
    string WarehouseNameEn,
    SalesPaymentType PaymentType,
    decimal GoodsSubtotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount,
    string PaymentStatus,
    DocumentStatus Status,
    int? RepresentativeId = null,
    int WarehouseId = 0);

public sealed record SalesReportSummaryDto(
    int TotalInvoicesCount,
    decimal TotalGoodsSubtotal,
    decimal TotalDiscounts,
    decimal TotalTaxAmount,
    decimal TotalGrandTotal,
    decimal TotalPaidAmount,
    decimal TotalRemainingAmount,
    decimal TotalReturnsAmount,
    decimal NetSalesRevenue);

public sealed record SalesReportDto(
    SalesReportSummaryDto Summary,
    PagedResult<SalesReportRowDto> PagedRows);

#endregion

#region 5. Purchases Report

public sealed class PurchasesReportFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? SupplierId { get; init; }
    public int? WarehouseId { get; init; }
    public PurchasePaymentType? PaymentType { get; init; }
    public DocumentStatus? Status { get; init; }
}

public sealed record PurchasesReportRowDto(
    int InvoiceId,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string SupplierCode,
    string SupplierNameAr,
    string SupplierNameEn,
    string WarehouseNameAr,
    string WarehouseNameEn,
    PurchasePaymentType PaymentType,
    decimal NetGoodsTotal,
    decimal TotalExpenses,
    decimal TaxAmount,
    decimal GrandTotal,
    decimal PaidAmount,
    decimal RemainingAmount,
    DocumentStatus Status,
    int WarehouseId = 0,
    string PaymentStatus = "");

public sealed record PurchasesReportSummaryDto(
    int TotalInvoicesCount,
    decimal TotalNetGoods,
    decimal TotalExpenses,
    decimal TotalTaxAmount,
    decimal TotalGrandTotal,
    decimal TotalPaidAmount,
    decimal TotalRemainingAmount,
    decimal TotalReturnsAmount,
    decimal NetPurchasesTotal);

public sealed record PurchasesReportDto(
    PurchasesReportSummaryDto Summary,
    PagedResult<PurchasesReportRowDto> PagedRows);

#endregion

#region 6. Inventory Report

public sealed class InventoryReportFilterRequest : PagedRequest
{
    public int? WarehouseId { get; init; }
    public int? CategoryId { get; init; }
    public int? ProductId { get; init; }
    public StockStatus? StockStatus { get; init; }
}

public sealed record InventoryReportRowDto(
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    WarehouseType WarehouseType,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string CategoryNameAr,
    string CategoryNameEn,
    string BaseUnitNameAr,
    string BaseUnitNameEn,
    decimal AvailableQuantity,
    decimal DamagedQuantity,
    decimal ExpiredQuantity,
    decimal TotalQuantity,
    decimal AverageCost,
    decimal StockValue,
    decimal TotalValue);

public sealed record InventoryReportSummaryDto(
    int TotalItems,
    decimal TotalAvailableQuantity,
    decimal TotalDamagedQuantity,
    decimal TotalExpiredQuantity,
    decimal TotalQuantity,
    decimal TotalStockValue,
    decimal TotalOverallValue);

public sealed record InventoryReportDto(
    InventoryReportSummaryDto Summary,
    PagedResult<InventoryReportRowDto> PagedRows);

#endregion

#region 7. Customer & Supplier Balances Report

public enum PartyType
{
    Customer = 1,
    Supplier = 2
}

public sealed class PartyBalancesReportFilterRequest : PagedRequest
{
    public PartyType PartyType { get; init; } = PartyType.Customer;
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? PartyId { get; init; }
    public int? AreaId { get; init; }
    public int? CityId { get; init; }
    public bool? HasBalanceOnly { get; init; }
}

public sealed record PartyBalanceReportRowDto(
    int PartyId,
    string PartyCode,
    string PartyNameAr,
    string PartyNameEn,
    string? Phone,
    string? AreaNameAr,
    string? AreaNameEn,
    decimal OpeningBalance,
    decimal PeriodDebits,
    decimal PeriodCredits,
    decimal PeriodNetChange,
    decimal ClosingBalance);

public sealed record PartyBalanceReportSummaryDto(
    int TotalParties,
    decimal TotalOpeningBalance,
    decimal TotalPeriodDebits,
    decimal TotalPeriodCredits,
    decimal TotalClosingBalance);

public sealed record PartyBalanceReportDto(
    PartyBalanceReportSummaryDto Summary,
    PagedResult<PartyBalanceReportRowDto> PagedRows);

#endregion

#region 8. Cash & Bank Report

public sealed class CashAndBankReportFilterRequest : PagedRequest
{
    public PaymentAccountType? AccountType { get; init; }
    public int? BankAccountId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record CashAndBankAccountSummaryDto(
    string AccountNameAr,
    string AccountNameEn,
    PaymentAccountType AccountType,
    int? BankAccountId,
    decimal CurrentBalance);

public sealed record CashAndBankTransactionRowDto(
    int TransactionId,
    DateOnly TransactionDate,
    string AccountNameAr,
    string AccountNameEn,
    FinancialTransactionType TransactionType,
    FinancialTransactionDirection Direction,
    decimal Amount,
    decimal SignedAmount,
    decimal BalanceAfter,
    string ReferenceNumber,
    string? RelatedPartyNameAr,
    string? RelatedPartyNameEn,
    string? Notes);

public sealed record CashAndBankReportSummaryDto(
    decimal TotalOpeningBalance,
    decimal TotalInflows,
    decimal TotalOutflows,
    decimal NetMovement,
    decimal TotalClosingBalance,
    IReadOnlyList<CashAndBankAccountSummaryDto> AccountBalances);

public sealed record CashAndBankReportDto(
    CashAndBankReportSummaryDto Summary,
    PagedResult<CashAndBankTransactionRowDto> PagedTransactions);

#endregion

#region 9. Expenses Report

public sealed class ExpensesReportFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? ExpenseCategoryId { get; init; }
    public OperatingExpenseSourceType? SourceType { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
    public PaymentAccountType? AccountType { get; init; }
    public int? BankAccountId { get; init; }
    public ExpenseClassification? Classification { get; init; }
}

public sealed record ExpensesReportRowDto(
    int ExpenseId,
    string ExpenseNumber,
    DateOnly ExpenseDate,
    int CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    ExpenseClassification Classification,
    decimal Amount,
    PaymentMethod? PaymentMethod,
    string AccountNameAr,
    string AccountNameEn,
    string Beneficiary,
    string? Notes,
    OperatingExpenseSourceType SourceType = OperatingExpenseSourceType.Expense,
    int SourceId = 0,
    PaymentAccountType? AccountType = null,
    int? VehicleId = null,
    string? VehiclePlateNumber = null,
    DocumentStatus Status = DocumentStatus.Approved);

public sealed record ExpenseCategorySummaryDto(
    int CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    int Count,
    decimal TotalAmount,
    decimal PercentageOfTotal,
    OperatingExpenseSourceType SourceType = OperatingExpenseSourceType.Expense);

public sealed record ExpensesReportSummaryDto(
    int TotalCount,
    decimal TotalOperatingExpenses,
    decimal TotalPurchaseInventoryExpenses,
    decimal TotalExpenses,
    IReadOnlyList<ExpenseCategorySummaryDto> CategoryBreakdown,
    decimal CashAmount = 0m,
    decimal BankAmount = 0m,
    decimal OtherSourceAmount = 0m,
    int OperatingExpensesCount = 0,
    int ExpenseVouchersCount = 0,
    int VehicleExpensesCount = 0);

public sealed record ExpensesReportResponseDto(
    ExpensesReportSummaryDto Summary,
    PagedResult<ExpensesReportRowDto> PagedRows);

#endregion

#region 10. Master Data Summaries

public enum MasterDataSummaryType
{
    Customer = 1,
    Supplier = 2,
    Representative = 3,
    Product = 4,
    Warehouse = 5
}

public sealed class MasterDataSummaryFilterRequest : PagedRequest
{
    public MasterDataSummaryType SummaryType { get; init; } = MasterDataSummaryType.Customer;
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? EntityId { get; init; }
    public int? RepresentativeId { get; init; }
    public int? AreaId { get; init; }
    public int? CityId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record MasterDataSummaryMetricCardDto(
    string LabelAr,
    string LabelEn,
    string Value,
    string? SubtextAr = null,
    string? SubtextEn = null);

public sealed record MasterDataSummaryRowDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    string Detail1,
    string Detail2,
    string Detail3,
    decimal MetricValue1,
    decimal MetricValue2,
    bool IsActive);

public sealed record MasterDataSummaryReportDto(
    MasterDataSummaryType SummaryType,
    IReadOnlyList<MasterDataSummaryMetricCardDto> MetricCards,
    PagedResult<MasterDataSummaryRowDto> PagedRows);

#endregion

#region 11. Non-Selling Products Report

public enum NonSellingReportType
{
    NotSoldDuringPeriod = 1,
    NeverSold = 2
}

public sealed class NonSellingProductsFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? CategoryId { get; init; }
    public int? WarehouseId { get; init; }
    public bool? IsActive { get; init; }
    public NonSellingReportType ReportType { get; init; } = NonSellingReportType.NotSoldDuringPeriod;
}

public sealed record NonSellingProductRowDto(
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string CategoryNameAr,
    string CategoryNameEn,
    string BaseUnitNameAr,
    string BaseUnitNameEn,
    decimal CurrentStock,
    DateOnly? LastSaleDate,
    decimal? LastSalePrice);

public sealed record NonSellingProductsSummaryDto(
    int TotalNonSellingProducts,
    decimal TotalCurrentStock);

public sealed record NonSellingProductsReportDto(
    NonSellingProductsSummaryDto Summary,
    PagedResult<NonSellingProductRowDto> PagedRows);

#endregion

#region 12. Vehicle Performance Report

public sealed class VehiclePerformanceFilterRequest : PagedRequest
{
    public int VehicleId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public VehicleExpenseCategoryType? ExpenseType { get; init; }
}

public sealed record VehicleResponsiblePersonPeriodDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    ResponsiblePersonType Type,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsCurrent);

public sealed record VehicleCategoryExpenseSummaryDto(
    VehicleExpenseCategoryType CategoryType,
    string CategoryNameAr,
    string CategoryNameEn,
    decimal TotalAmount,
    int ExpenseCount,
    decimal PercentageOfTotal);

public sealed record VehiclePerformanceSummaryDto(
    int VehicleId,
    string PlateNumber,
    string Make,
    string Model,
    int ManufacturingYear,
    decimal CurrentOdometerReading,
    string Status,
    string? CurrentResponsiblePersonNameAr,
    string? CurrentResponsiblePersonNameEn,
    string? CurrentResponsiblePersonCode,
    ResponsiblePersonType? CurrentResponsiblePersonType,
    bool HasMultipleResponsiblePersonsDuringPeriod,
    IReadOnlyList<VehicleResponsiblePersonPeriodDto> ResponsiblePersonsDuringPeriod,
    decimal TotalExpenses,
    int TotalExpenseCount,
    IReadOnlyList<VehicleCategoryExpenseSummaryDto> CategorySummaries);

public sealed record VehicleExpenseDetailRowDto(
    int ExpenseId,
    string ExpenseNumber,
    DateOnly ExpenseDate,
    VehicleExpenseCategoryType CategoryType,
    string CategoryNameAr,
    string CategoryNameEn,
    string Description,
    string ResponsiblePersonCode,
    string ResponsiblePersonNameAr,
    string ResponsiblePersonNameEn,
    ResponsiblePersonType ResponsiblePersonType,
    decimal Amount,
    decimal OdometerReading,
    decimal? FuelLiters,
    decimal? PricePerLiter,
    string? ReceiptNumber,
    string? SupplierName);

public sealed record VehiclePerformanceReportDto(
    VehiclePerformanceSummaryDto Summary,
    PagedResult<VehicleExpenseDetailRowDto> PagedRows);

#endregion

#region 13. Customers Without Collections Report

public sealed class CustomersWithoutCollectionsFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? RepresentativeId { get; init; }
}

public sealed record CustomersWithoutCollectionsSummaryDto(
    int TotalCustomersCount,
    decimal TotalOutstandingBalance,
    string? RepresentativeCode,
    string? RepresentativeNameAr,
    string? RepresentativeNameEn);

public sealed record CustomerWithoutCollectionRowDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    int? SalesRepresentativeId,
    string? SalesRepresentativeCode,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    DateOnly? LastCollectionDate,
    decimal CurrentOutstandingBalance);

public sealed record CustomersWithoutCollectionsReportDto(
    CustomersWithoutCollectionsSummaryDto Summary,
    PagedResult<CustomerWithoutCollectionRowDto> PagedRows);

#endregion

#region 14. Inactive Customers Report

public sealed class InactiveCustomersFilterRequest : PagedRequest
{
    public int InactivityDays { get; init; } = 30;
    public int? RepresentativeId { get; init; }
}

public sealed record InactiveCustomersSummaryDto(
    int TotalCustomersCount,
    decimal TotalOutstandingBalance,
    int InactivityDays,
    string? RepresentativeCode,
    string? RepresentativeNameAr,
    string? RepresentativeNameEn);

public sealed record InactiveCustomerRowDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    int? SalesRepresentativeId,
    string? SalesRepresentativeCode,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    DateOnly? LastSaleDate,
    DateOnly? LastCollectionDate,
    DateOnly? LastActivityDate,
    int? DaysSinceLastActivity,
    decimal CurrentOutstandingBalance);

public sealed record InactiveCustomersReportDto(
    InactiveCustomersSummaryDto Summary,
    PagedResult<InactiveCustomerRowDto> PagedRows);

#endregion

#region 15. New Customers by Representative Report

public sealed class NewCustomersByRepresentativeFilterRequest : PagedRequest
{
    public int? FinancialYear { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? RepresentativeId { get; init; }
}

public sealed record NewCustomersByRepresentativeSummaryItemDto(
    int RepresentativeId,
    string RepresentativeCode,
    string RepresentativeNameAr,
    string RepresentativeNameEn,
    int NewCustomersCount);

public sealed record NewCustomersByRepresentativeSummaryDto(
    int TotalNewCustomersCount,
    int FinancialYear,
    DateOnly PeriodStartDate,
    DateOnly PeriodEndDate,
    int? RepresentativeId,
    string? RepresentativeCode,
    string? RepresentativeNameAr,
    string? RepresentativeNameEn,
    IReadOnlyList<NewCustomersByRepresentativeSummaryItemDto> RepresentativeBreakdown);

public sealed record NewCustomersByRepresentativeRowDto(
    int CustomerId,
    string CustomerCode,
    string CustomerNameAr,
    string CustomerNameEn,
    int AcquisitionRepresentativeId,
    string AcquisitionRepresentativeCode,
    string AcquisitionRepresentativeNameAr,
    string AcquisitionRepresentativeNameEn,
    int? CurrentRepresentativeId,
    string? CurrentRepresentativeNameAr,
    string? CurrentRepresentativeNameEn,
    DateTimeOffset CustomerCreatedAtUtc,
    DateOnly AcquisitionDate);

public sealed record NewCustomersByRepresentativeReportDto(
    NewCustomersByRepresentativeSummaryDto Summary,
    PagedResult<NewCustomersByRepresentativeRowDto> PagedRows);

#endregion
