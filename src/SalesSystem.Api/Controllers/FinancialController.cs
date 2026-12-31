using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/financial")]
public sealed class FinancialController(
    IFinancialAccountService accountService,
    IFinancialPostingService postingService,
    IFinancialVoucherService voucherService,
    IAccountStatementService statementService) : ControllerBase
{
    // Summary & Singleton Main Cash Treasury
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct) =>
        (await postingService.GetSummaryAsync(ct)).ToActionResult(HttpContext);

    [HttpGet("treasury")]
    public async Task<IActionResult> GetCashTreasury(CancellationToken ct) =>
        (await accountService.GetCashTreasuryAsync(ct)).ToActionResult(HttpContext);

    [HttpPut("treasury")]
    public async Task<IActionResult> UpdateCashTreasury([FromBody] UpdateCashTreasuryRequest request, CancellationToken ct) =>
        (await accountService.UpdateCashTreasuryAsync(request, ct)).ToActionResult(HttpContext);

    // Bank Accounts
    [HttpGet("bank-accounts")]
    public async Task<IActionResult> GetBankAccounts([FromQuery] BankAccountFilterRequest request, CancellationToken ct) =>
        (await accountService.GetBankAccountsPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("bank-accounts/{id:int}")]
    public async Task<IActionResult> GetBankAccountById(int id, CancellationToken ct) =>
        (await accountService.GetBankAccountByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("bank-accounts")]
    public async Task<IActionResult> CreateBankAccount([FromBody] CreateBankAccountRequest request, CancellationToken ct) =>
        (await accountService.CreateBankAccountAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("bank-accounts/{id:int}")]
    public async Task<IActionResult> UpdateBankAccount(int id, [FromBody] UpdateBankAccountRequest request, CancellationToken ct) =>
        (await accountService.UpdateBankAccountAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("bank-accounts/{id:int}")]
    public async Task<IActionResult> DeleteBankAccount(int id, CancellationToken ct) =>
        (await accountService.DeleteBankAccountAsync(id, ct)).ToActionResult(HttpContext);

    // Financial Vouchers
    [HttpGet("vouchers")]
    public async Task<IActionResult> GetVouchers([FromQuery] FinancialVoucherFilterRequest request, CancellationToken ct) =>
        (await voucherService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("vouchers/summary")]
    public async Task<IActionResult> GetVouchersSummary([FromQuery] FinancialVoucherFilterRequest request, CancellationToken ct) =>
        (await voucherService.GetVouchersSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("vouchers/{id:int}")]
    public async Task<IActionResult> GetVoucherById(int id, CancellationToken ct) =>
        (await voucherService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("vouchers")]
    public async Task<IActionResult> CreateVoucher([FromBody] CreateFinancialVoucherRequest request, CancellationToken ct) =>
        (await voucherService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpDelete("vouchers/{id:int}")]
    public async Task<IActionResult> DeleteVoucher(int id, CancellationToken ct) =>
        (await voucherService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("vouchers/{id:int}/approve")]
    public async Task<IActionResult> ApproveVoucher(int id, [FromBody] ApproveDocumentRequest request, CancellationToken ct) =>
        (await voucherService.ApproveAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpPost("vouchers/{id:int}/cancel")]
    public async Task<IActionResult> CancelVoucher(int id, [FromBody] CancelDocumentRequest request, CancellationToken ct) =>
        (await voucherService.CancelAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpGet("vouchers/export/excel")]
    public async Task<IActionResult> ExportVouchersExcel([FromQuery] FinancialVoucherFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await voucherService.ExportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("vouchers/export/pdf")]
    public async Task<IActionResult> ExportVouchersPdf([FromQuery] FinancialVoucherFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await voucherService.ExportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Financial Transactions Ledger
    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions([FromQuery] FinancialTransactionFilterRequest request, CancellationToken ct) =>
        (await postingService.GetTransactionsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("transactions/export/excel")]
    public async Task<IActionResult> ExportTransactionsExcel([FromQuery] FinancialTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await postingService.ExportTransactionsExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("transactions/export/pdf")]
    public async Task<IActionResult> ExportTransactionsPdf([FromQuery] FinancialTransactionFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await postingService.ExportTransactionsPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Customer & Supplier Account Statements
    [HttpGet("statements/customer")]
    public async Task<IActionResult> GetCustomerStatement([FromQuery] AccountStatementFilterRequest request, CancellationToken ct) =>
        (await statementService.GetCustomerStatementAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("statements/customer/summary")]
    public async Task<IActionResult> GetCustomerStatementSummary([FromQuery] AccountStatementSummaryRequest request, CancellationToken ct) =>
        (await statementService.GetCustomerStatementSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("statements/customer/export/excel")]
    public async Task<IActionResult> ExportCustomerStatementExcel([FromQuery] AccountStatementFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await statementService.ExportCustomerStatementExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("statements/customer/export/pdf")]
    public async Task<IActionResult> ExportCustomerStatementPdf([FromQuery] AccountStatementFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await statementService.ExportCustomerStatementPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("statements/supplier")]
    public async Task<IActionResult> GetSupplierStatement([FromQuery] AccountStatementFilterRequest request, CancellationToken ct) =>
        (await statementService.GetSupplierStatementAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("statements/supplier/summary")]
    public async Task<IActionResult> GetSupplierStatementSummary([FromQuery] AccountStatementSummaryRequest request, CancellationToken ct) =>
        (await statementService.GetSupplierStatementSummaryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("statements/supplier/export/excel")]
    public async Task<IActionResult> ExportSupplierStatementExcel([FromQuery] AccountStatementFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await statementService.ExportSupplierStatementExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("statements/supplier/export/pdf")]
    public async Task<IActionResult> ExportSupplierStatementPdf([FromQuery] AccountStatementFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await statementService.ExportSupplierStatementPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);
}
