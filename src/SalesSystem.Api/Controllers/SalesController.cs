using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Application.Modules.Sales;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Sales;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/sales")]
public sealed class SalesController(
    ISalesInvoiceService invoiceService,
    ISalesReturnService returnService,
    ICustomerLedgerService customerLedgerService,
    IAccountStatementService statementService) : ControllerBase
{
    // Sales Invoices
    [HttpGet("invoices/defaults")]
    public async Task<IActionResult> GetDefaults([FromQuery] int? salesRepresentativeId, CancellationToken ct) =>
        (await invoiceService.GetDefaultsAsync(salesRepresentativeId, ct)).ToActionResult(HttpContext);

    [HttpPost("invoices/calculate")]
    public async Task<IActionResult> CalculateSummary([FromBody] CalculateSalesInvoiceSummaryRequest request, CancellationToken ct) =>
        (await invoiceService.CalculateSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("invoices")]
    public async Task<IActionResult> GetInvoices([FromQuery] SalesInvoiceFilterRequest request, CancellationToken ct) =>
        (await invoiceService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("invoices/{id:int}")]
    public async Task<IActionResult> GetInvoiceById(int id, CancellationToken ct) =>
        (await invoiceService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("invoices")]
    public async Task<IActionResult> CreateInvoice([FromBody] CreateSalesInvoiceRequest request, CancellationToken ct) =>
        (await invoiceService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("invoices/{id:int}")]
    public async Task<IActionResult> UpdateInvoice(int id, [FromBody] UpdateSalesInvoiceRequest request, CancellationToken ct) =>
        (await invoiceService.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("invoices/{id:int}")]
    public async Task<IActionResult> DeleteInvoice(int id, CancellationToken ct) =>
        (await invoiceService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("invoices/{id:int}/approve")]
    public async Task<IActionResult> ApproveInvoice(int id, [FromBody] ApproveDocumentRequest request, CancellationToken ct) =>
        (await invoiceService.ApproveAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpPost("invoices/{id:int}/cancel")]
    public async Task<IActionResult> CancelInvoice(int id, [FromBody] CancelDocumentRequest request, CancellationToken ct) =>
        (await invoiceService.CancelAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpGet("invoices/export/excel")]
    public async Task<IActionResult> ExportInvoicesExcel([FromQuery] SalesInvoiceFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await invoiceService.ExportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("invoices/export/pdf")]
    public async Task<IActionResult> ExportInvoicesPdf([FromQuery] SalesInvoiceFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await invoiceService.ExportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("invoices/{id:int}/pdf")]
    public async Task<IActionResult> ExportInvoiceDocumentPdf(int id, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await invoiceService.ExportDocumentPdfAsync(id, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Sales Returns
    [HttpGet("returns")]
    public async Task<IActionResult> GetReturns([FromQuery] SalesReturnFilterRequest request, CancellationToken ct) =>
        (await returnService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("returns/{id:int}")]
    public async Task<IActionResult> GetReturnById(int id, CancellationToken ct) =>
        (await returnService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("returns")]
    public async Task<IActionResult> CreateReturn([FromBody] CreateSalesReturnRequest request, CancellationToken ct) =>
        (await returnService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpDelete("returns/{id:int}")]
    public async Task<IActionResult> DeleteReturn(int id, CancellationToken ct) =>
        (await returnService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("returns/{id:int}/approve")]
    public async Task<IActionResult> ApproveReturn(int id, [FromBody] ApproveDocumentRequest request, CancellationToken ct) =>
        (await returnService.ApproveAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpPost("returns/{id:int}/cancel")]
    public async Task<IActionResult> CancelReturn(int id, [FromBody] CancelDocumentRequest request, CancellationToken ct) =>
        (await returnService.CancelAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpGet("returns/export/excel")]
    public async Task<IActionResult> ExportReturnsExcel([FromQuery] SalesReturnFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await returnService.ExportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("returns/export/pdf")]
    public async Task<IActionResult> ExportReturnsPdf([FromQuery] SalesReturnFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await returnService.ExportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("returns/{id:int}/pdf")]
    public async Task<IActionResult> ExportReturnDocumentPdf(int id, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await returnService.ExportDocumentPdfAsync(id, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Customer Credit Status, Balances & Ledger
    [HttpGet("customers/{customerId:int}/credit-status")]
    public async Task<IActionResult> GetCustomerCreditStatus(int customerId, CancellationToken ct) =>
        (await customerLedgerService.GetCustomerCreditStatusAsync(customerId, ct)).ToActionResult(HttpContext);

    [HttpGet("customers/balances")]
    public async Task<IActionResult> GetCustomerBalances([FromQuery] CustomerBalanceFilterRequest request, CancellationToken ct) =>
        (await customerLedgerService.GetCustomerBalancesAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("customers/statement-summary")]
    public async Task<IActionResult> GetCustomerStatementSummary([FromQuery] AccountStatementSummaryRequest request, CancellationToken ct) =>
        (await statementService.GetCustomerStatementSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("customers/ledger")]
    public async Task<IActionResult> GetCustomerLedger([FromQuery] CustomerTransactionFilterRequest request, CancellationToken ct) =>
        (await customerLedgerService.GetCustomerLedgerAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("customers/ledger/flat")]
    public async Task<IActionResult> GetCustomerFlatStatement([FromQuery] CustomerTransactionFilterRequest request, CancellationToken ct) =>
        (await customerLedgerService.GetCustomerFlatStatementAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("customers/ledger/export/excel")]
    public async Task<IActionResult> ExportCustomerLedgerExcel([FromQuery] CustomerTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await customerLedgerService.ExportCustomerLedgerExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("customers/ledger/export/pdf")]
    public async Task<IActionResult> ExportCustomerLedgerPdf([FromQuery] CustomerTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await customerLedgerService.ExportCustomerLedgerPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);
}
