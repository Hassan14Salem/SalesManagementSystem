using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.OpeningBalances;
using SalesSystem.Contracts.Import;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/opening-balances")]
public sealed class OpeningBalancesController(IOpeningBalanceService openingBalanceService) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct)
    {
        var result = await openingBalanceService.GetSummaryAsync(ct);
        return result.ToActionResult(HttpContext);
    }

    [HttpPost("inventory")]
    public async Task<IActionResult> CreateInventoryOpening([FromBody] CreateInventoryOpeningBalanceRequest request, CancellationToken ct)
    {
        var result = await openingBalanceService.CreateInventoryOpeningAsync(request, ct);
        return result.ToActionResult(HttpContext, StatusCodes.Status201Created);
    }

    [HttpPost("financial")]
    public async Task<IActionResult> CreateFinancialOpening([FromBody] CreateFinancialOpeningBalanceRequest request, CancellationToken ct)
    {
        var result = await openingBalanceService.CreateFinancialOpeningAsync(request, ct);
        return result.ToActionResult(HttpContext, StatusCodes.Status201Created);
    }
}
