using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Vehicles;
using SalesSystem.Contracts.Vehicles;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/vehicles")]
public sealed class VehiclesController(IVehicleService vehicleService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetVehicles([FromQuery] VehicleFilterRequest request, CancellationToken ct) =>
        (await vehicleService.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetVehicleById(int id, CancellationToken ct) =>
        (await vehicleService.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> CreateVehicle([FromBody] CreateVehicleRequest request, CancellationToken ct) =>
        (await vehicleService.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateVehicle(int id, [FromBody] UpdateVehicleRequest request, CancellationToken ct) =>
        (await vehicleService.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteVehicle(int id, CancellationToken ct) =>
        (await vehicleService.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    // Vehicle Assignment Endpoints
    [HttpPost("assignments")]
    public async Task<IActionResult> AssignVehicle([FromBody] AssignVehicleRequest request, CancellationToken ct) =>
        (await vehicleService.AssignVehicleAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("assignments/end")]
    public async Task<IActionResult> EndAssignment([FromBody] EndVehicleAssignmentRequest request, CancellationToken ct) =>
        (await vehicleService.EndAssignmentAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}/assignments")]
    public async Task<IActionResult> GetAssignments(int id, CancellationToken ct) =>
        (await vehicleService.GetAssignmentsAsync(id, ct)).ToActionResult(HttpContext);

    // Odometer Log Endpoints
    [HttpPost("odometer")]
    public async Task<IActionResult> RecordOdometerReading([FromBody] RecordOdometerReadingRequest request, CancellationToken ct) =>
        (await vehicleService.RecordOdometerReadingAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("odometer/correct")]
    public async Task<IActionResult> CorrectOdometerReading([FromBody] CorrectOdometerReadingRequest request, CancellationToken ct) =>
        (await vehicleService.CorrectOdometerReadingAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}/odometer")]
    public async Task<IActionResult> GetOdometerLogs(int id, CancellationToken ct) =>
        (await vehicleService.GetOdometerLogsAsync(id, ct)).ToActionResult(HttpContext);
}
