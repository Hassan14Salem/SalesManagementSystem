using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Financial;

namespace SalesSystem.Application.Modules.Financial;

public interface IAccountStatementService
{
    Task<Result<AccountStatementSummaryDto>> GetCustomerStatementSummaryAsync(
        AccountStatementSummaryRequest request,
        CancellationToken ct = default);

    Task<Result<AccountStatementSummaryDto>> GetSupplierStatementSummaryAsync(
        AccountStatementSummaryRequest request,
        CancellationToken ct = default);

    Task<Result<AccountStatementDto>> GetCustomerStatementAsync(
        AccountStatementFilterRequest request,
        CancellationToken ct = default);

    Task<Result<AccountStatementDto>> GetSupplierStatementAsync(
        AccountStatementFilterRequest request,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportCustomerStatementExcelAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportCustomerStatementPdfAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportSupplierStatementExcelAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default);

    Task<Result<ExportFileResponse>> ExportSupplierStatementPdfAsync(
        AccountStatementFilterRequest request,
        bool isArabic,
        CancellationToken ct = default);
}
