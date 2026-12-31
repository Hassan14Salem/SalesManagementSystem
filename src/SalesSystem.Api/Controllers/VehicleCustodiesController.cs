using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Vehicles;
using SalesSystem.Contracts.Vehicles;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/vehicle-custodies")]
public sealed class VehicleCustodiesController(IVehicleCustodyService custodyService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetCustodies([FromQuery] VehicleWeeklyCustodyFilterRequest request, CancellationToken ct) =>
        (await custodyService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetCustodyById(int id, CancellationToken ct) =>
        (await custodyService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}/preview")]
    public async Task<IActionResult> GetCustodyPreview(int id, CancellationToken ct) =>
        (await custodyService.GetWeeklyCustodyPreviewAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost("disburse")]
    public async Task<IActionResult> DisburseCustody([FromBody] DisburseWeeklyCustodyRequest request, CancellationToken ct) =>
        (await custodyService.DisburseWeeklyCustodyAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPost("settle")]
    public async Task<IActionResult> SettleCustody([FromBody] SettleWeeklyCustodyRequest request, CancellationToken ct) =>
        (await custodyService.SettleWeeklyCustodyAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("cancel-settlement")]
    public async Task<IActionResult> CancelSettlement([FromBody] CancelWeeklyCustodySettlementRequest request, CancellationToken ct) =>
        (await custodyService.CancelWeeklyCustodySettlementAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("handover")]
    public async Task<IActionResult> HandoverCustody([FromBody] HandoverCustodyRequest request, CancellationToken ct) =>
        (await custodyService.HandoverOpenCustodyAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}/handovers")]
    public async Task<IActionResult> GetHandovers(int id, CancellationToken ct) =>
        (await custodyService.GetHandoversAsync(id, ct)).ToActionResult(HttpContext);
}
