using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Financial;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/salaries")]
public sealed class SalariesController(ICompensationReadService compensationService) : ControllerBase
{
    [HttpGet("representatives")]
    public async Task<IActionResult> GetRepresentativeSalaries([FromQuery] RepresentativeCompensationFilterRequest request, CancellationToken ct) =>
        (await compensationService.GetRepresentativeSalariesAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("employees")]
    public async Task<IActionResult> GetEmployeeSalaries([FromQuery] EmployeeCompensationFilterRequest request, CancellationToken ct) =>
        (await compensationService.GetEmployeeSalariesAsync(request, ct)).ToActionResult(HttpContext);
}
