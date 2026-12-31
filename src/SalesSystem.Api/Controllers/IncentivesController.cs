using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Contracts.Financial;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/incentives")]
public sealed class IncentivesController(ICompensationReadService compensationService) : ControllerBase
{
    [HttpGet("representatives")]
    public async Task<IActionResult> GetRepresentativeIncentives([FromQuery] RepresentativeCompensationFilterRequest request, CancellationToken ct) =>
        (await compensationService.GetRepresentativeIncentivesAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("employees")]
    public async Task<IActionResult> GetEmployeeIncentives([FromQuery] EmployeeCompensationFilterRequest request, CancellationToken ct) =>
        (await compensationService.GetEmployeeIncentivesAsync(request, ct)).ToActionResult(HttpContext);
}
