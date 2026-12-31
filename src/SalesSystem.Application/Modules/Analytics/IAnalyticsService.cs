using SalesSystem.Application.Common;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;

namespace SalesSystem.Application.Modules.Analytics;

public interface IAnalyticsService
{
    Task<Result<DashboardAnalyticsDto>> GetDashboardAnalyticsAsync(
        AnalyticsFilterRequest request,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportDashboardExcelAsync(
        AnalyticsFilterRequest request,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportDashboardPdfAsync(
        AnalyticsFilterRequest request,
        bool isRtl = true,
        CancellationToken ct = default);
}
