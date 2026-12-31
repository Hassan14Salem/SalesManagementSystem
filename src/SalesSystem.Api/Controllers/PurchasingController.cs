using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Application.Modules.Purchasing;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Purchasing;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/purchasing")]
public sealed class PurchasingController(
    IPurchaseInvoiceService invoiceService,
    IPurchaseReturnService returnService,
    ISupplierPaymentService paymentService,
    IAccountStatementService statementService) : ControllerBase
{
    // Purchase Invoices
    [HttpPost("invoices/calculate")]
    public async Task<IActionResult> CalculateSummary([FromBody] CalculatePurchaseInvoiceSummaryRequest request, CancellationToken ct) =>
        (await invoiceService.CalculateSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("invoices")]
    public async Task<IActionResult> GetInvoices([FromQuery] PurchaseInvoiceFilterRequest request, CancellationToken ct) =>
        (await invoiceService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("invoices/{id:int}")]
    public async Task<IActionResult> GetInvoiceById(int id, CancellationToken ct) =>
        (await invoiceService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("invoices")]
    public async Task<IActionResult> CreateInvoice([FromBody] CreatePurchaseInvoiceRequest request, CancellationToken ct) =>
        (await invoiceService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("invoices/{id:int}")]
    public async Task<IActionResult> UpdateInvoice(int id, [FromBody] UpdatePurchaseInvoiceRequest request, CancellationToken ct) =>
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
    public async Task<IActionResult> ExportInvoicesExcel([FromQuery] PurchaseInvoiceFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await invoiceService.ExportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("invoices/export/pdf")]
    public async Task<IActionResult> ExportInvoicesPdf([FromQuery] PurchaseInvoiceFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await invoiceService.ExportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("invoices/{id:int}/pdf")]
    public async Task<IActionResult> ExportInvoiceDocumentPdf(int id, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await invoiceService.ExportDocumentPdfAsync(id, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Purchase Returns
    [HttpGet("returns")]
    public async Task<IActionResult> GetReturns([FromQuery] PurchaseReturnFilterRequest request, CancellationToken ct) =>
        (await returnService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("returns/{id:int}")]
    public async Task<IActionResult> GetReturnById(int id, CancellationToken ct) =>
        (await returnService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("returns")]
    public async Task<IActionResult> CreateReturn([FromBody] CreatePurchaseReturnRequest request, CancellationToken ct) =>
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
    public async Task<IActionResult> ExportReturnsExcel([FromQuery] PurchaseReturnFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await returnService.ExportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("returns/export/pdf")]
    public async Task<IActionResult> ExportReturnsPdf([FromQuery] PurchaseReturnFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await returnService.ExportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("returns/{id:int}/pdf")]
    public async Task<IActionResult> ExportReturnDocumentPdf(int id, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await returnService.ExportDocumentPdfAsync(id, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Supplier Payments & Balances / Ledger
    [HttpGet("payments")]
    public async Task<IActionResult> GetPayments([FromQuery] SupplierPaymentFilterRequest request, CancellationToken ct) =>
        (await paymentService.GetPaymentsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("payments/summary")]
    public async Task<IActionResult> GetPaymentsSummary([FromQuery] SupplierPaymentFilterRequest request, CancellationToken ct) =>
        (await paymentService.GetPaymentsSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("payments")]
    public async Task<IActionResult> CreatePayment([FromBody] CreateSupplierPaymentRequest request, CancellationToken ct) =>
        (await paymentService.CreatePaymentAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpDelete("payments/{id:int}")]
    public async Task<IActionResult> DeletePayment(int id, CancellationToken ct) =>
        (await paymentService.DeletePaymentAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("payments/{id:int}/approve")]
    public async Task<IActionResult> ApprovePayment(int id, [FromBody] ApproveDocumentRequest request, CancellationToken ct) =>
        (await paymentService.ApprovePaymentAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpPost("payments/{id:int}/cancel")]
    public async Task<IActionResult> CancelPayment(int id, [FromBody] CancelDocumentRequest request, CancellationToken ct) =>
        (await paymentService.CancelPaymentAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpGet("payments/export/excel")]
    public async Task<IActionResult> ExportPaymentsExcel([FromQuery] SupplierPaymentFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await paymentService.ExportPaymentsExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("payments/export/pdf")]
    public async Task<IActionResult> ExportPaymentsPdf([FromQuery] SupplierPaymentFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await paymentService.ExportPaymentsPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("suppliers/balances")]
    public async Task<IActionResult> GetSupplierBalances([FromQuery] SupplierBalanceFilterRequest request, CancellationToken ct) =>
        (await paymentService.GetSupplierBalancesAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("suppliers/statement-summary")]
    public async Task<IActionResult> GetSupplierStatementSummary([FromQuery] AccountStatementSummaryRequest request, CancellationToken ct) =>
        (await statementService.GetSupplierStatementSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("suppliers/ledger")]
    public async Task<IActionResult> GetSupplierLedger([FromQuery] SupplierTransactionFilterRequest request, CancellationToken ct) =>
        (await paymentService.GetSupplierLedgerAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("suppliers/ledger/flat")]
    public async Task<IActionResult> GetSupplierFlatStatement([FromQuery] SupplierTransactionFilterRequest request, CancellationToken ct) =>
        (await paymentService.GetSupplierFlatStatementAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("suppliers/ledger/export/excel")]
    public async Task<IActionResult> ExportSupplierLedgerExcel([FromQuery] SupplierTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await paymentService.ExportSupplierLedgerExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("suppliers/ledger/export/pdf")]
    public async Task<IActionResult> ExportSupplierLedgerPdf([FromQuery] SupplierTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await paymentService.ExportSupplierLedgerPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);
}
