using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.MasterData.Employees;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/employees")]
public sealed class EmployeesController(IEmployeeService employeeService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetEmployees([FromQuery] EmployeeFilterRequest request, CancellationToken ct) =>
        (await employeeService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetEmployeeById(int id, CancellationToken ct) =>
        (await employeeService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> CreateEmployee([FromBody] CreateEmployeeRequest request, CancellationToken ct) =>
        (await employeeService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateEmployee(int id, [FromBody] UpdateEmployeeRequest request, CancellationToken ct) =>
        (await employeeService.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteEmployee(int id, CancellationToken ct) =>
        (await employeeService.DeleteAsync(id, ct)).ToActionResult(HttpContext);
}
