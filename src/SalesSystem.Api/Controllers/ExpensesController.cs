using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Contracts.Inventory;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/expenses")]
public sealed class ExpensesController(
    IExpenseCategoryService categoryService,
    IExpenseService expenseService) : ControllerBase
{
    // Expense Categories CRUD
    [HttpGet("categories")]
    public async Task<IActionResult> GetCategories([FromQuery] ExpenseCategoryFilterRequest request, CancellationToken ct) =>
        (await categoryService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("categories/{id:int}")]
    public async Task<IActionResult> GetCategoryById(int id, CancellationToken ct) =>
        (await categoryService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("categories")]
    public async Task<IActionResult> CreateCategory([FromBody] CreateExpenseCategoryRequest request, CancellationToken ct) =>
        (await categoryService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("categories/{id:int}")]
    public async Task<IActionResult> UpdateCategory(int id, [FromBody] UpdateExpenseCategoryRequest request, CancellationToken ct) =>
        (await categoryService.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("categories/{id:int}")]
    public async Task<IActionResult> DeleteCategory(int id, CancellationToken ct) =>
        (await categoryService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    // Expenses Registration & Approval Workflow
    [HttpGet]
    public async Task<IActionResult> GetExpenses([FromQuery] ExpenseFilterRequest request, CancellationToken ct) =>
        (await expenseService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetExpenseById(int id, CancellationToken ct) =>
        (await expenseService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> CreateExpense([FromBody] CreateExpenseRequest request, CancellationToken ct) =>
        (await expenseService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateExpense(int id, [FromBody] UpdateExpenseRequest request, CancellationToken ct) =>
        (await expenseService.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteExpense(int id, CancellationToken ct) =>
        (await expenseService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("{id:int}/approve")]
    public async Task<IActionResult> ApproveExpense(int id, [FromBody] ApproveDocumentRequest request, CancellationToken ct) =>
        (await expenseService.ApproveAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> CancelExpense(int id, [FromBody] CancelDocumentRequest request, CancellationToken ct) =>
        (await expenseService.CancelAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExpensesExcel([FromQuery] ExpenseFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await expenseService.ExportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportExpensesPdf([FromQuery] ExpenseFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await expenseService.ExportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    // Expense Reports (Operating + Non-Duplicated Purchase Inventory Expenses)
    [HttpGet("report")]
    public async Task<IActionResult> GetReport([FromQuery] ExpenseReportFilterRequest request, CancellationToken ct) =>
        (await expenseService.GetReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("report/export/excel")]
    public async Task<IActionResult> ExportReportExcel([FromQuery] ExpenseReportFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await expenseService.ExportReportExcelAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);

    [HttpGet("report/export/pdf")]
    public async Task<IActionResult> ExportReportPdf([FromQuery] ExpenseReportFilterRequest request, [FromQuery] string lang = "en", CancellationToken ct = default) =>
        (await expenseService.ExportReportPdfAsync(request, lang.Equals("ar", StringComparison.OrdinalIgnoreCase), ct)).ToFileActionResult(HttpContext);
}
