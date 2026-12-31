using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Entities.Inventory;

namespace SalesSystem.Application.Modules.Inventory;

public sealed class StockMovementService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    ISystemSettingsAccessor settingsAccessor,
    ILogger<StockMovementService> logger) : IStockMovementService
{
    public async Task<Result<StockPostingOutcome>> PostInboundAsync(StockMovementPostingRequest request, CancellationToken ct = default)
    {
        if (request.BaseQuantity <= 0 || request.Quantity <= 0)
            return Result<StockPostingOutcome>.Failure("Inventory.InvalidQuantity", "Quantity must be greater than zero.", ErrorType.Validation);

        if (request.Quantity != decimal.Truncate(request.Quantity) || request.BaseQuantity != decimal.Truncate(request.BaseQuantity))
            return Result<StockPostingOutcome>.Failure("Inventory.FractionalQuantity", "Product quantities must be whole numbers (integers). Fractional quantities are not permitted.", ErrorType.Validation);

        if (request.UnitCost < 0)
            return Result<StockPostingOutcome>.Failure("Inventory.InvalidCost", "Unit cost cannot be negative.", ErrorType.Validation);

        var duplicateExists = await db.StockTransactions.AnyAsync(t =>
            t.ReferenceType == request.ReferenceType &&
            t.ReferenceId == request.ReferenceId &&
            t.ReferenceLineId == request.ReferenceLineId &&
            t.WarehouseId == request.WarehouseId &&
            t.StockStatus == request.StockStatus &&
            t.Direction == StockMovementDirection.Inbound &&
            !t.IsReversal, ct);

        if (duplicateExists)
        {
            return Result<StockPostingOutcome>.Failure(
                "Inventory.DuplicatePosting",
                $"Duplicate inbound stock posting detected for {request.ReferenceNumber} line {request.ReferenceLineId}.",
                ErrorType.Conflict);
        }

        var productCost = await GetOrCreateProductCostAsync(request.ProductId, ct);
        productCost.ApplyInbound(request.BaseQuantity, request.UnitCost);

        var cost = await GetOrCreateCostAsync(request.WarehouseId, request.ProductId, ct);
        cost.TotalQuantityOnHand += request.BaseQuantity;
        cost.AverageCost = productCost.AverageCost;

        // Ensure all warehouse cost records for this product remain synchronized to company-wide average cost
        var otherWhCosts = await db.WarehouseProductCosts
            .Where(c => c.ProductId == request.ProductId && c.WarehouseId != request.WarehouseId)
            .ToListAsync(ct);
        foreach (var owc in otherWhCosts)
        {
            owc.AverageCost = productCost.AverageCost;
        }

        var balance = await GetOrCreateBalanceAsync(request.WarehouseId, request.ProductId, request.ProductBatchId, request.StockStatus, ct);
        balance.QuantityOnHand += request.BaseQuantity;

        var totalCost = decimal.Round(request.BaseQuantity * request.UnitCost, 4, MidpointRounding.AwayFromZero);

        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = request.WarehouseId,
            ProductId = request.ProductId,
            ProductBatchId = request.ProductBatchId,
            UnitId = request.UnitId,
            Quantity = request.Quantity,
            BaseQuantity = request.BaseQuantity,
            StockStatus = request.StockStatus,
            Direction = StockMovementDirection.Inbound,
            UnitCost = decimal.Round(request.UnitCost, 4, MidpointRounding.AwayFromZero),
            TotalCost = totalCost,
            BalanceAfter = balance.QuantityOnHand,
            ReferenceType = request.ReferenceType,
            ReferenceId = request.ReferenceId,
            ReferenceLineId = request.ReferenceLineId,
            ReferenceNumber = request.ReferenceNumber,
            IsReversal = false,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Notes = request.Notes
        });

        await db.SaveChangesAsync(ct);

        return Result<StockPostingOutcome>.Success(new StockPostingOutcome(
            decimal.Round(productCost.AverageCost, 4, MidpointRounding.AwayFromZero),
            balance.QuantityOnHand));
    }

    public async Task<Result<StockPostingOutcome>> PostOutboundAsync(
        StockMovementPostingRequest request,
        bool enforceExpiryPolicy,
        CancellationToken ct = default)
    {
        if (request.BaseQuantity <= 0 || request.Quantity <= 0)
            return Result<StockPostingOutcome>.Failure("Inventory.InvalidQuantity", "Quantity must be greater than zero.", ErrorType.Validation);

        if (request.Quantity != decimal.Truncate(request.Quantity) || request.BaseQuantity != decimal.Truncate(request.BaseQuantity))
            return Result<StockPostingOutcome>.Failure("Inventory.FractionalQuantity", "Product quantities must be whole numbers (integers). Fractional quantities are not permitted.", ErrorType.Validation);

        var duplicateExists = await db.StockTransactions.AnyAsync(t =>
            t.ReferenceType == request.ReferenceType &&
            t.ReferenceId == request.ReferenceId &&
            t.ReferenceLineId == request.ReferenceLineId &&
            t.WarehouseId == request.WarehouseId &&
            t.StockStatus == request.StockStatus &&
            t.Direction == StockMovementDirection.Outbound &&
            !t.IsReversal, ct);

        if (duplicateExists)
        {
            return Result<StockPostingOutcome>.Failure(
                "Inventory.DuplicatePosting",
                $"Duplicate outbound stock posting detected for {request.ReferenceNumber} line {request.ReferenceLineId}.",
                ErrorType.Conflict);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);

        if (enforceExpiryPolicy && request.ProductBatchId.HasValue)
        {
            var batch = await db.ProductBatches
                .AsNoTracking()
                .Where(b => b.Id == request.ProductBatchId.Value)
                .Select(b => new { b.BatchNumber, b.ExpirationDate })
                .FirstOrDefaultAsync(ct);

            if (batch?.ExpirationDate is not null)
            {
                var today = DateOnly.FromDateTime(dateTime.UtcNow.UtcDateTime);
                if (batch.ExpirationDate.Value < today)
                {
                    if (runtime.ExpiryPolicy == ProductExpiryPolicy.BlockExpiredSales)
                    {
                        return Result<StockPostingOutcome>.Failure(
                            "Inventory.BatchExpired",
                            $"Cannot issue or sell expired batch '{batch.BatchNumber}' (expired {batch.ExpirationDate.Value:yyyy-MM-dd}).",
                            ErrorType.Validation);
                    }

                    if (runtime.ExpiryPolicy == ProductExpiryPolicy.WarnAndAllow)
                    {
                        logger.LogWarning(
                            "Issuing expired batch {BatchNumber} (expired {ExpirationDate}) under WarnAndAllow policy by {Username} on {ReferenceNumber}.",
                            batch.BatchNumber, batch.ExpirationDate.Value, currentUser.Username ?? "System", request.ReferenceNumber);
                    }
                }
            }
        }

        var balance = await GetOrCreateBalanceAsync(request.WarehouseId, request.ProductId, request.ProductBatchId, request.StockStatus, ct);

        var negativeAllowed = request.StockStatus == StockStatus.Available && (runtime.AllowNegativeStock || request.AllowNegativeOverride);
        if (!negativeAllowed && balance.QuantityOnHand < request.BaseQuantity)
        {
            return Result<StockPostingOutcome>.Failure(
                "Inventory.InsufficientStock",
                $"Insufficient {request.StockStatus} stock in warehouse {request.WarehouseId} for product {request.ProductId}. Available: {balance.QuantityOnHand:N4}, Requested: {request.BaseQuantity:N4}.",
                ErrorType.Validation);
        }

        var productCost = await GetOrCreateProductCostAsync(request.ProductId, ct);
        var unitCost = productCost.ApplyOutbound(request.BaseQuantity);

        var cost = await GetOrCreateCostAsync(request.WarehouseId, request.ProductId, ct);
        cost.TotalQuantityOnHand -= request.BaseQuantity;
        cost.AverageCost = productCost.AverageCost;

        balance.QuantityOnHand -= request.BaseQuantity;
        var totalCost = decimal.Round(request.BaseQuantity * unitCost, 4, MidpointRounding.AwayFromZero);

        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = request.WarehouseId,
            ProductId = request.ProductId,
            ProductBatchId = request.ProductBatchId,
            UnitId = request.UnitId,
            Quantity = request.Quantity,
            BaseQuantity = request.BaseQuantity,
            StockStatus = request.StockStatus,
            Direction = StockMovementDirection.Outbound,
            UnitCost = unitCost,
            TotalCost = totalCost,
            BalanceAfter = balance.QuantityOnHand,
            ReferenceType = request.ReferenceType,
            ReferenceId = request.ReferenceId,
            ReferenceLineId = request.ReferenceLineId,
            ReferenceNumber = request.ReferenceNumber,
            IsReversal = false,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Notes = request.Notes
        });

        await db.SaveChangesAsync(ct);

        return Result<StockPostingOutcome>.Success(new StockPostingOutcome(unitCost, balance.QuantityOnHand));
    }

    public async Task<Result<decimal>> PostTransferAsync(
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
        CancellationToken ct = default)
    {
        if (sourceWarehouseId == destinationWarehouseId)
            return Result<decimal>.Failure("Inventory.InvalidTransfer", "Source and destination warehouses cannot be the same.", ErrorType.Validation);

        if (quantity <= 0 || baseQuantity <= 0)
            return Result<decimal>.Failure("Inventory.InvalidQuantity", "Quantity must be greater than zero.", ErrorType.Validation);

        if (quantity != decimal.Truncate(quantity) || baseQuantity != decimal.Truncate(baseQuantity))
            return Result<decimal>.Failure("Inventory.FractionalQuantity", "Product quantities must be whole numbers (integers). Fractional quantities are not permitted.", ErrorType.Validation);

        var sourceBalance = await GetOrCreateBalanceAsync(sourceWarehouseId, productId, productBatchId, stockStatus, ct);
        if (sourceBalance.QuantityOnHand < baseQuantity)
        {
            return Result<decimal>.Failure(
                "Inventory.InsufficientStock",
                $"Insufficient {stockStatus} stock in warehouse {sourceWarehouseId} for product {productId}. Available: {sourceBalance.QuantityOnHand:N4}, Requested: {baseQuantity:N4}.",
                ErrorType.Validation);
        }

        var destBalance = await GetOrCreateBalanceAsync(destinationWarehouseId, productId, productBatchId, stockStatus, ct);
        var productCost = await GetOrCreateProductCostAsync(productId, ct);
        var unitCost = productCost.AverageCost;

        sourceBalance.QuantityOnHand -= baseQuantity;
        destBalance.QuantityOnHand += baseQuantity;

        var sourceCost = await GetOrCreateCostAsync(sourceWarehouseId, productId, ct);
        sourceCost.TotalQuantityOnHand -= baseQuantity;
        sourceCost.AverageCost = unitCost;

        var destCost = await GetOrCreateCostAsync(destinationWarehouseId, productId, ct);
        destCost.TotalQuantityOnHand += baseQuantity;
        destCost.AverageCost = unitCost;

        var totalCost = decimal.Round(baseQuantity * unitCost, 4, MidpointRounding.AwayFromZero);

        // Record source outbound transaction
        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = sourceWarehouseId,
            ProductId = productId,
            ProductBatchId = productBatchId,
            UnitId = unitId,
            Quantity = quantity,
            BaseQuantity = baseQuantity,
            StockStatus = stockStatus,
            Direction = StockMovementDirection.Outbound,
            UnitCost = unitCost,
            TotalCost = totalCost,
            BalanceAfter = sourceBalance.QuantityOnHand,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ReferenceLineId = referenceLineId,
            ReferenceNumber = referenceNumber,
            IsReversal = false,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Notes = notes
        });

        // Record destination inbound transaction
        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = destinationWarehouseId,
            ProductId = productId,
            ProductBatchId = productBatchId,
            UnitId = unitId,
            Quantity = quantity,
            BaseQuantity = baseQuantity,
            StockStatus = stockStatus,
            Direction = StockMovementDirection.Inbound,
            UnitCost = unitCost,
            TotalCost = totalCost,
            BalanceAfter = destBalance.QuantityOnHand,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ReferenceLineId = referenceLineId,
            ReferenceNumber = referenceNumber,
            IsReversal = false,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Notes = notes
        });

        await db.SaveChangesAsync(ct);
        return Result<decimal>.Success(unitCost);
    }

    public async Task<Result<decimal>> PostStatusAdjustmentAsync(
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
        CancellationToken ct = default)
    {
        if (fromStatus == toStatus)
            return Result<decimal>.Failure("Inventory.InvalidStatusChange", "Source and target stock statuses must differ.", ErrorType.Validation);

        if (quantity <= 0 || baseQuantity <= 0)
            return Result<decimal>.Failure("Inventory.InvalidQuantity", "Quantity must be greater than zero.", ErrorType.Validation);

        if (quantity != decimal.Truncate(quantity) || baseQuantity != decimal.Truncate(baseQuantity))
            return Result<decimal>.Failure("Inventory.FractionalQuantity", "Product quantities must be whole numbers (integers). Fractional quantities are not permitted.", ErrorType.Validation);

        // Force strict stock presence regardless of negative stock setting when reclassifying stock buckets
        var sourceBalance = await GetOrCreateBalanceAsync(warehouseId, productId, productBatchId, fromStatus, ct);
        if (sourceBalance.QuantityOnHand < baseQuantity)
        {
            return Result<decimal>.Failure(
                "Inventory.InsufficientStock",
                $"Insufficient {fromStatus} stock in warehouse {warehouseId} for product {productId} to reclassify. Available: {sourceBalance.QuantityOnHand:N4}, Requested: {baseQuantity:N4}.",
                ErrorType.Validation);
        }

        var destBalance = await GetOrCreateBalanceAsync(warehouseId, productId, productBatchId, toStatus, ct);
        var productCost = await GetOrCreateProductCostAsync(productId, ct);
        var unitCost = productCost.AverageCost;

        sourceBalance.QuantityOnHand -= baseQuantity;
        destBalance.QuantityOnHand += baseQuantity;

        var totalCost = decimal.Round(baseQuantity * unitCost, 4, MidpointRounding.AwayFromZero);

        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = warehouseId,
            ProductId = productId,
            ProductBatchId = productBatchId,
            UnitId = unitId,
            Quantity = quantity,
            BaseQuantity = baseQuantity,
            StockStatus = fromStatus,
            Direction = StockMovementDirection.Outbound,
            UnitCost = unitCost,
            TotalCost = totalCost,
            BalanceAfter = sourceBalance.QuantityOnHand,
            ReferenceType = StockReferenceType.StockStatusAdjustment,
            ReferenceId = referenceId,
            ReferenceLineId = referenceLineId,
            ReferenceNumber = referenceNumber,
            IsReversal = false,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Notes = notes
        });

        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = warehouseId,
            ProductId = productId,
            ProductBatchId = productBatchId,
            UnitId = unitId,
            Quantity = quantity,
            BaseQuantity = baseQuantity,
            StockStatus = toStatus,
            Direction = StockMovementDirection.Inbound,
            UnitCost = unitCost,
            TotalCost = totalCost,
            BalanceAfter = destBalance.QuantityOnHand,
            ReferenceType = StockReferenceType.StockStatusAdjustment,
            ReferenceId = referenceId,
            ReferenceLineId = referenceLineId,
            ReferenceNumber = referenceNumber,
            IsReversal = false,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Notes = notes
        });

        await db.SaveChangesAsync(ct);
        return Result<decimal>.Success(unitCost);
    }

    public async Task<Result> ReverseReferenceDocumentAsync(
        StockReferenceType referenceType,
        int referenceId,
        string? cancellationReason,
        CancellationToken ct = default)
    {
        var alreadyReversed = await db.StockTransactions.AnyAsync(t =>
            t.ReferenceType == referenceType &&
            t.ReferenceId == referenceId &&
            t.IsReversal, ct);

        if (alreadyReversed)
            return Result.Failure("Inventory.AlreadyReversed", "This document has already been reversed.", ErrorType.Conflict);

        var originals = await db.StockTransactions
            .Where(t => t.ReferenceType == referenceType && t.ReferenceId == referenceId && !t.IsReversal)
            .OrderByDescending(t => t.Id)
            .ToListAsync(ct);

        if (originals.Count == 0)
            return Result.Failure("Inventory.NoMovementsToReverse", "No posted stock movements were found for this document.", ErrorType.NotFound);

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var revNotePrefix = string.IsNullOrWhiteSpace(cancellationReason) ? "Reversal" : $"Reversal: {cancellationReason.Trim()}";

        foreach (var orig in originals)
        {
            var balance = await GetOrCreateBalanceAsync(orig.WarehouseId, orig.ProductId, orig.ProductBatchId, orig.StockStatus, ct);
            var productCost = await GetOrCreateProductCostAsync(orig.ProductId, ct);
            var warehouseCost = await GetOrCreateCostAsync(orig.WarehouseId, orig.ProductId, ct);

            StockMovementDirection reversalDirection;
            if (orig.ReferenceType == StockReferenceType.WarehouseTransfer || orig.ReferenceType == StockReferenceType.StockStatusAdjustment)
            {
                if (orig.Direction == StockMovementDirection.Inbound)
                {
                    reversalDirection = StockMovementDirection.Outbound;
                    balance.QuantityOnHand -= orig.BaseQuantity;
                    if (orig.ReferenceType == StockReferenceType.WarehouseTransfer)
                    {
                        warehouseCost.TotalQuantityOnHand -= orig.BaseQuantity;
                    }
                }
                else
                {
                    reversalDirection = StockMovementDirection.Inbound;
                    balance.QuantityOnHand += orig.BaseQuantity;
                    if (orig.ReferenceType == StockReferenceType.WarehouseTransfer)
                    {
                        warehouseCost.TotalQuantityOnHand += orig.BaseQuantity;
                    }
                }
            }
            else if (orig.Direction == StockMovementDirection.Inbound)
            {
                reversalDirection = StockMovementDirection.Outbound;
                var allowNeg = orig.StockStatus == StockStatus.Available && runtime.AllowNegativeStock;
                if (!allowNeg && balance.QuantityOnHand < orig.BaseQuantity)
                {
                    return Result.Failure(
                        "Inventory.CannotReverseConsumedStock",
                        $"Cannot cancel/reverse {orig.ReferenceNumber} because {orig.BaseQuantity:N4} units of product {orig.ProductId} ({orig.StockStatus}) are no longer available in warehouse {orig.WarehouseId} (current balance: {balance.QuantityOnHand:N4}).",
                        ErrorType.Validation);
                }

                balance.QuantityOnHand -= orig.BaseQuantity;
                warehouseCost.TotalQuantityOnHand -= orig.BaseQuantity;
                productCost.ReverseInbound(orig.BaseQuantity, orig.UnitCost);
                warehouseCost.AverageCost = productCost.AverageCost;

                var otherWhCosts = await db.WarehouseProductCosts
                    .Where(c => c.ProductId == orig.ProductId && c.WarehouseId != orig.WarehouseId)
                    .ToListAsync(ct);
                foreach (var owc in otherWhCosts)
                {
                    owc.AverageCost = productCost.AverageCost;
                }
            }
            else
            {
                reversalDirection = StockMovementDirection.Inbound;
                balance.QuantityOnHand += orig.BaseQuantity;
                warehouseCost.TotalQuantityOnHand += orig.BaseQuantity;
                productCost.ReverseOutbound(orig.BaseQuantity, orig.UnitCost);
                warehouseCost.AverageCost = productCost.AverageCost;

                var otherWhCosts = await db.WarehouseProductCosts
                    .Where(c => c.ProductId == orig.ProductId && c.WarehouseId != orig.WarehouseId)
                    .ToListAsync(ct);
                foreach (var owc in otherWhCosts)
                {
                    owc.AverageCost = productCost.AverageCost;
                }
            }

            db.StockTransactions.Add(new StockTransaction
            {
                WarehouseId = orig.WarehouseId,
                ProductId = orig.ProductId,
                ProductBatchId = orig.ProductBatchId,
                UnitId = orig.UnitId,
                Quantity = orig.Quantity,
                BaseQuantity = orig.BaseQuantity,
                StockStatus = orig.StockStatus,
                Direction = reversalDirection,
                UnitCost = orig.UnitCost,
                TotalCost = orig.TotalCost,
                BalanceAfter = balance.QuantityOnHand,
                ReferenceType = orig.ReferenceType,
                ReferenceId = orig.ReferenceId,
                ReferenceLineId = orig.ReferenceLineId,
                ReferenceNumber = orig.ReferenceNumber,
                IsReversal = true,
                TransactionDateUtc = dateTime.UtcNow,
                UserId = currentUser.UserId,
                Username = currentUser.Username ?? "System",
                Notes = revNotePrefix
            });

            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    private async Task<StockBalance> GetOrCreateBalanceAsync(
        int warehouseId,
        int productId,
        int? batchId,
        StockStatus status,
        CancellationToken ct)
    {
        var balance = await db.StockBalances.FirstOrDefaultAsync(b =>
            b.WarehouseId == warehouseId &&
            b.ProductId == productId &&
            b.ProductBatchId == batchId &&
            b.StockStatus == status, ct);

        if (balance is not null)
            return balance;

        balance = new StockBalance
        {
            WarehouseId = warehouseId,
            ProductId = productId,
            ProductBatchId = batchId,
            StockStatus = status,
            QuantityOnHand = 0m
        };
        db.StockBalances.Add(balance);
        return balance;
    }

    private async Task<WarehouseProductCost> GetOrCreateCostAsync(int warehouseId, int productId, CancellationToken ct)
    {
        var cost = await db.WarehouseProductCosts.FirstOrDefaultAsync(c =>
            c.WarehouseId == warehouseId &&
            c.ProductId == productId, ct);

        if (cost is not null)
            return cost;

        cost = new WarehouseProductCost
        {
            WarehouseId = warehouseId,
            ProductId = productId,
            TotalQuantityOnHand = 0m,
            AverageCost = 0m
        };
        db.WarehouseProductCosts.Add(cost);
        return cost;
    }

    private async Task<ProductCost> GetOrCreateProductCostAsync(int productId, CancellationToken ct)
    {
        var cost = await db.ProductCosts.FirstOrDefaultAsync(c => c.ProductId == productId, ct);
        if (cost is not null)
            return cost;

        cost = new ProductCost
        {
            ProductId = productId,
            TotalQuantityOnHand = 0m,
            AverageCost = 0m
        };
        db.ProductCosts.Add(cost);
        return cost;
    }
}
