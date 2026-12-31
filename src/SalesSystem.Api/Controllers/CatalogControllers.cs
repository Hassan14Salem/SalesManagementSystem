using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.MasterData.Catalog;
using SalesSystem.Contracts.MasterData;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/categories")]
public sealed class CategoriesController(IProductCategoryService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] ProductCategoryFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateProductCategoryRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductCategoryRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);
}

[ApiController]
[Authorize]
[Route("api/v1/units")]
public sealed class UnitsController(IUnitService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] UnitFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateUnitRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateUnitRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);
}

[ApiController]
[Authorize]
[Route("api/v1/products")]
public sealed class ProductsController(IProductService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] ProductFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateProductRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExcel([FromQuery] ProductFilterRequest request, CancellationToken ct) =>
        (await service.ExportExcelAsync(request, ct)).ToFileActionResult(HttpContext);

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportPdf([FromQuery] ProductFilterRequest request, [FromQuery] bool isRtl = false, CancellationToken ct = default) =>
        (await service.ExportPdfAsync(request, isRtl, ct)).ToFileActionResult(HttpContext);
}

[ApiController]
[Authorize]
[Route("api/v1/product-batches")]
public sealed class ProductBatchesController(IProductBatchService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetPaged([FromQuery] ProductBatchFilterRequest request, CancellationToken ct) =>
        (await service.GetPagedAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct) =>
        (await service.GetByIdAsync(id, ct)).ToActionResult(HttpContext);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateProductBatchRequest request, CancellationToken ct) =>
        (await service.CreateAsync(request, ct)).ToActionResult(HttpContext, StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateProductBatchRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(id, request, ct)).ToActionResult(HttpContext);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        (await service.DeleteAsync(id, ct)).ToActionResult(HttpContext);

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExcel([FromQuery] ProductBatchFilterRequest request, CancellationToken ct) =>
        (await service.ExportExcelAsync(request, ct)).ToFileActionResult(HttpContext);
}
