using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public interface IAuditLogService
{
    Task<Result<PagedResult<AuditLogDto>>> GetLogsAsync(
        AuditLogFilterRequest request,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportLogsAsync(
        AuditLogFilterRequest request,
        bool isArabic,
        CancellationToken ct = default);
}
