using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Reports;
using SalesSystem.Contracts.Reports;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/reports")]
public sealed class ReportsController(IReportService reportService) : ControllerBase
{
    // 1. Representative Performance
    [HttpGet("representative-performance")]
    public async Task<IActionResult> GetRepresentativePerformance(
        [FromQuery] RepresentativePerformanceFilterRequest request, CancellationToken ct) =>
        (await reportService.GetRepresentativePerformanceAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("representative-performance/export/excel")]
    public async Task<IActionResult> ExportRepresentativePerformanceExcel(
        [FromQuery] RepresentativePerformanceFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportRepresentativePerformanceExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("representative-performance/export/pdf")]
    public async Task<IActionResult> ExportRepresentativePerformancePdf(
        [FromQuery] RepresentativePerformanceFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportRepresentativePerformancePdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 2. Customer Performance
    [HttpGet("customer-performance")]
    public async Task<IActionResult> GetCustomerPerformance(
        [FromQuery] CustomerPerformanceFilterRequest request, CancellationToken ct) =>
        (await reportService.GetCustomerPerformanceAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("customer-performance/export/excel")]
    public async Task<IActionResult> ExportCustomerPerformanceExcel(
        [FromQuery] CustomerPerformanceFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportCustomerPerformanceExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("customer-performance/export/pdf")]
    public async Task<IActionResult> ExportCustomerPerformancePdf(
        [FromQuery] CustomerPerformanceFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportCustomerPerformancePdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 3. Product Performance
    [HttpGet("product-performance")]
    public async Task<IActionResult> GetProductPerformance(
        [FromQuery] ProductPerformanceFilterRequest request, CancellationToken ct) =>
        (await reportService.GetProductPerformanceAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("product-performance/{productId:int}/reps")]
    public async Task<IActionResult> GetProductRepresentativeBreakdown(
        [FromRoute] int productId,
        [FromQuery] ProductPerformanceFilterRequest request,
        CancellationToken ct) =>
        (await reportService.GetProductRepresentativeBreakdownAsync(productId, request, ct)).ToActionResult(HttpContext);

    [HttpGet("product-performance/export/excel")]
    public async Task<IActionResult> ExportProductPerformanceExcel(
        [FromQuery] ProductPerformanceFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportProductPerformanceExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("product-performance/export/pdf")]
    public async Task<IActionResult> ExportProductPerformancePdf(
        [FromQuery] ProductPerformanceFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportProductPerformancePdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 4. Sales Report
    [HttpGet("sales")]
    public async Task<IActionResult> GetSalesReport(
        [FromQuery] SalesReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetSalesReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("sales/export/excel")]
    public async Task<IActionResult> ExportSalesExcel(
        [FromQuery] SalesReportFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportSalesExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("sales/export/pdf")]
    public async Task<IActionResult> ExportSalesPdf(
        [FromQuery] SalesReportFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportSalesPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 5. Purchases Report
    [HttpGet("purchases")]
    public async Task<IActionResult> GetPurchasesReport(
        [FromQuery] PurchasesReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetPurchasesReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("purchases/export/excel")]
    public async Task<IActionResult> ExportPurchasesExcel(
        [FromQuery] PurchasesReportFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportPurchasesExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("purchases/export/pdf")]
    public async Task<IActionResult> ExportPurchasesPdf(
        [FromQuery] PurchasesReportFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportPurchasesPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 6. Inventory Report
    [HttpGet("inventory")]
    public async Task<IActionResult> GetInventoryReport(
        [FromQuery] InventoryReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetInventoryReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("inventory/export/excel")]
    public async Task<IActionResult> ExportInventoryExcel(
        [FromQuery] InventoryReportFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportInventoryExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("inventory/export/pdf")]
    public async Task<IActionResult> ExportInventoryPdf(
        [FromQuery] InventoryReportFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportInventoryPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 7. Party Balances Report
    [HttpGet("party-balances")]
    public async Task<IActionResult> GetPartyBalancesReport(
        [FromQuery] PartyBalancesReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetPartyBalancesReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("party-balances/export/excel")]
    public async Task<IActionResult> ExportPartyBalancesExcel(
        [FromQuery] PartyBalancesReportFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportPartyBalancesExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("party-balances/export/pdf")]
    public async Task<IActionResult> ExportPartyBalancesPdf(
        [FromQuery] PartyBalancesReportFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportPartyBalancesPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 8. Cash & Bank Report
    [HttpGet("cash-bank")]
    public async Task<IActionResult> GetCashBankReport(
        [FromQuery] CashAndBankReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetCashAndBankReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("cash-bank/export/excel")]
    public async Task<IActionResult> ExportCashBankExcel(
        [FromQuery] CashAndBankReportFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportCashAndBankExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("cash-bank/export/pdf")]
    public async Task<IActionResult> ExportCashBankPdf(
        [FromQuery] CashAndBankReportFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportCashAndBankPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 9. Expenses Report
    [HttpGet("expenses")]
    public async Task<IActionResult> GetExpensesReport(
        [FromQuery] ExpensesReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetExpensesReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("expenses/export/excel")]
    public async Task<IActionResult> ExportExpensesExcel(
        [FromQuery] ExpensesReportFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportExpensesExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("expenses/export/pdf")]
    public async Task<IActionResult> ExportExpensesPdf(
        [FromQuery] ExpensesReportFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportExpensesPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 10. Master Data Summary Report
    [HttpGet("master-data-summary")]
    public async Task<IActionResult> GetMasterDataSummary(
        [FromQuery] MasterDataSummaryFilterRequest request, CancellationToken ct) =>
        (await reportService.GetMasterDataSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("master-data-summary/export/excel")]
    public async Task<IActionResult> ExportMasterDataSummaryExcel(
        [FromQuery] MasterDataSummaryFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportMasterDataSummaryExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("master-data-summary/export/pdf")]
    public async Task<IActionResult> ExportMasterDataSummaryPdf(
        [FromQuery] MasterDataSummaryFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportMasterDataSummaryPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 11. Non-Selling Products Report
    [HttpGet("non-selling-products")]
    public async Task<IActionResult> GetNonSellingProducts(
        [FromQuery] NonSellingProductsFilterRequest request, CancellationToken ct) =>
        (await reportService.GetNonSellingProductsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("non-selling-products/export/excel")]
    public async Task<IActionResult> ExportNonSellingProductsExcel(
        [FromQuery] NonSellingProductsFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportNonSellingProductsExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("non-selling-products/export/pdf")]
    public async Task<IActionResult> ExportNonSellingProductsPdf(
        [FromQuery] NonSellingProductsFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportNonSellingProductsPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 12. Vehicle Performance Report
    [HttpGet("vehicle-performance")]
    public async Task<IActionResult> GetVehiclePerformance(
        [FromQuery] VehiclePerformanceFilterRequest request, CancellationToken ct) =>
        (await reportService.GetVehiclePerformanceAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("vehicle-performance/export/excel")]
    public async Task<IActionResult> ExportVehiclePerformanceExcel(
        [FromQuery] VehiclePerformanceFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportVehiclePerformanceExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("vehicle-performance/export/pdf")]
    public async Task<IActionResult> ExportVehiclePerformancePdf(
        [FromQuery] VehiclePerformanceFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportVehiclePerformancePdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 13. Customers Without Collections Report
    [HttpGet("customers-without-collections")]
    public async Task<IActionResult> GetCustomersWithoutCollections(
        [FromQuery] CustomersWithoutCollectionsFilterRequest request, CancellationToken ct) =>
        (await reportService.GetCustomersWithoutCollectionsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("customers-without-collections/export/excel")]
    public async Task<IActionResult> ExportCustomersWithoutCollectionsExcel(
        [FromQuery] CustomersWithoutCollectionsFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportCustomersWithoutCollectionsExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("customers-without-collections/export/pdf")]
    public async Task<IActionResult> ExportCustomersWithoutCollectionsPdf(
        [FromQuery] CustomersWithoutCollectionsFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportCustomersWithoutCollectionsPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 14. Inactive Customers Report
    [HttpGet("inactive-customers")]
    public async Task<IActionResult> GetInactiveCustomers(
        [FromQuery] InactiveCustomersFilterRequest request, CancellationToken ct) =>
        (await reportService.GetInactiveCustomersAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("inactive-customers/export/excel")]
    public async Task<IActionResult> ExportInactiveCustomersExcel(
        [FromQuery] InactiveCustomersFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportInactiveCustomersExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("inactive-customers/export/pdf")]
    public async Task<IActionResult> ExportInactiveCustomersPdf(
        [FromQuery] InactiveCustomersFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportInactiveCustomersPdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // 15. New Customers by Representative Report
    [HttpGet("new-customers-by-representative")]
    public async Task<IActionResult> GetNewCustomersByRepresentative(
        [FromQuery] NewCustomersByRepresentativeFilterRequest request, CancellationToken ct) =>
        (await reportService.GetNewCustomersByRepresentativeAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("new-customers-by-representative/export/excel")]
    public async Task<IActionResult> ExportNewCustomersByRepresentativeExcel(
        [FromQuery] NewCustomersByRepresentativeFilterRequest request,
        CancellationToken ct = default) =>
        (await reportService.ExportNewCustomersByRepresentativeExcelAsync(
            request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("new-customers-by-representative/export/pdf")]
    public async Task<IActionResult> ExportNewCustomersByRepresentativePdf(
        [FromQuery] NewCustomersByRepresentativeFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await reportService.ExportNewCustomersByRepresentativePdfAsync(
            request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);
}
