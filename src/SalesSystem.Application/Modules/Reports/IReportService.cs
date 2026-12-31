using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Reports;

namespace SalesSystem.Application.Modules.Reports;

public interface IReportService
{
    // 1. Representative Performance
    Task<Result<RepresentativePerformanceReportDto>> GetRepresentativePerformanceAsync(RepresentativePerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportRepresentativePerformanceExcelAsync(RepresentativePerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportRepresentativePerformancePdfAsync(RepresentativePerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 2. Customer Performance
    Task<Result<CustomerPerformanceReportDto>> GetCustomerPerformanceAsync(CustomerPerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomerPerformanceExcelAsync(CustomerPerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomerPerformancePdfAsync(CustomerPerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 3. Product Performance
    Task<Result<ProductPerformanceReportDto>> GetProductPerformanceAsync(ProductPerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<IReadOnlyList<ProductRepresentativeSalesDetailDto>>> GetProductRepresentativeBreakdownAsync(int productId, ProductPerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportProductPerformanceExcelAsync(ProductPerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportProductPerformancePdfAsync(ProductPerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 4. Sales Report
    Task<Result<SalesReportDto>> GetSalesReportAsync(SalesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportSalesExcelAsync(SalesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportSalesPdfAsync(SalesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 5. Purchases Report
    Task<Result<PurchasesReportDto>> GetPurchasesReportAsync(PurchasesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPurchasesExcelAsync(PurchasesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPurchasesPdfAsync(PurchasesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 6. Inventory Report
    Task<Result<InventoryReportDto>> GetInventoryReportAsync(InventoryReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportInventoryExcelAsync(InventoryReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportInventoryPdfAsync(InventoryReportFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 7. Customer & Supplier Balances Report
    Task<Result<PartyBalanceReportDto>> GetPartyBalancesReportAsync(PartyBalancesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPartyBalancesExcelAsync(PartyBalancesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportPartyBalancesPdfAsync(PartyBalancesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 8. Cash & Bank Report
    Task<Result<CashAndBankReportDto>> GetCashAndBankReportAsync(CashAndBankReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCashAndBankExcelAsync(CashAndBankReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCashAndBankPdfAsync(CashAndBankReportFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 9. Expenses Report
    Task<Result<ExpensesReportResponseDto>> GetExpensesReportAsync(ExpensesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExpensesExcelAsync(ExpensesReportFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportExpensesPdfAsync(ExpensesReportFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 10. Master Data Summaries
    Task<Result<MasterDataSummaryReportDto>> GetMasterDataSummaryAsync(MasterDataSummaryFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportMasterDataSummaryExcelAsync(MasterDataSummaryFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportMasterDataSummaryPdfAsync(MasterDataSummaryFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 11. Non-Selling Products Report
    Task<Result<NonSellingProductsReportDto>> GetNonSellingProductsAsync(NonSellingProductsFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportNonSellingProductsExcelAsync(NonSellingProductsFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportNonSellingProductsPdfAsync(NonSellingProductsFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 12. Vehicle Performance Report
    Task<Result<VehiclePerformanceReportDto>> GetVehiclePerformanceAsync(VehiclePerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportVehiclePerformanceExcelAsync(VehiclePerformanceFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportVehiclePerformancePdfAsync(VehiclePerformanceFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 13. Customers Without Collections Report
    Task<Result<CustomersWithoutCollectionsReportDto>> GetCustomersWithoutCollectionsAsync(CustomersWithoutCollectionsFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomersWithoutCollectionsExcelAsync(CustomersWithoutCollectionsFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomersWithoutCollectionsPdfAsync(CustomersWithoutCollectionsFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 14. Inactive Customers Report
    Task<Result<InactiveCustomersReportDto>> GetInactiveCustomersAsync(InactiveCustomersFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportInactiveCustomersExcelAsync(InactiveCustomersFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportInactiveCustomersPdfAsync(InactiveCustomersFilterRequest request, bool isRtl = false, CancellationToken ct = default);

    // 15. New Customers by Representative Report
    Task<Result<NewCustomersByRepresentativeReportDto>> GetNewCustomersByRepresentativeAsync(NewCustomersByRepresentativeFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportNewCustomersByRepresentativeExcelAsync(NewCustomersByRepresentativeFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportNewCustomersByRepresentativePdfAsync(NewCustomersByRepresentativeFilterRequest request, bool isRtl = false, CancellationToken ct = default);
}
