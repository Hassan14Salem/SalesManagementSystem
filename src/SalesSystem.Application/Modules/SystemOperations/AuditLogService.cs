using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.SystemOperations;

namespace SalesSystem.Application.Modules.SystemOperations;

public sealed class AuditLogService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IExcelExportService excelExportService) : IAuditLogService
{
    public async Task<Result<PagedResult<AuditLogDto>>> GetLogsAsync(
        AuditLogFilterRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<AuditLogDto>>(Permissions.SystemAdmin.AuditLogView) is { } authError)
            return authError;

        var paged = await GetLogsCoreAsync(request, ct);
        return Result<PagedResult<AuditLogDto>>.Success(paged);
    }

    private async Task<PagedResult<AuditLogDto>> GetLogsCoreAsync(
        AuditLogFilterRequest request,
        CancellationToken ct)
    {
        var query = db.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Action))
        {
            var action = request.Action.Trim();
            query = query.Where(x => x.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityName))
        {
            var entity = request.EntityName.Trim();
            query = query.Where(x => x.EntityName == entity);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityId))
        {
            var id = request.EntityId.Trim();
            query = query.Where(x => x.EntityId == id);
        }

        if (!string.IsNullOrWhiteSpace(request.Username))
        {
            var user = request.Username.Trim();
            query = query.Where(x => x.Username != null && x.Username.Contains(user));
        }

        if (request.FromDate.HasValue)
        {
            query = query.Where(x => x.TimestampUtc >= request.FromDate.Value);
        }

        if (request.ToDate.HasValue)
        {
            query = query.Where(x => x.TimestampUtc <= request.ToDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(x =>
                x.Action.Contains(term) ||
                x.EntityName.Contains(term) ||
                x.EntityId.Contains(term) ||
                (x.Username != null && x.Username.Contains(term)) ||
                (x.CorrelationId != null && x.CorrelationId.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(x => x.TimestampUtc)
            .ThenByDescending(x => x.Id)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new AuditLogDto(
                x.Id,
                x.UserId,
                x.Username,
                x.Action,
                x.EntityName,
                x.EntityId,
                x.OldValuesJson,
                x.NewValuesJson,
                x.CorrelationId,
                x.TimestampUtc))
            .ToListAsync(ct);

        return new PagedResult<AuditLogDto>(
            items,
            totalCount,
            request.PageNumber,
            request.PageSize);
    }

    public async Task<Result<ExportFileResponse>> ExportLogsAsync(
        AuditLogFilterRequest request,
        bool isArabic,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.SystemAdmin.AuditLogView) is { } authError)
            return authError;

        var unpagedRequest = new AuditLogFilterRequest
        {
            PageNumber = 1,
            PageSize = 5000,
            Action = request.Action,
            EntityName = request.EntityName,
            EntityId = request.EntityId,
            Username = request.Username,
            FromDate = request.FromDate,
            ToDate = request.ToDate,
            Search = request.Search
        };

        var paged = await GetLogsCoreAsync(unpagedRequest, ct);

        var columns = new List<ExportColumn<AuditLogDto>>
        {
            new(isArabic ? "التاريخ والوقت" : "Timestamp (UTC)", x => x.TimestampUtc.ToString("yyyy-MM-dd HH:mm:ss")),
            new(isArabic ? "المستخدم" : "Username", x => x.Username ?? "System"),
            new(isArabic ? "الإجراء" : "Action", x => x.Action),
            new(isArabic ? "الكيان" : "Entity", x => x.EntityName),
            new(isArabic ? "معرف الكيان" : "Entity ID", x => x.EntityId),
            new(isArabic ? "معرف التتبع" : "Correlation ID", x => x.CorrelationId ?? "")
        };

        var sheetTitle = isArabic ? "سجل التدقيق" : "Audit Log";
        var response = excelExportService.Export(sheetTitle, "AuditLog", paged.Items, columns);
        return Result<ExportFileResponse>.Success(response);
    }
}
