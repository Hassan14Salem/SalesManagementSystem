using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.MasterData.Partners;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/customers")]
public sealed class CustomersController(ICustomerService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] CustomerFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCustomerRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateCustomerRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}/rep-history")]
    public async Task<IActionResult> GetAssignmentHistory(int id, CancellationToken ct) =>
        (await service.GetAssignmentHistoryAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExcel([FromQuery] CustomerFilterRequest request, CancellationToken ct) =>
        (await service.ExportExcelAsync(request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] CustomerFilterRequest request, [FromQuery] bool isRtl = false, CancellationToken ct = default) =>
        (await service.ExportPdfAsync(request, isRtl, ct)).ToFileActionResult(HttpContext);
}

[ApiController]
[Authorize]
[Route("api/v1/suppliers")]
public sealed class SuppliersController(ISupplierService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] SupplierFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateSupplierRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateSupplierRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExcel([FromQuery] SupplierFilterRequest request, CancellationToken ct) =>
        (await service.ExportExcelAsync(request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] SupplierFilterRequest request, [FromQuery] bool isRtl = false, CancellationToken ct = default) =>
        (await service.ExportPdfAsync(request, isRtl, ct)).ToFileActionResult(HttpContext);
}
