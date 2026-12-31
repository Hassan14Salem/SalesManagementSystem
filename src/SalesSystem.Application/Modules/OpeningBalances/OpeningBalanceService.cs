using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Import;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.OpeningBalances;

public interface IOpeningBalanceService
{
    Task<Result<OpeningBalanceSummaryDto>> GetSummaryAsync(CancellationToken ct = default);
    Task<Result<InventoryDocumentDetailDto>> CreateInventoryOpeningAsync(CreateInventoryOpeningBalanceRequest request, CancellationToken ct = default);
    Task<Result<FinancialVoucherDto>> CreateFinancialOpeningAsync(CreateFinancialOpeningBalanceRequest request, CancellationToken ct = default);
}

public sealed class OpeningBalanceService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IInventoryDocumentService inventoryDocService,
    IFinancialVoucherService financialVoucherService,
    IValidator<CreateInventoryOpeningBalanceRequest> inventoryValidator,
    IValidator<CreateFinancialOpeningBalanceRequest> financialValidator) : IOpeningBalanceService
{
    public async Task<Result<OpeningBalanceSummaryDto>> GetSummaryAsync(CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<OpeningBalanceSummaryDto>(Permissions.DataImport.View) is { } authError)
            return authError;

        var mainCosts = await db.WarehouseProductCosts
            .AsNoTracking()
            .Where(c => c.Warehouse.Type == WarehouseType.Main && c.Warehouse.IsActive)
            .ToListAsync(ct);

        var subCosts = await db.WarehouseProductCosts
            .AsNoTracking()
            .Where(c => c.Warehouse.Type == WarehouseType.SubWarehouse && c.Warehouse.IsActive)
            .ToListAsync(ct);

        var mainCount = mainCosts.Count;
        var mainVal = mainCosts.Sum(c => decimal.Round(c.TotalQuantityOnHand * c.AverageCost, 4, MidpointRounding.AwayFromZero));

        var subCount = subCosts.Count;
        var subVal = subCosts.Sum(c => decimal.Round(c.TotalQuantityOnHand * c.AverageCost, 4, MidpointRounding.AwayFromZero));

        var custBalances = await db.CustomerBalances
            .AsNoTracking()
            .Where(b => b.ReceivableBalance > 0)
            .ToListAsync(ct);

        var suppBalances = await db.SupplierBalances
            .AsNoTracking()
            .Where(b => b.PayableBalance > 0)
            .ToListAsync(ct);

        var treasury = await db.CashTreasuries
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);

        var bankAccounts = await db.BankAccounts
            .AsNoTracking()
            .Where(b => b.IsActive)
            .ToListAsync(ct);

        var summary = new OpeningBalanceSummaryDto(
            mainCount,
            mainVal,
            subCount,
            subVal,
            custBalances.Count,
            custBalances.Sum(b => b.ReceivableBalance),
            suppBalances.Count,
            suppBalances.Sum(b => b.PayableBalance),
            treasury?.CurrentBalance ?? 0m,
            bankAccounts.Count,
            bankAccounts.Sum(b => b.CurrentBalance));

        return Result<OpeningBalanceSummaryDto>.Success(summary);
    }

    public async Task<Result<InventoryDocumentDetailDto>> CreateInventoryOpeningAsync(
        CreateInventoryOpeningBalanceRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryDocumentDetailDto>(Permissions.Inventory.Create) is { } authError)
            return authError;

        return await inventoryValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var warehouse = await db.Warehouses.FirstOrDefaultAsync(w => w.Id == request.WarehouseId && w.IsActive, ct);
            if (warehouse is null)
                return Result<InventoryDocumentDetailDto>.Failure("OpeningBalance.WarehouseNotFound", "Warehouse was not found or is inactive.", ErrorType.NotFound);

            var lineRequests = new List<InventoryDocumentLineRequest>(request.Lines.Count);

            foreach (var l in request.Lines)
            {
                var batchId = l.ProductBatchId;
                if (!batchId.HasValue && !string.IsNullOrWhiteSpace(l.BatchNumber))
                {
                    var existingBatch = await db.ProductBatches.FirstOrDefaultAsync(b => b.ProductId == l.ProductId && b.BatchNumber == l.BatchNumber.Trim(), ct);
                    if (existingBatch != null)
                    {
                        batchId = existingBatch.Id;
                    }
                    else
                    {
                        var newBatch = new ProductBatch
                        {
                            ProductId = l.ProductId,
                            BatchNumber = l.BatchNumber.Trim(),
                            ExpirationDate = l.ExpiryDate,
                            IsActive = true
                        };
                        db.ProductBatches.Add(newBatch);
                        await db.SaveChangesAsync(ct);
                        batchId = newBatch.Id;
                    }
                }

                lineRequests.Add(new InventoryDocumentLineRequest(
                    l.ProductId,
                    batchId,
                    l.UnitId,
                    l.Quantity,
                    l.UnitCost,
                    l.StockStatus,
                    null,
                    "Opening Balance",
                    l.Notes));
            }

            var docReq = new CreateInventoryDocumentRequest(
                InventoryDocumentType.OpeningBalance,
                request.DocumentNumber,
                request.DocumentDate,
                request.WarehouseId,
                null,
                "Opening Balance Entry",
                request.Notes,
                lineRequests);

            var createdResult = await inventoryDocService.CreateAsync(docReq, ct);
            if (createdResult.IsFailure)
                return createdResult;

            var createdDoc = createdResult.Value!;

            // Automatically approve the opening balance document to post stock movements atomically
            var approveResult = await inventoryDocService.ApproveAsync(createdDoc.Id, new ApproveDocumentRequest(createdDoc.RowVersion), ct);
            if (approveResult.IsFailure)
                return approveResult;

            return approveResult;
        }, ct);
    }

    public async Task<Result<FinancialVoucherDto>> CreateFinancialOpeningAsync(
        CreateFinancialOpeningBalanceRequest request,
        CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialVoucherDto>(Permissions.Treasury.Create) is { } authError)
            return authError;

        return await financialValidator.ValidateAndExecuteAsync(request, async () =>
        {
            CreateFinancialVoucherRequest voucherReq;

            switch (request.OpeningType)
            {
                case FinancialOpeningType.CustomerReceivable:
                {
                    var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId && c.IsActive, ct);
                    if (customer is null)
                        return Result<FinancialVoucherDto>.Failure("OpeningBalance.CustomerNotFound", "Customer was not found or is inactive.", ErrorType.NotFound);

                    voucherReq = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.CustomerOpeningBalance,
                        null,
                        request.DocumentDate,
                        request.Amount,
                        PaymentMethod.Cash,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        customer.Id,
                        null,
                        null,
                        null,
                        $"Customer Opening Balance: {customer.Code} - {customer.NameAr}",
                        request.Notes ?? "Opening Balance Entry");
                    break;
                }

                case FinancialOpeningType.SupplierPayable:
                {
                    var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == request.SupplierId && s.IsActive, ct);
                    if (supplier is null)
                        return Result<FinancialVoucherDto>.Failure("OpeningBalance.SupplierNotFound", "Supplier was not found or is inactive.", ErrorType.NotFound);

                    voucherReq = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.SupplierOpeningBalance,
                        null,
                        request.DocumentDate,
                        request.Amount,
                        PaymentMethod.Cash,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        supplier.Id,
                        null,
                        $"Supplier Opening Balance: {supplier.Code} - {supplier.NameAr}",
                        request.Notes ?? "Opening Balance Entry");
                    break;
                }

                case FinancialOpeningType.CashTreasury:
                {
                    voucherReq = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.TreasuryOpeningBalance,
                        null,
                        request.DocumentDate,
                        request.Amount,
                        PaymentMethod.Cash,
                        PaymentAccountType.MainCashTreasury,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        "Main Cash Treasury Opening Float",
                        request.Notes ?? "Opening Balance Entry");
                    break;
                }

                case FinancialOpeningType.BankAccount:
                {
                    var bank = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == request.BankAccountId && b.IsActive, ct);
                    if (bank is null)
                        return Result<FinancialVoucherDto>.Failure("OpeningBalance.BankNotFound", "Bank account was not found or is inactive.", ErrorType.NotFound);

                    voucherReq = new CreateFinancialVoucherRequest(
                        FinancialVoucherType.TreasuryOpeningBalance,
                        null,
                        request.DocumentDate,
                        request.Amount,
                        PaymentMethod.BankTransfer,
                        PaymentAccountType.BankAccount,
                        bank.Id,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        $"Bank Opening Balance: {bank.BankNameEn}",
                        request.Notes ?? "Opening Balance Entry");
                    break;
                }

                default:
                    return Result<FinancialVoucherDto>.Failure("OpeningBalance.InvalidType", "Invalid opening balance type.", ErrorType.Validation);
            }

            var createdResult = await financialVoucherService.CreateAsync(voucherReq, ct);
            if (createdResult.IsFailure)
                return createdResult;

            var createdVoucher = createdResult.Value!;

            // Automatically approve the financial opening voucher to post ledger entries atomically
            var approveResult = await financialVoucherService.ApproveAsync(createdVoucher.Id, new ApproveDocumentRequest(createdVoucher.RowVersion), ct);
            if (approveResult.IsFailure)
                return approveResult;

            return approveResult;
        }, ct);
    }
}
