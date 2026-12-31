using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Contracts.Inventory;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/inventory")]
public sealed class InventoryController(
    IInventoryDocumentService docService,
    IInventoryQueryService queryService) : ControllerBase
{
    [HttpGet("documents")]
    public async Task<IActionResult> GetDocuments([FromQuery] InventoryDocumentFilterRequest request, CancellationToken ct) =>
        (await docService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("documents/{id:int}")]
    public async Task<IActionResult> GetDocumentById(int id, CancellationToken ct) =>
        (await docService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("documents")]
    public async Task<IActionResult> CreateDocument([FromBody] CreateInventoryDocumentRequest request, CancellationToken ct) =>
        (await docService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("documents/{id:int}")]
    public async Task<IActionResult> UpdateDocument(int id, [FromBody] UpdateInventoryDocumentRequest request, CancellationToken ct) =>
        (await docService.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("documents/{id:int}")]
    public async Task<IActionResult> DeleteDocument(int id, CancellationToken ct) =>
        (await docService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("documents/{id:int}/approve")]
    public async Task<IActionResult> ApproveDocument(int id, [FromBody] ApproveDocumentRequest request, CancellationToken ct) =>
        (await docService.ApproveAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpPost("documents/{id:int}/cancel")]
    public async Task<IActionResult> CancelDocument(int id, [FromBody] CancelDocumentRequest request, CancellationToken ct) =>
        (await docService.CancelAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpGet("documents/export/excel")]
    public async Task<IActionResult> ExportDocumentsExcel([FromQuery] InventoryDocumentFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await docService.ExportDocumentsExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("documents/export/pdf")]
    public async Task<IActionResult> ExportDocumentsPdf([FromQuery] InventoryDocumentFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await docService.ExportDocumentsPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("balances")]
    public async Task<IActionResult> GetBalances([FromQuery] StockBalanceFilterRequest request, CancellationToken ct) =>
        (await queryService.GetStockBalancesAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("balances/export/excel")]
    public async Task<IActionResult> ExportBalancesExcel([FromQuery] StockBalanceFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await queryService.ExportBalancesExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("balances/export/pdf")]
    public async Task<IActionResult> ExportBalancesPdf([FromQuery] StockBalanceFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await queryService.ExportBalancesPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("ledger")]
    public async Task<IActionResult> GetLedger([FromQuery] StockTransactionFilterRequest request, CancellationToken ct) =>
        (await queryService.GetStockLedgerAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("ledger/export/excel")]
    public async Task<IActionResult> ExportLedgerExcel([FromQuery] StockTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await queryService.ExportLedgerExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("ledger/export/pdf")]
    public async Task<IActionResult> ExportLedgerPdf([FromQuery] StockTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await queryService.ExportLedgerPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("expiry-report")]
    public async Task<IActionResult> GetExpiryReport([FromQuery] BatchExpiryReportFilterRequest request, CancellationToken ct) =>
        (await queryService.GetExpiryReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("expiry-report/export/excel")]
    public async Task<IActionResult> ExportExpiryExcel([FromQuery] BatchExpiryReportFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await queryService.ExportExpiryExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("expiry-report/export/pdf")]
    public async Task<IActionResult> ExportExpiryPdf([FromQuery] BatchExpiryReportFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await queryService.ExportExpiryPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);
}
