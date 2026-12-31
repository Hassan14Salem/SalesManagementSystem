using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Sales;
using SalesSystem.Contracts.Sales;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/sales-targets")]
public sealed class SalesTargetsController(ISalesTargetService targetService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetTargets([FromQuery] SalesTargetFilterRequest request, CancellationToken ct) =>
        (await targetService.GetTargetsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("representative/{representativeId:int}/year/{year:int}")]
    public async Task<IActionResult> GetTargetByRepAndYear(int representativeId, int year, CancellationToken ct) =>
        (await targetService.GetTargetByRepAndYearAsync(representativeId, year, ct)).ToActionResult(HttpContext);

    [HttpGet("representative/{representativeId:int}/year/{year:int}/history")]
    public async Task<IActionResult> GetTargetHistory(int representativeId, int year, CancellationToken ct) =>
        (await targetService.GetTargetHistoryAsync(representativeId, year, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> SetTarget([FromBody] SetSalesRepresentativeTargetRequest request, CancellationToken ct) =>
        (await targetService.SetTargetAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status200OK);
}
