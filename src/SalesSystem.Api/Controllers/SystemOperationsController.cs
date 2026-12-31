using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SalesSystem.Api.Common;
using SalesSystem.Application.Modules.SystemOperations;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Domain.Entities.SystemOperations;

namespace SalesSystem.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/system-operations")]
public sealed class SystemOperationsController(
    IDocumentNumberingService numberingService,
    IAuditLogService auditLogService,
    IDatabaseBackupService backupService,
    IFinancialClosingService closingService) : ControllerBase
{
    // ==========================================
    // 1. Document Numbering Endpoints
    // ==========================================

    [HttpGet("sequences")]
    public async Task<IActionResult> GetSequences([FromQuery] int? year, CancellationToken ct) =>
        Ok(await numberingService.GetAllSequencesAsync(year, ct));

    [HttpPut("sequences/{documentType:int}/{year:int}")]
    public async Task<IActionResult> UpdateSequence(
        int documentType,
        int year,
        [FromBody] UpdateDocumentSequenceRequest request,
        CancellationToken ct) =>
        (await numberingService.UpdateSequenceAsync((SystemDocumentType)documentType, year, request, ct)).ToActionResult(HttpContext);

    // ==========================================
    // 2. Audit Log Endpoints
    // ==========================================

    [HttpGet("audit-logs")]
    public async Task<IActionResult> GetAuditLogs([FromQuery] AuditLogFilterRequest request, CancellationToken ct) =>
        (await auditLogService.GetLogsAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("audit-logs/export")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] AuditLogFilterRequest request,
        [FromQuery] bool isArabic = true,
        CancellationToken ct = default) =>
        (await auditLogService.ExportLogsAsync(request, isArabic, ct)).ToFileActionResult(HttpContext);

    // ==========================================
    // 3. Backup & Restore Endpoints
    // ==========================================

    [HttpGet("backups")]
    public async Task<IActionResult> GetBackups([FromQuery] PagedRequest request, CancellationToken ct) =>
        (await backupService.GetBackupHistoryAsync(request, ct)).ToActionResult(HttpContext);

    [HttpGet("backups/summary")]
    public async Task<IActionResult> GetBackupSummary(CancellationToken ct) =>
        (await backupService.GetBackupSummaryAsync(ct)).ToActionResult(HttpContext);

    [HttpPost("backups")]
    public async Task<IActionResult> CreateBackup([FromBody] CreateBackupRequest request, CancellationToken ct) =>
        (await backupService.CreateBackupAsync(request, ct)).ToActionResult(HttpContext);

    [HttpPost("restore")]
    public async Task<IActionResult> RestoreDatabase([FromBody] RestoreBackupRequest request, CancellationToken ct) =>
        (await backupService.RestoreBackupAsync(request, ct)).ToActionResult(HttpContext);

    // ==========================================
    // 4. Financial Year Closing Endpoints
    // ==========================================

    [HttpGet("periods")]
    public async Task<IActionResult> GetPeriods(CancellationToken ct) =>
        Ok(await closingService.GetAllPeriodsAsync(ct));

    [HttpGet("periods/active")]
    public async Task<IActionResult> GetActivePeriod(CancellationToken ct) =>
        (await closingService.GetActivePeriodAsync(ct)).ToActionResult(HttpContext);

    [HttpGet("periods/{year:int}/pre-close-check")]
    public async Task<IActionResult> PreCloseCheck(int year, CancellationToken ct) =>
        (await closingService.PreCloseValidateAsync(year, ct)).ToActionResult(HttpContext);

    [HttpPost("periods/close")]
    public async Task<IActionResult> ClosePeriod([FromBody] CloseFinancialPeriodRequest request, CancellationToken ct) =>
        (await closingService.ClosePeriodAsync(request, ct)).ToActionResult(HttpContext);
}
