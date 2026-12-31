using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Abstractions.Inventory;

public sealed record StockMovementPostingRequest(
    int WarehouseId,
    int ProductId,
    int? ProductBatchId,
    int UnitId,
    decimal Quantity,
    decimal BaseQuantity,
    decimal UnitCost,
    StockStatus StockStatus,
    StockReferenceType ReferenceType,
    int ReferenceId,
    int ReferenceLineId,
    string ReferenceNumber,
    string? Notes,
    bool AllowNegativeOverride = false);

public sealed record StockPostingOutcome(decimal UnitCost, decimal BalanceAfter);

/// <summary>
/// Centralized atomic stock ledger & Moving Weighted Average Cost engine shared by Inventory,
/// Purchasing, and Sales modules. Must be invoked inside an active database transaction.
/// </summary>
public interface IStockMovementService
{
    Task<Result<StockPostingOutcome>> PostInboundAsync(StockMovementPostingRequest request, CancellationToken ct = default);

    Task<Result<StockPostingOutcome>> PostOutboundAsync(StockMovementPostingRequest request, bool enforceExpiryPolicy, CancellationToken ct = default);

    Task<Result<decimal>> PostTransferAsync(
        int sourceWarehouseId,
        int destinationWarehouseId,
        int productId,
        int? productBatchId,
        int unitId,
        decimal quantity,
        decimal baseQuantity,
        StockStatus stockStatus,
        StockReferenceType referenceType,
        int referenceId,
        int referenceLineId,
        string referenceNumber,
        string? notes,
        CancellationToken ct = default);

    Task<Result<decimal>> PostStatusAdjustmentAsync(
        int warehouseId,
        int productId,
        int? productBatchId,
        int unitId,
        decimal quantity,
        decimal baseQuantity,
        StockStatus fromStatus,
        StockStatus toStatus,
        int referenceId,
        int referenceLineId,
        string referenceNumber,
        string? notes,
        CancellationToken ct = default);

    Task<Result> ReverseReferenceDocumentAsync(
        StockReferenceType referenceType,
        int referenceId,
        string? cancellationReason,
        CancellationToken ct = default);
}
