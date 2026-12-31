using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Vehicles;
using SalesSystem.Contracts.Vehicles;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/vehicle-reports")]
public sealed class VehicleReportsController(IVehicleReportService reportService) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct) =>
        (await reportService.GetSummaryKpisAsync(ct)).ToActionResult(HttpContext);

    [HttpGet("expenses")]
    public async Task<IActionResult> GetExpenseReport([FromQuery] VehicleReportFilterRequest request, CancellationToken ct) =>
        (await reportService.GetExpenseReportAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("expenses/excel")]
    public async Task<IActionResult> ExportExcel([FromQuery] VehicleReportFilterRequest request, [FromQuery] bool isArabic = true, CancellationToken ct = default) =>
        (await reportService.ExportReportExcelAsync(request, isArabic, ct)).ToFileActionResult(HttpContext);

    [HttpGet("expenses/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] VehicleReportFilterRequest request, [FromQuery] bool isArabic = true, CancellationToken ct = default) =>
        (await reportService.ExportReportPdfAsync(request, isArabic, ct)).ToFileActionResult(HttpContext);
}
