using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.MasterData.Warehouses;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/sales-representatives")]
public sealed class SalesRepresentativesController(ISalesRepresentativeService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] SalesRepresentativeFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateSalesRepresentativeRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateSalesRepresentativeRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);
}

[ApiController]
[Authorize]
[Route("api/v1/warehouses")]
public sealed class WarehousesController(IWarehouseService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] WarehouseFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateWarehouseRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateWarehouseRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExcel([FromQuery] WarehouseFilterRequest request, CancellationToken ct) =>
        (await service.ExportExcelAsync(request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] WarehouseFilterRequest request, [FromQuery] bool isRtl = false, CancellationToken ct = default) =>
        (await service.ExportPdfAsync(request, isRtl, ct)).ToFileActionResult(HttpContext);
}
