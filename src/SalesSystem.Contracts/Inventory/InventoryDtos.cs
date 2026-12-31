using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Inventory;

public sealed record InventoryDocumentLineRequest(
    int ProductId,
    int? ProductBatchId,
    int UnitId,
    decimal Quantity,
    decimal UnitCost,
    StockStatus StockStatus,
    StockStatus? TargetStockStatus,
    string? Reason,
    string? Notes);

public sealed record CreateInventoryDocumentRequest(
    InventoryDocumentType DocumentType,
    string? DocumentNumber,
    DateOnly DocumentDate,
    int WarehouseId,
    int? DestinationWarehouseId,
    string? Reason,
    string? Notes,
    IReadOnlyList<InventoryDocumentLineRequest> Lines);

public sealed record UpdateInventoryDocumentRequest(
    DateOnly DocumentDate,
    int WarehouseId,
    int? DestinationWarehouseId,
    string? Reason,
    string? Notes,
    byte[] RowVersion,
    IReadOnlyList<InventoryDocumentLineRequest> Lines);

public sealed record ApproveDocumentRequest(byte[] RowVersion);

public sealed record CancelDocumentRequest(byte[] RowVersion, string Reason);

public sealed record InventoryDocumentLineDto(
    int Id,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    int? ProductBatchId,
    string? BatchNumber,
    DateOnly? ExpirationDate,
    int UnitId,
    string UnitNameAr,
    string UnitNameEn,
    decimal Quantity,
    decimal BaseQuantity,
    decimal UnitCost,
    decimal LineTotal,
    StockStatus StockStatus,
    StockStatus? TargetStockStatus,
    string? Reason,
    string? Notes);

public sealed record InventoryDocumentDto(
    int Id,
    InventoryDocumentType DocumentType,
    string DocumentNumber,
    DateOnly DocumentDate,
    DocumentStatus Status,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    int? DestinationWarehouseId,
    string? DestinationWarehouseNameAr,
    string? DestinationWarehouseNameEn,
    TransferDirection? TransferDirection,
    string? Reason,
    string? Notes,
    int LineCount,
    decimal TotalValue,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion);

public sealed record InventoryDocumentDetailDto(
    int Id,
    InventoryDocumentType DocumentType,
    string DocumentNumber,
    DateOnly DocumentDate,
    DocumentStatus Status,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    int? DestinationWarehouseId,
    string? DestinationWarehouseNameAr,
    string? DestinationWarehouseNameEn,
    TransferDirection? TransferDirection,
    string? Reason,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion,
    IReadOnlyList<InventoryDocumentLineDto> Lines);

public sealed class InventoryDocumentFilterRequest : PagedRequest
{
    public InventoryDocumentType? DocumentType { get; init; }
    public DocumentStatus? Status { get; init; }
    public int? WarehouseId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record StockBalanceDto(
    int Id,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    WarehouseType WarehouseType,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string BaseUnitNameAr,
    string BaseUnitNameEn,
    int? ProductBatchId,
    string? BatchNumber,
    DateOnly? ExpirationDate,
    StockStatus StockStatus,
    decimal QuantityOnHand,
    decimal AverageCost,
    decimal TotalValue,
    bool IsLowStock);

public sealed class StockBalanceFilterRequest : PagedRequest
{
    public int? WarehouseId { get; init; }
    public int? ProductId { get; init; }
    public StockStatus? StockStatus { get; init; }
    public bool AvailableForSaleOnly { get; init; }
    public bool IncludeZeroBalances { get; init; }
}

public sealed record StockTransactionDto(
    int Id,
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    int? ProductBatchId,
    string? BatchNumber,
    int UnitId,
    string UnitNameAr,
    string UnitNameEn,
    decimal Quantity,
    decimal BaseQuantity,
    StockStatus StockStatus,
    StockMovementDirection Direction,
    decimal UnitCost,
    decimal TotalCost,
    decimal BalanceAfter,
    StockReferenceType ReferenceType,
    int ReferenceId,
    string ReferenceNumber,
    bool IsReversal,
    DateTimeOffset TransactionDateUtc,
    string? Username,
    string? Notes);

public sealed class StockTransactionFilterRequest : PagedRequest
{
    public int? WarehouseId { get; init; }
    public int? ProductId { get; init; }
    public StockStatus? StockStatus { get; init; }
    public StockReferenceType? ReferenceType { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record BatchExpiryReportItemDto(
    int WarehouseId,
    string WarehouseNameAr,
    string WarehouseNameEn,
    int ProductId,
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    int ProductBatchId,
    string BatchNumber,
    DateOnly? ProductionDate,
    DateOnly ExpirationDate,
    StockStatus StockStatus,
    decimal QuantityOnHand,
    int DaysUntilExpiry,
    bool IsExpired);

public sealed class BatchExpiryReportFilterRequest : PagedRequest
{
    public int? WarehouseId { get; init; }
    public int? ProductId { get; init; }
    public bool ExpiredOnly { get; init; }
    public int? WithinDays { get; init; }
}
