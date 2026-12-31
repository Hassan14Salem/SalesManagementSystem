using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Vehicles;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.Vehicles;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/vehicle-expenses")]
public sealed class VehicleExpensesController(IVehicleExpenseService expenseService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetExpenses([FromQuery] VehicleExpenseFilterRequest request, CancellationToken ct) =>
        (await expenseService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetExpenseById(int id, CancellationToken ct) =>
        (await expenseService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> CreateExpense([FromBody] CreateVehicleExpenseRequest request, CancellationToken ct) =>
        (await expenseService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateExpense(int id, [FromBody] UpdateVehicleExpenseRequest request, CancellationToken ct) =>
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
}
