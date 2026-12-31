using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.Import;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Import;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/import")]
public sealed class ImportController(IDataImportService importService) : ControllerBase
{
    [HttpGet("template/{type}")]
    public IActionResult GetTemplate([FromRoute] ImportType type)
    {
        var file = importService.GenerateTemplate(type);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpPost("preview/{type}")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Preview([FromRoute] ImportType type, IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ApiError(
                "Import.NoFile",
                "Please select an Excel (.xlsx) file to upload.",
                ErrorType.Validation));
        }

        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ApiError(
                "Import.InvalidExtension",
                "Only .xlsx files are supported.",
                ErrorType.Validation));
        }

        using var stream = file.OpenReadStream();
        var result = await importService.PreviewImportAsync(type, stream, ct);
        return result.ToActionResult(HttpContext);
    }

    [HttpPost("preview-json/{type}")]
    public async Task<IActionResult> PreviewJson([FromRoute] ImportType type, [FromBody] PreviewImportJsonRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Base64Content))
        {
            return BadRequest(new ApiError(
                "Import.NoFile",
                "Please select an Excel (.xlsx) file to upload.",
                ErrorType.Validation));
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(request.Base64Content);
        }
        catch
        {
            return BadRequest(new ApiError(
                "Import.InvalidContent",
                "Invalid base64 Excel content.",
                ErrorType.Validation));
        }

        using var stream = new MemoryStream(bytes);
        var result = await importService.PreviewImportAsync(type, stream, ct);
        return result.ToActionResult(HttpContext);
    }

    [HttpPost("commit")]
    public async Task<IActionResult> Commit([FromBody] CommitImportRequest request, CancellationToken ct)
    {
        var result = await importService.CommitImportAsync(request, ct);
        return result.ToActionResult(HttpContext, StatusCodes.Status200OK);
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetHistory([FromQuery] DataImportJobFilterRequest request, CancellationToken ct)
    {
        var result = await importService.GetHistoryAsync(request, ct);
        return result.ToActionResult(HttpContext);
    }
}
