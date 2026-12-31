using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Inventory;

namespace SalesSystem.Application.Modules.Inventory;

public sealed record HistoricalFractionalCorrectionItemResult(
    int StockBalanceId,
    int WarehouseId,
    string WarehouseCode,
    int ProductId,
    string ProductCode,
    decimal QuantityBefore,
    decimal QuantityAfter,
    decimal RemainderRemoved,
    decimal UnchangedAverageCost,
    decimal ValuationDelta,
    int StockTransactionId,
    string CorrectionReferenceNumber);

public sealed record HistoricalFractionalStockCorrectionResult(
    IReadOnlyList<HistoricalFractionalCorrectionItemResult> CorrectedItems,
    decimal TotalValuationDelta,
    DateTimeOffset ExecutedAtUtc,
    string ExecutedBy);

public interface IHistoricalFractionalStockCorrectionService
{
    Task<Result<HistoricalFractionalStockCorrectionResult>> ExecuteAsync(
        string reason,
        CancellationToken ct = default);
}

/// <summary>
/// Narrowly scoped one-time internal remediation service for the two approved DEFECT-08
/// historical fractional remainders originating on 2026-11-15 (GRN-2026-000001 / TRN-2026-000001).
/// Never exposes a public UI or general-purpose fractional adjustment capability.
/// </summary>
public sealed class HistoricalFractionalStockCorrectionService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ILogger<HistoricalFractionalStockCorrectionService> logger) : IHistoricalFractionalStockCorrectionService
{
    private sealed record ApprovedTarget(
        int SequenceLineId,
        string ProductCode,
        int WarehouseId,
        string WarehouseCode,
        decimal ExpectedOriginalQuantity,
        string CorrectionReferenceNumber,
        string SourceDocumentReference);

    private const int CorrectionReferenceId = 1;

    private static readonly IReadOnlyList<ApprovedTarget> ApprovedTargets =
    [
        new(
            SequenceLineId: 1,
            ProductCode: "15987",
            WarehouseId: 2,
            WarehouseCode: "02",
            ExpectedOriginalQuantity: 12.0001m,
            CorrectionReferenceNumber: "CORR-D08-2026-0001",
            SourceDocumentReference: "TRN-2026-000001 / GRN-2026-000001 (2026-11-15)"),
        new(
            SequenceLineId: 2,
            ProductCode: "15988",
            WarehouseId: 1,
            WarehouseCode: "01",
            ExpectedOriginalQuantity: 897.0001m,
            CorrectionReferenceNumber: "CORR-D08-2026-0002",
            SourceDocumentReference: "GRN-2026-000001 (2026-11-15)")
    ];

    public async Task<Result<HistoricalFractionalStockCorrectionResult>> ExecuteAsync(
        string reason,
        CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result<HistoricalFractionalStockCorrectionResult>.Failure(
                "Auth.Unauthorized",
                "Authentication is required.",
                ErrorType.Unauthorized);
        }

        if (!currentUser.IsAdmin &&
            (!currentUser.HasPermission(Permissions.SystemAdmin.SettingsManage) ||
             !currentUser.HasPermission(Permissions.Inventory.Approve)))
        {
            return Result<HistoricalFractionalStockCorrectionResult>.Failure(
                "Auth.Forbidden",
                "System administration and inventory approval permissions are required.",
                ErrorType.Forbidden);
        }

        if (!currentUser.CanAccessAllWarehouses)
        {
            return Result<HistoricalFractionalStockCorrectionResult>.Failure(
                "Auth.Forbidden",
                "Access to all warehouses is required to execute historical stock remediation.",
                ErrorType.Forbidden);
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 300)
        {
            return Result<HistoricalFractionalStockCorrectionResult>.Failure(
                "Correction.InvalidReason",
                "A valid remediation reason (1-300 characters) is required.",
                ErrorType.Validation);
        }

        var trimmedReason = reason.Trim();
        var operatorName = currentUser.Username ?? "System";
        var now = dateTime.UtcNow;

        Result<HistoricalFractionalStockCorrectionResult>? failure = null;
        var correctedItems = new List<HistoricalFractionalCorrectionItemResult>(ApprovedTargets.Count);

        try
        {
            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                var priorCorrectionExists = await db.StockTransactions.AnyAsync(
                    t => t.ReferenceType == StockReferenceType.FractionalRemainderCorrection,
                    innerCt);

                if (priorCorrectionExists)
                {
                    failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                        "Correction.AlreadyExecuted",
                        "DEFECT-08 historical fractional stock correction has already been executed.",
                        ErrorType.Conflict);
                    return;
                }

                var txEntries = new List<(ApprovedTarget Target, StockBalance Balance, StockTransaction Transaction, object OldSnapshot, object NewSnapshot)>(ApprovedTargets.Count);

                foreach (var target in ApprovedTargets)
                {
                    var product = await db.Products
                        .AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Code == target.ProductCode, innerCt);

                    if (product is null)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.ProductNotFound",
                            $"Whitelisted product '{target.ProductCode}' was not found.",
                            ErrorType.NotFound);
                        return;
                    }

                    var warehouse = await db.Warehouses
                        .AsNoTracking()
                        .FirstOrDefaultAsync(w => w.Id == target.WarehouseId, innerCt);

                    if (warehouse is null)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.WarehouseNotFound",
                            $"Whitelisted warehouse ID {target.WarehouseId} was not found.",
                            ErrorType.NotFound);
                        return;
                    }

                    if (!string.Equals(warehouse.Code, target.WarehouseCode, StringComparison.OrdinalIgnoreCase))
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.WarehouseMismatch",
                            $"Whitelisted warehouse ID {target.WarehouseId} expected code '{target.WarehouseCode}', found '{warehouse.Code}'.",
                            ErrorType.BusinessRule);
                        return;
                    }

                    var balance = await db.StockBalances.FirstOrDefaultAsync(b =>
                        b.WarehouseId == warehouse.Id &&
                        b.ProductId == product.Id &&
                        b.ProductBatchId == null &&
                        b.StockStatus == StockStatus.Available, innerCt);

                    if (balance is null)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.BalanceNotFound",
                            $"StockBalance record for product '{target.ProductCode}' in warehouse {warehouse.Id} was not found.",
                            ErrorType.NotFound);
                        return;
                    }

                    if (balance.QuantityOnHand == decimal.Truncate(balance.QuantityOnHand))
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.AlreadyCorrected",
                            $"StockBalance ID {balance.Id} ({target.ProductCode} / Wh {warehouse.Id}) is already a whole number ({balance.QuantityOnHand:0.####}).",
                            ErrorType.Conflict);
                        return;
                    }

                    if (balance.QuantityOnHand != target.ExpectedOriginalQuantity)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.UnexpectedBalance",
                            $"Unexpected StockBalance ID {balance.Id} ({target.ProductCode} / Wh {warehouse.Id}): expected {target.ExpectedOriginalQuantity:0.####}, found {balance.QuantityOnHand:0.####}.",
                            ErrorType.BusinessRule);
                        return;
                    }

                    var whCost = await db.WarehouseProductCosts.FirstOrDefaultAsync(c =>
                        c.WarehouseId == warehouse.Id && c.ProductId == product.Id, innerCt);

                    var prodCost = await db.ProductCosts.FirstOrDefaultAsync(c =>
                        c.ProductId == product.Id, innerCt);

                    if (whCost is null || prodCost is null)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.CostRecordNotFound",
                            $"Missing cost synchronization record for product '{target.ProductCode}' / warehouse {warehouse.Id}.",
                            ErrorType.NotFound);
                        return;
                    }

                    var whBalanceSum = await db.StockBalances
                        .Where(b => b.WarehouseId == warehouse.Id && b.ProductId == product.Id)
                        .SumAsync(b => b.QuantityOnHand, innerCt);

                    var prodBalanceSum = await db.StockBalances
                        .Where(b => b.ProductId == product.Id)
                        .SumAsync(b => b.QuantityOnHand, innerCt);

                    if (whBalanceSum != whCost.TotalQuantityOnHand || prodBalanceSum != prodCost.TotalQuantityOnHand)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.CostSyncMismatch",
                            $"Pre-condition synchronization mismatch for product '{target.ProductCode}' / warehouse {warehouse.Id}.",
                            ErrorType.BusinessRule);
                        return;
                    }

                    if (whCost.AverageCost != prodCost.AverageCost)
                    {
                        failure = Result<HistoricalFractionalStockCorrectionResult>.Failure(
                            "Correction.AverageCostMismatch",
                            $"Warehouse average cost ({whCost.AverageCost:N4}) differs from company average cost ({prodCost.AverageCost:N4}) for product '{target.ProductCode}'.",
                            ErrorType.BusinessRule);
                        return;
                    }

                    var oldBalance = balance.QuantityOnHand;
                    var oldWhCostQty = whCost.TotalQuantityOnHand;
                    var oldProdCostQty = prodCost.TotalQuantityOnHand;
                    var avgCost = prodCost.AverageCost;

                    var remainder = balance.DeductFractionalRemainder(target.ExpectedOriginalQuantity);
                    whCost.DeductFractionalRemainder(remainder);
                    prodCost.DeductFractionalRemainder(remainder);

                    var totalCost = decimal.Round(remainder * avgCost, 4, MidpointRounding.AwayFromZero);

                    var stockTx = new StockTransaction
                    {
                        WarehouseId = warehouse.Id,
                        ProductId = product.Id,
                        ProductBatchId = null,
                        UnitId = product.BaseUnitId,
                        Quantity = remainder,
                        BaseQuantity = remainder,
                        StockStatus = StockStatus.Available,
                        Direction = StockMovementDirection.Outbound,
                        UnitCost = avgCost,
                        TotalCost = totalCost,
                        BalanceAfter = balance.QuantityOnHand,
                        ReferenceType = StockReferenceType.FractionalRemainderCorrection,
                        ReferenceId = CorrectionReferenceId,
                        ReferenceLineId = target.SequenceLineId,
                        ReferenceNumber = target.CorrectionReferenceNumber,
                        IsReversal = false,
                        TransactionDateUtc = now,
                        UserId = currentUser.UserId,
                        Username = operatorName,
                        Notes = $"DEFECT-08 remediation ({target.SourceDocumentReference}): {trimmedReason}"
                    };

                    db.StockTransactions.Add(stockTx);

                    var oldSnapshot = new
                    {
                        StockBalanceId = balance.Id,
                        WarehouseId = warehouse.Id,
                        WarehouseCode = warehouse.Code,
                        ProductId = product.Id,
                        ProductCode = product.Code,
                        QuantityOnHand = oldBalance,
                        WarehouseCostQuantity = oldWhCostQty,
                        ProductCostQuantity = oldProdCostQty,
                        AverageCost = avgCost,
                        ValuationBefore = decimal.Round(oldBalance * avgCost, 4, MidpointRounding.AwayFromZero),
                        SourceDocumentReference = target.SourceDocumentReference
                    };

                    var newSnapshot = new
                    {
                        StockBalanceId = balance.Id,
                        WarehouseId = warehouse.Id,
                        WarehouseCode = warehouse.Code,
                        ProductId = product.Id,
                        ProductCode = product.Code,
                        QuantityOnHand = balance.QuantityOnHand,
                        WarehouseCostQuantity = whCost.TotalQuantityOnHand,
                        ProductCostQuantity = prodCost.TotalQuantityOnHand,
                        AverageCost = avgCost,
                        ValuationAfter = decimal.Round(balance.QuantityOnHand * avgCost, 4, MidpointRounding.AwayFromZero),
                        ValuationDelta = -totalCost,
                        RemainderRemoved = remainder,
                        CorrectionReferenceNumber = target.CorrectionReferenceNumber,
                        SourceDocumentReference = target.SourceDocumentReference,
                        Reason = trimmedReason,
                        Operator = operatorName,
                        ExecutedAtUtc = now
                    };

                    txEntries.Add((target, balance, stockTx, oldSnapshot, newSnapshot));
                }

                await db.SaveChangesAsync(innerCt);

                foreach (var entry in txEntries)
                {
                    await auditLogger.LogAsync(
                        "FractionalStockCorrection",
                        nameof(StockBalance),
                        entry.Balance.Id.ToString(),
                        entry.OldSnapshot,
                        entry.NewSnapshot,
                        innerCt);

                    correctedItems.Add(new HistoricalFractionalCorrectionItemResult(
                        StockBalanceId: entry.Balance.Id,
                        WarehouseId: entry.Transaction.WarehouseId,
                        WarehouseCode: entry.Target.WarehouseCode,
                        ProductId: entry.Transaction.ProductId,
                        ProductCode: entry.Target.ProductCode,
                        QuantityBefore: entry.Target.ExpectedOriginalQuantity,
                        QuantityAfter: entry.Balance.QuantityOnHand,
                        RemainderRemoved: entry.Transaction.BaseQuantity,
                        UnchangedAverageCost: entry.Transaction.UnitCost,
                        ValuationDelta: -entry.Transaction.TotalCost,
                        StockTransactionId: entry.Transaction.Id,
                        CorrectionReferenceNumber: entry.Target.CorrectionReferenceNumber));
                }
            }, ct);
        }
        catch (DomainException ex)
        {
            return Result<HistoricalFractionalStockCorrectionResult>.Failure(
                "Correction.DomainRuleViolation",
                ex.Message,
                ErrorType.BusinessRule);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<HistoricalFractionalStockCorrectionResult>.Failure(
                "Concurrency.Conflict",
                "Stock balance or cost records changed concurrently. Please inspect balances and retry.",
                ErrorType.Conflict);
        }

        if (failure is not null)
            return failure;

        logger.LogInformation(
            "DEFECT-08 historical fractional stock correction executed by {Username}: {Count} balances adjusted.",
            operatorName,
            correctedItems.Count);

        var totalValuationDelta = correctedItems.Sum(i => i.ValuationDelta);
        return Result<HistoricalFractionalStockCorrectionResult>.Success(
            new HistoricalFractionalStockCorrectionResult(
                correctedItems,
                totalValuationDelta,
                now,
                operatorName));
    }
}
