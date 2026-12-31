using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Import;

public sealed record DataImportJobDto(
    int Id,
    ImportType ImportType,
    string FileName,
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    ImportJobStatus Status,
    string? ErrorSummary,
    DateTimeOffset CreatedAtUtc,
    string CreatedBy);

public sealed class DataImportJobFilterRequest : PagedRequest
{
    public ImportType? ImportType { get; init; }
    public ImportJobStatus? Status { get; init; }
}

public sealed record ImportRowValidationErrorDto(
    string Column,
    string Message);

public sealed record ImportRowPreviewDto<TRow>(
    int RowNumber,
    bool IsValid,
    IReadOnlyList<ImportRowValidationErrorDto> Errors,
    TRow Data);

public sealed record ExcelImportPreviewResponse<TRow>(
    ImportType ImportType,
    int TotalRows,
    int ValidRows,
    int ErrorRows,
    bool CanCommit,
    IReadOnlyList<ImportRowPreviewDto<TRow>> Rows);

public sealed record CommitImportRequest(
    ImportType ImportType,
    string FileName,
    string RowsJson);

public sealed record PreviewImportJsonRequest(
    string FileName,
    string Base64Content);

public sealed record CommitImportResultDto(
    int JobId,
    ImportType ImportType,
    int TotalProcessed,
    int SuccessCount,
    int FailureCount,
    string Message);

// Row DTOs
public sealed record CategoryImportRowDto(
    string NameAr,
    string NameEn,
    bool IsActive = true);

public sealed record UnitImportRowDto(
    string NameAr,
    string NameEn,
    bool IsActive = true);

public sealed record WarehouseImportRowDto(
    string Code,
    string NameAr,
    string NameEn,
    string Type, // "Main" or "SubWarehouse"
    string? Description,
    bool IsActive = true);

public sealed record ProductImportRowDto(
    string Code,
    string NameAr,
    string NameEn,
    string CategoryName,
    string BaseUnitName,
    decimal DefaultSellingPrice = 0m,
    string? Description = null,
    bool IsActive = true);

public sealed record CustomerImportRowDto(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    string? AreaName,
    string? DetailedAddress,
    decimal CreditLimit = 0m,
    bool IsActive = true);

public sealed record SupplierImportRowDto(
    string Code,
    string NameAr,
    string NameEn,
    string? Phone,
    string? Email,
    string? AreaName,
    string? DetailedAddress,
    bool IsActive = true);

public sealed record InventoryOpeningBalanceRowDto(
    string WarehouseCode,
    string ProductCode,
    string UnitName,
    decimal Quantity,
    decimal UnitCost,
    string StockStatus, // "Available", "Damaged", "Expired"
    string? BatchNumber,
    DateOnly? ExpiryDate,
    string? Notes);

public sealed record FinancialOpeningBalanceRowDto(
    string OpeningType, // "CustomerReceivable", "SupplierPayable", "CashTreasury", "BankAccount"
    string? Code, // Customer Code, Supplier Code, or Bank Account Code
    DateOnly DocumentDate,
    decimal Amount,
    string? Notes);

// Opening Balance Management DTOs
public sealed record OpeningBalanceSummaryDto(
    int InventoryMainProductCount,
    decimal InventoryMainTotalValue,
    int InventorySubProductCount,
    decimal InventorySubTotalValue,
    int CustomerReceivableCount,
    decimal CustomerReceivableTotal,
    int SupplierPayableCount,
    decimal SupplierPayableTotal,
    decimal CashTreasuryTotal,
    int BankAccountCount,
    decimal BankAccountTotal);

public sealed record CreateInventoryOpeningBalanceLineRequest(
    int ProductId,
    int? ProductBatchId,
    string? BatchNumber,
    DateOnly? ExpiryDate,
    int UnitId,
    decimal Quantity,
    decimal UnitCost,
    StockStatus StockStatus,
    string? Notes);

public sealed record CreateInventoryOpeningBalanceRequest(
    int WarehouseId,
    DateOnly DocumentDate,
    string? DocumentNumber,
    string? Notes,
    IReadOnlyList<CreateInventoryOpeningBalanceLineRequest> Lines);

public sealed record CreateFinancialOpeningBalanceRequest(
    FinancialOpeningType OpeningType,
    int? CustomerId,
    int? SupplierId,
    int? BankAccountId,
    DateOnly DocumentDate,
    decimal Amount,
    string? Notes);
