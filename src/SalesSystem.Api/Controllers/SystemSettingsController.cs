using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Modules.Settings;
using SalesSystem.Contracts.Settings;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/settings")]
public sealed class SystemSettingsController(
    ISystemSettingsService service,
    ISystemSettingsAccessor accessor) : ControllerBase
{
    [HttpGet("runtime")]
    public async Task<IActionResult> GetRuntime(CancellationToken ct) =>
        (await service.GetRuntimeAsync(ct)).ToActionResult(HttpContext);

    [HttpGet("financial-year")]
    public async Task<IActionResult> GetActiveFinancialYear(CancellationToken ct) =>
        Ok(await accessor.GetActiveFinancialYearPeriodAsync(ct));

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        (await service.GetAsync(ct)).ToActionResult(HttpContext);

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateSystemSettingsRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(request, ct)).ToActionResult(HttpContext);
}
