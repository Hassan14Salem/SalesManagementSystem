using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Analytics;
using SalesSystem.Contracts.Analytics;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/analytics")]
public sealed class AnalyticsController(IAnalyticsService analyticsService) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboardAnalytics(
        [FromQuery] AnalyticsFilterRequest request,
        CancellationToken ct) =>
        (await analyticsService.GetDashboardAnalyticsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportDashboardExcel(
        [FromQuery] AnalyticsFilterRequest request,
        CancellationToken ct = default) =>
        (await analyticsService.ExportDashboardExcelAsync(request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportDashboardPdf(
        [FromQuery] AnalyticsFilterRequest request,
        [FromQuery] string lang = "en",
        CancellationToken ct = default) =>
        (await analyticsService.ExportDashboardPdfAsync(
            request,
            lang.Equals("ar", StringComparison.OrdinalIgnoreCase),
            ct)).ToFileActionResult(HttpContext);
}
