using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Inventory;

namespace SalesSystem.Application.Modules.Inventory;

public interface IInventoryDocumentService
{
    Task<Result<PagedResult<InventoryDocumentDto>>> GetPagedAsync(InventoryDocumentFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportDocumentsExcelAsync(InventoryDocumentFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportDocumentsPdfAsync(InventoryDocumentFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<InventoryDocumentDetailDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<InventoryDocumentDetailDto>> CreateAsync(CreateInventoryDocumentRequest request, CancellationToken ct = default);
    Task<Result<InventoryDocumentDetailDto>> UpdateAsync(int id, UpdateInventoryDocumentRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
    Task<Result<InventoryDocumentDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default);
    Task<Result<InventoryDocumentDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default);
}

public sealed class InventoryDocumentService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IAuditLogger auditLogger,
    ISystemSettingsAccessor settingsAccessor,
    IStockMovementService stockMovementService,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<InventoryDocumentFilterRequest> filterValidator,
    IValidator<CreateInventoryDocumentRequest> createValidator,
    IValidator<UpdateInventoryDocumentRequest> updateValidator,
    IValidator<ApproveDocumentRequest> approveValidator,
    IValidator<CancelDocumentRequest> cancelValidator,
    ILogger<InventoryDocumentService> logger) : IInventoryDocumentService
{
    private const int MaxExportRows = 5000;

    public Task<Result<PagedResult<InventoryDocumentDto>>> GetPagedAsync(InventoryDocumentFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<InventoryDocumentDto>>(Permissions.Inventory.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
                return currentUser.WarehouseForbidden<PagedResult<InventoryDocumentDto>>(request.WarehouseId.Value);

            var query = BuildDocumentsQuery(request);
            var paged = await query.ToPagedResultAsync(request, ct);
            return Result<PagedResult<InventoryDocumentDto>>.Success(paged);
        }, ct);
    }

    public async Task<Result<ExportFileResponse>> ExportDocumentsExcelAsync(InventoryDocumentFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Export) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var rows = await BuildDocumentsQuery(request).Take(MaxExportRows).ToListAsync(ct);

        var file = excelExport.Export(
            isArabic ? "مستندات_المخزون" : "InventoryDocuments",
            "InventoryDocuments",
            rows,
            BuildDocumentsColumns(isArabic));

        return Result<ExportFileResponse>.Success(file);
    }

    public async Task<Result<ExportFileResponse>> ExportDocumentsPdfAsync(InventoryDocumentFilterRequest request, bool isArabic, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Inventory.Print) is { } authError)
            return authError;

        if (request.WarehouseId.HasValue && !currentUser.CanAccessWarehouse(request.WarehouseId.Value))
            return currentUser.WarehouseForbidden<ExportFileResponse>(request.WarehouseId.Value);

        var rows = await BuildDocumentsQuery(request).Take(MaxExportRows).ToListAsync(ct);

        var file = pdfExport.ExportTable(
            isArabic ? "تقرير مستندات المخزون" : "Inventory Documents Report",
            "InventoryDocuments",
            isArabic,
            rows,
            BuildDocumentsColumns(isArabic));

        return Result<ExportFileResponse>.Success(file);
    }

    private IQueryable<InventoryDocumentDto> BuildDocumentsQuery(InventoryDocumentFilterRequest request)
    {
        var query = db.InventoryDocuments.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowedIds = currentUser.AllowedWarehouseIds;
            query = query.Where(d =>
                allowedIds.Contains(d.WarehouseId) ||
                (d.DestinationWarehouseId.HasValue && allowedIds.Contains(d.DestinationWarehouseId.Value)));
        }

        if (request.DocumentType.HasValue)
            query = query.Where(d => d.DocumentType == request.DocumentType.Value);

        if (request.Status.HasValue)
            query = query.Where(d => d.Status == request.Status.Value);

        if (request.WarehouseId.HasValue)
            query = query.Where(d => d.WarehouseId == request.WarehouseId.Value || d.DestinationWarehouseId == request.WarehouseId.Value);

        if (request.FromDate.HasValue)
            query = query.Where(d => d.DocumentDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(d => d.DocumentDate <= request.ToDate.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(d =>
                d.DocumentNumber.Contains(term) ||
                (d.Reason != null && d.Reason.Contains(term)) ||
                (d.Notes != null && d.Notes.Contains(term)));
        }

        query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("documentnumber", false) => query.OrderBy(d => d.DocumentNumber).ThenBy(d => d.Id),
            ("documentnumber", true) => query.OrderByDescending(d => d.DocumentNumber).ThenByDescending(d => d.Id),
            ("documentdate", false) => query.OrderBy(d => d.DocumentDate).ThenBy(d => d.Id),
            _ => query.OrderByDescending(d => d.DocumentDate).ThenByDescending(d => d.Id)
        };

        return query.Select(d => new InventoryDocumentDto(
            d.Id,
            d.DocumentType,
            d.DocumentNumber,
            d.DocumentDate,
            d.Status,
            d.WarehouseId,
            d.Warehouse.NameAr,
            d.Warehouse.NameEn,
            d.DestinationWarehouseId,
            d.DestinationWarehouse != null ? d.DestinationWarehouse.NameAr : null,
            d.DestinationWarehouse != null ? d.DestinationWarehouse.NameEn : null,
            d.TransferDirection,
            d.Reason,
            d.Notes,
            d.Lines.Count,
            d.Lines.Sum(l => l.LineTotal),
            d.CreatedAtUtc,
            d.CreatedBy,
            d.ApprovedAtUtc,
            d.ApprovedBy,
            d.CancelledAtUtc,
            d.CancelledBy,
            d.CancellationReason,
            d.RowVersion));
    }

    private static IReadOnlyList<ExportColumn<InventoryDocumentDto>> BuildDocumentsColumns(bool isArabic) =>
    [
        new(isArabic ? "رقم المستند" : "Document #", r => r.DocumentNumber),
        new(isArabic ? "نوع المستند" : "Type", r => r.DocumentType.ToString()),
        new(isArabic ? "التاريخ" : "Date", r => r.DocumentDate.ToString("yyyy-MM-dd")),
        new(isArabic ? "المستودع المصدر" : "Source Warehouse", r => isArabic ? r.WarehouseNameAr : r.WarehouseNameEn),
        new(isArabic ? "المستودع الوجهة" : "Destination Warehouse", r => (isArabic ? r.DestinationWarehouseNameAr : r.DestinationWarehouseNameEn) ?? "-"),
        new(isArabic ? "عدد البنود" : "Lines", r => r.LineCount),
        new(isArabic ? "إجمالي القيمة" : "Total Value", r => r.TotalValue),
        new(isArabic ? "الحالة" : "Status", r => r.Status.ToString()),
        new(isArabic ? "السبب / البيان" : "Reason", r => r.Reason ?? "-"),
        new(isArabic ? "ملاحظات" : "Notes", r => r.Notes ?? "-")
    ];

    public async Task<Result<InventoryDocumentDetailDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryDocumentDetailDto>(Permissions.Inventory.View) is { } authError)
            return authError;

        var doc = await db.InventoryDocuments
            .AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new InventoryDocumentDetailDto(
                d.Id,
                d.DocumentType,
                d.DocumentNumber,
                d.DocumentDate,
                d.Status,
                d.WarehouseId,
                d.Warehouse.NameAr,
                d.Warehouse.NameEn,
                d.DestinationWarehouseId,
                d.DestinationWarehouse != null ? d.DestinationWarehouse.NameAr : null,
                d.DestinationWarehouse != null ? d.DestinationWarehouse.NameEn : null,
                d.TransferDirection,
                d.Reason,
                d.Notes,
                d.CreatedAtUtc,
                d.CreatedBy,
                d.ApprovedAtUtc,
                d.ApprovedBy,
                d.CancelledAtUtc,
                d.CancelledBy,
                d.CancellationReason,
                d.RowVersion,
                d.Lines
                    .OrderBy(l => l.Id)
                    .Select(l => new InventoryDocumentLineDto(
                        l.Id,
                        l.ProductId,
                        l.Product.Code,
                        l.Product.NameAr,
                        l.Product.NameEn,
                        l.ProductBatchId,
                        l.ProductBatch != null ? l.ProductBatch.BatchNumber : null,
                        l.ProductBatch != null ? l.ProductBatch.ExpirationDate : null,
                        l.UnitId,
                        l.Unit.NameAr,
                        l.Unit.NameEn,
                        l.Quantity,
                        l.BaseQuantity,
                        l.UnitCost,
                        l.LineTotal,
                        l.StockStatus,
                        l.TargetStockStatus,
                        l.Reason,
                        l.Notes))
                    .ToList()))
            .FirstOrDefaultAsync(ct);

        if (doc is null)
            return Result<InventoryDocumentDetailDto>.Failure("Inventory.DocumentNotFound", "Inventory document not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(doc.WarehouseId) &&
            (!doc.DestinationWarehouseId.HasValue || !currentUser.CanAccessWarehouse(doc.DestinationWarehouseId.Value)))
        {
            return currentUser.WarehouseForbidden<InventoryDocumentDetailDto>(doc.WarehouseId);
        }

        return Result<InventoryDocumentDetailDto>.Success(doc);
    }

    public Task<Result<InventoryDocumentDetailDto>> CreateAsync(CreateInventoryDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryDocumentDetailDto>(Permissions.Inventory.Create) is { } authError)
            return Task.FromResult(authError);

        if (!currentUser.CanAccessWarehouse(request.WarehouseId))
            return Task.FromResult(currentUser.WarehouseForbidden<InventoryDocumentDetailDto>(request.WarehouseId));

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var headerValidation = await ValidateDocumentHeaderAsync(
                request.DocumentType,
                request.WarehouseId,
                request.DestinationWarehouseId,
                request.Reason,
                request.Lines,
                ct);

            if (headerValidation.IsFailure)
                return Result<InventoryDocumentDetailDto>.Failure(headerValidation.Error!);

            var preparedLines = await PrepareLinesAsync(request.DocumentType, request.Lines, ct);
            if (preparedLines.IsFailure)
                return Result<InventoryDocumentDetailDto>.Failure(preparedLines.Error!);

            var docNumber = await ResolveDocumentNumberAsync(request.DocumentType, request.DocumentNumber, request.DocumentDate.Year, ct);
            if (docNumber.IsFailure)
                return Result<InventoryDocumentDetailDto>.Failure(docNumber.Error!);

            var doc = new InventoryDocument
            {
                DocumentType = request.DocumentType,
                DocumentNumber = docNumber.Value!,
                DocumentDate = request.DocumentDate,
                Status = DocumentStatus.Draft,
                WarehouseId = request.WarehouseId,
                DestinationWarehouseId = request.DocumentType == InventoryDocumentType.WarehouseTransfer ? request.DestinationWarehouseId : null,
                TransferDirection = headerValidation.Value,
                Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                Lines = preparedLines.Value!
            };

            await db.ExecuteInTransactionAsync(async innerCt =>
            {
                db.InventoryDocuments.Add(doc);
                await db.SaveChangesAsync(innerCt);
                await auditLogger.LogAsync(
                    "Create",
                    nameof(InventoryDocument),
                    doc.Id.ToString(),
                    null,
                    new { doc.DocumentNumber, doc.DocumentType, doc.WarehouseId, LineCount = doc.Lines.Count },
                    innerCt);
            }, ct);

            return await GetByIdAsync(doc.Id, ct);
        }, ct);
    }

    public Task<Result<InventoryDocumentDetailDto>> UpdateAsync(int id, UpdateInventoryDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryDocumentDetailDto>(Permissions.Inventory.Update) is { } authError)
            return Task.FromResult(authError);

        if (!currentUser.CanAccessWarehouse(request.WarehouseId))
            return Task.FromResult(currentUser.WarehouseForbidden<InventoryDocumentDetailDto>(request.WarehouseId));

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var doc = await db.InventoryDocuments
                .Include(d => d.Lines)
                .FirstOrDefaultAsync(d => d.Id == id, ct);

            if (doc is null)
                return Result<InventoryDocumentDetailDto>.Failure("Inventory.DocumentNotFound", "Inventory document not found.", ErrorType.NotFound);

            if (!currentUser.CanAccessWarehouse(doc.WarehouseId))
                return currentUser.WarehouseForbidden<InventoryDocumentDetailDto>(doc.WarehouseId);

            if (doc.Status != DocumentStatus.Draft)
            {
                return Result<InventoryDocumentDetailDto>.Failure(
                    "Inventory.DocumentImmutable",
                    $"Document '{doc.DocumentNumber}' is {doc.Status} and cannot be edited. Use cancellation/reversal for approved documents.",
                    ErrorType.Validation);
            }

            if (doc.DocumentType == InventoryDocumentType.WarehouseTransfer &&
                (!request.DestinationWarehouseId.HasValue || request.DestinationWarehouseId.Value == request.WarehouseId))
            {
                return Result<InventoryDocumentDetailDto>.Failure(
                    "Inventory.InvalidTransfer",
                    "A valid different destination warehouse is required for warehouse transfers.",
                    ErrorType.Validation);
            }

            if (doc.DocumentType == InventoryDocumentType.StockStatusAdjustment &&
                request.Lines.Any(l => !l.TargetStockStatus.HasValue || l.TargetStockStatus.Value == l.StockStatus))
            {
                return Result<InventoryDocumentDetailDto>.Failure(
                    "Inventory.InvalidStatusAdjustment",
                    "Each status adjustment line requires a target stock status different from the source status.",
                    ErrorType.Validation);
            }

            var headerValidation = await ValidateDocumentHeaderAsync(
                doc.DocumentType,
                request.WarehouseId,
                request.DestinationWarehouseId,
                request.Reason,
                request.Lines,
                ct);

            if (headerValidation.IsFailure)
                return Result<InventoryDocumentDetailDto>.Failure(headerValidation.Error!);

            var preparedLines = await PrepareLinesAsync(doc.DocumentType, request.Lines, ct);
            if (preparedLines.IsFailure)
                return Result<InventoryDocumentDetailDto>.Failure(preparedLines.Error!);

            db.SetOriginalRowVersion(doc, request.RowVersion);
            doc.DocumentDate = request.DocumentDate;
            doc.WarehouseId = request.WarehouseId;
            doc.DestinationWarehouseId = doc.DocumentType == InventoryDocumentType.WarehouseTransfer ? request.DestinationWarehouseId : null;
            doc.TransferDirection = headerValidation.Value;
            doc.Reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            doc.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

            db.InventoryDocumentLines.RemoveRange(doc.Lines);
            doc.Lines = preparedLines.Value!;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    await db.SaveChangesAsync(innerCt);
                    await auditLogger.LogAsync(
                        "Update",
                        nameof(InventoryDocument),
                        doc.Id.ToString(),
                        null,
                        new { doc.DocumentNumber, doc.DocumentDate, LineCount = doc.Lines.Count },
                        innerCt);
                }, ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<InventoryDocumentDetailDto>.Failure(
                    "Concurrency.Conflict",
                    "This document was modified by another user. Please reload and try again.",
                    ErrorType.Conflict);
            }

            return await GetByIdAsync(doc.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Inventory.Delete) is { } authError)
            return authError;

        var doc = await db.InventoryDocuments.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (doc is null)
            return Result.Failure("Inventory.DocumentNotFound", "Inventory document not found.", ErrorType.NotFound);

        if (!currentUser.CanAccessWarehouse(doc.WarehouseId))
            return Result.Failure("Auth.WarehouseForbidden", $"Access to warehouse {doc.WarehouseId} is forbidden.", ErrorType.Forbidden);

        if (doc.Status != DocumentStatus.Draft)
        {
            return Result.Failure(
                "Inventory.DocumentImmutable",
                $"Document '{doc.DocumentNumber}' is {doc.Status} and cannot be deleted. Use cancellation/reversal for approved documents.",
                ErrorType.Validation);
        }

        await db.ExecuteInTransactionAsync(async innerCt =>
        {
            db.InventoryDocuments.Remove(doc);
            await db.SaveChangesAsync(innerCt);
            await auditLogger.LogAsync("Delete", nameof(InventoryDocument), id.ToString(), new { doc.DocumentNumber }, null, innerCt);
        }, ct);

        return Result.Success();
    }

    public Task<Result<InventoryDocumentDetailDto>> ApproveAsync(int id, ApproveDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryDocumentDetailDto>(Permissions.Inventory.Approve) is { } authError)
            return Task.FromResult(authError);

        return approveValidator.ValidateAndExecuteAsync(request, async () =>
        {
            Result<InventoryDocumentDetailDto>? failureResult = null;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    var doc = await db.InventoryDocuments
                        .Include(d => d.Lines)
                        .FirstOrDefaultAsync(d => d.Id == id, innerCt);

                    if (doc is null)
                    {
                        failureResult = Result<InventoryDocumentDetailDto>.Failure("Inventory.DocumentNotFound", "Inventory document not found.", ErrorType.NotFound);
                        return;
                    }

                    if (!currentUser.CanAccessWarehouse(doc.WarehouseId))
                    {
                        failureResult = currentUser.WarehouseForbidden<InventoryDocumentDetailDto>(doc.WarehouseId);
                        return;
                    }

                    if (doc.Status != DocumentStatus.Draft)
                    {
                        failureResult = Result<InventoryDocumentDetailDto>.Failure(
                            "Inventory.InvalidStatus",
                            $"Only Draft documents can be approved. Current status is {doc.Status}.",
                            ErrorType.Conflict);
                        return;
                    }

                    db.SetOriginalRowVersion(doc, request.RowVersion);
                    doc.MarkApproved(dateTime.UtcNow, currentUser.Username ?? "System");
                    await db.SaveChangesAsync(innerCt);

                    var refType = MapReferenceType(doc.DocumentType);

                    foreach (var line in doc.Lines.OrderBy(l => l.Id))
                    {
                        if (doc.DocumentType == InventoryDocumentType.GoodsReceipt || doc.DocumentType == InventoryDocumentType.OpeningBalance)
                        {
                            var res = await stockMovementService.PostInboundAsync(
                                new StockMovementPostingRequest(
                                    doc.WarehouseId,
                                    line.ProductId,
                                    line.ProductBatchId,
                                    line.UnitId,
                                    line.Quantity,
                                    line.BaseQuantity,
                                    line.UnitCost,
                                    line.StockStatus,
                                    refType,
                                    doc.Id,
                                    line.Id,
                                    doc.DocumentNumber,
                                    line.Notes ?? doc.Notes),
                                innerCt);

                            if (res.IsFailure)
                                throw new TransactionAbortException(res.Error!);

                            line.UnitCost = res.Value!.UnitCost;
                            line.LineTotal = decimal.Round(line.BaseQuantity * line.UnitCost, 4, MidpointRounding.AwayFromZero);
                        }
                        else if (doc.DocumentType == InventoryDocumentType.GoodsIssue)
                        {
                            var res = await stockMovementService.PostOutboundAsync(
                                new StockMovementPostingRequest(
                                    doc.WarehouseId,
                                    line.ProductId,
                                    line.ProductBatchId,
                                    line.UnitId,
                                    line.Quantity,
                                    line.BaseQuantity,
                                    0m,
                                    line.StockStatus,
                                    refType,
                                    doc.Id,
                                    line.Id,
                                    doc.DocumentNumber,
                                    line.Notes ?? doc.Notes),
                                enforceExpiryPolicy: true,
                                innerCt);

                            if (res.IsFailure)
                                throw new TransactionAbortException(res.Error!);

                            line.UnitCost = res.Value!.UnitCost;
                            line.LineTotal = decimal.Round(line.BaseQuantity * line.UnitCost, 4, MidpointRounding.AwayFromZero);
                        }
                        else if (doc.DocumentType == InventoryDocumentType.WarehouseTransfer)
                        {
                            var res = await stockMovementService.PostTransferAsync(
                                doc.WarehouseId,
                                doc.DestinationWarehouseId!.Value,
                                line.ProductId,
                                line.ProductBatchId,
                                line.UnitId,
                                line.Quantity,
                                line.BaseQuantity,
                                line.StockStatus,
                                refType,
                                doc.Id,
                                line.Id,
                                doc.DocumentNumber,
                                line.Reason ?? doc.Reason ?? doc.Notes,
                                innerCt);

                            if (res.IsFailure)
                                throw new TransactionAbortException(res.Error!);

                            line.UnitCost = res.Value!;
                            line.LineTotal = decimal.Round(line.BaseQuantity * line.UnitCost, 4, MidpointRounding.AwayFromZero);
                        }
                        else if (doc.DocumentType == InventoryDocumentType.StockStatusAdjustment)
                        {
                            var res = await stockMovementService.PostStatusAdjustmentAsync(
                                doc.WarehouseId,
                                line.ProductId,
                                line.ProductBatchId,
                                line.UnitId,
                                line.Quantity,
                                line.BaseQuantity,
                                line.StockStatus,
                                line.TargetStockStatus!.Value,
                                doc.Id,
                                line.Id,
                                doc.DocumentNumber,
                                line.Reason ?? doc.Reason ?? doc.Notes,
                                innerCt);

                            if (res.IsFailure)
                                throw new TransactionAbortException(res.Error!);

                            line.UnitCost = res.Value!;
                            line.LineTotal = decimal.Round(line.BaseQuantity * line.UnitCost, 4, MidpointRounding.AwayFromZero);
                        }
                    }

                    await db.SaveChangesAsync(innerCt);
                    await auditLogger.LogAsync(
                        "Approve",
                        nameof(InventoryDocument),
                        doc.Id.ToString(),
                        new { Status = DocumentStatus.Draft },
                        new { Status = DocumentStatus.Approved, doc.DocumentNumber, TotalValue = doc.Lines.Sum(l => l.LineTotal) },
                        innerCt);
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<InventoryDocumentDetailDto>.Failure(ex.Error);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<InventoryDocumentDetailDto>.Failure(
                    "Concurrency.Conflict",
                    "Stock balance or document changed concurrently. Please reload and retry approval.",
                    ErrorType.Conflict);
            }

            if (failureResult is not null)
                return failureResult;

            logger.LogInformation("Inventory document {DocumentId} approved by {Username}.", id, currentUser.Username ?? "System");
            return await GetByIdAsync(id, ct);
        }, ct);
    }

    public Task<Result<InventoryDocumentDetailDto>> CancelAsync(int id, CancelDocumentRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<InventoryDocumentDetailDto>(Permissions.Inventory.Cancel) is { } authError)
            return Task.FromResult(authError);

        return cancelValidator.ValidateAndExecuteAsync(request, async () =>
        {
            Result<InventoryDocumentDetailDto>? failureResult = null;

            try
            {
                await db.ExecuteInTransactionAsync(async innerCt =>
                {
                    var doc = await db.InventoryDocuments
                        .FirstOrDefaultAsync(d => d.Id == id, innerCt);

                    if (doc is null)
                    {
                        failureResult = Result<InventoryDocumentDetailDto>.Failure("Inventory.DocumentNotFound", "Inventory document not found.", ErrorType.NotFound);
                        return;
                    }

                    if (!currentUser.CanAccessWarehouse(doc.WarehouseId))
                    {
                        failureResult = currentUser.WarehouseForbidden<InventoryDocumentDetailDto>(doc.WarehouseId);
                        return;
                    }

                    if (doc.Status != DocumentStatus.Approved)
                    {
                        failureResult = Result<InventoryDocumentDetailDto>.Failure(
                            "Inventory.InvalidCancellation",
                            $"Only Approved documents can be cancelled via reversal. Current status is {doc.Status}.",
                            ErrorType.Validation);
                        return;
                    }

                    db.SetOriginalRowVersion(doc, request.RowVersion);
                    doc.MarkCancelled(dateTime.UtcNow, currentUser.Username ?? "System", request.Reason);
                    await db.SaveChangesAsync(innerCt);

                    var reversalResult = await stockMovementService.ReverseReferenceDocumentAsync(
                        MapReferenceType(doc.DocumentType),
                        doc.Id,
                        request.Reason,
                        innerCt);

                    if (reversalResult.IsFailure)
                        throw new TransactionAbortException(reversalResult.Error!);

                    await auditLogger.LogAsync(
                        "Cancel",
                        nameof(InventoryDocument),
                        doc.Id.ToString(),
                        new { Status = DocumentStatus.Approved },
                        new { Status = DocumentStatus.Cancelled, doc.DocumentNumber, doc.CancellationReason },
                        innerCt);
                }, ct);
            }
            catch (TransactionAbortException ex)
            {
                return Result<InventoryDocumentDetailDto>.Failure(ex.Error);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<InventoryDocumentDetailDto>.Failure(
                    "Concurrency.Conflict",
                    "Document or stock balances changed concurrently. Please reload and retry cancellation.",
                    ErrorType.Conflict);
            }

            if (failureResult is not null)
                return failureResult;

            logger.LogInformation("Inventory document {DocumentId} cancelled and reversed by {Username}.", id, currentUser.Username ?? "System");
            return await GetByIdAsync(id, ct);
        }, ct);
    }

    private async Task<Result<TransferDirection?>> ValidateDocumentHeaderAsync(
        InventoryDocumentType documentType,
        int warehouseId,
        int? destinationWarehouseId,
        string? headerReason,
        IReadOnlyList<InventoryDocumentLineRequest> lines,
        CancellationToken ct)
    {
        var sourceWarehouse = await db.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == warehouseId)
            .Select(w => new { w.Id, w.Type, w.IsActive })
            .FirstOrDefaultAsync(ct);

        if (sourceWarehouse is null || !sourceWarehouse.IsActive)
            return Result<TransferDirection?>.Failure("Inventory.InvalidWarehouse", "Source warehouse was not found or is inactive.", ErrorType.Validation);

        if (documentType == InventoryDocumentType.GoodsReceipt)
        {
            if (sourceWarehouse.Type != WarehouseType.Main)
            {
                return Result<TransferDirection?>.Failure(
                    "Inventory.ReceiptMainOnly",
                    "Goods Receipt is only permitted for the Main Warehouse.",
                    ErrorType.Validation);
            }
            return Result<TransferDirection?>.Success(null);
        }

        if (documentType != InventoryDocumentType.WarehouseTransfer)
            return Result<TransferDirection?>.Success(null);

        var destWarehouse = await db.Warehouses
            .AsNoTracking()
            .Where(w => w.Id == destinationWarehouseId!.Value)
            .Select(w => new { w.Id, w.Type, w.IsActive })
            .FirstOrDefaultAsync(ct);

        if (destWarehouse is null || !destWarehouse.IsActive)
            return Result<TransferDirection?>.Failure("Inventory.InvalidWarehouse", "Destination warehouse was not found or is inactive.", ErrorType.Validation);

        if (sourceWarehouse.Type == WarehouseType.Main && destWarehouse.Type == WarehouseType.SubWarehouse)
            return Result<TransferDirection?>.Success(TransferDirection.MainToSub);

        if (sourceWarehouse.Type == WarehouseType.SubWarehouse && destWarehouse.Type == WarehouseType.Main)
        {
            var hasHeaderReason = !string.IsNullOrWhiteSpace(headerReason);
            if (!hasHeaderReason && lines.Any(l => string.IsNullOrWhiteSpace(l.Reason)))
            {
                return Result<TransferDirection?>.Failure(
                    "Inventory.ReturnReasonRequired",
                    "A return reason must be recorded when transferring goods from a sub-warehouse back to the Main Warehouse.",
                    ErrorType.Validation);
            }

            return Result<TransferDirection?>.Success(TransferDirection.SubToMain);
        }

        return Result<TransferDirection?>.Failure(
            "Inventory.InvalidTransferDirection",
            "Warehouse transfers are supported only between the Main Warehouse and a Sub-Warehouse.",
            ErrorType.Validation);
    }

    private async Task<Result<List<InventoryDocumentLine>>> PrepareLinesAsync(
        InventoryDocumentType docType,
        IReadOnlyList<InventoryDocumentLineRequest> lineRequests,
        CancellationToken ct)
    {
        var productIds = lineRequests.Select(l => l.ProductId).Distinct().ToArray();
        var products = await db.Products
            .AsNoTracking()
            .Include(p => p.ProductUnits)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        var batchIds = lineRequests.Where(l => l.ProductBatchId.HasValue).Select(l => l.ProductBatchId!.Value).Distinct().ToArray();
        var batches = batchIds.Length == 0
            ? new Dictionary<int, (int ProductId, bool IsActive)>()
            : await db.ProductBatches
                .AsNoTracking()
                .Where(b => batchIds.Contains(b.Id))
                .ToDictionaryAsync(b => b.Id, b => (b.ProductId, b.IsActive), ct);

        var prepared = new List<InventoryDocumentLine>(lineRequests.Count);
        foreach (var req in lineRequests)
        {
            if (!products.TryGetValue(req.ProductId, out var product) || !product.IsActive)
                return Result<List<InventoryDocumentLine>>.Failure("Inventory.InvalidProduct", $"Product {req.ProductId} was not found or is inactive.", ErrorType.Validation);

            if (req.ProductBatchId.HasValue)
            {
                if (!batches.TryGetValue(req.ProductBatchId.Value, out var batch) || !batch.IsActive || batch.ProductId != req.ProductId)
                {
                    return Result<List<InventoryDocumentLine>>.Failure(
                        "Inventory.InvalidBatch",
                        $"Batch {req.ProductBatchId.Value} is invalid, inactive, or does not belong to product {product.Code}.",
                        ErrorType.Validation);
                }
            }

            decimal baseQty;
            try
            {
                baseQty = product.NormalizeToBaseUnit(req.Quantity, req.UnitId);
            }
            catch (DomainException ex)
            {
                return Result<List<InventoryDocumentLine>>.Failure("Inventory.InvalidUnit", ex.Message, ErrorType.Validation);
            }

            var unitCost = (docType == InventoryDocumentType.GoodsReceipt || docType == InventoryDocumentType.OpeningBalance)
                ? decimal.Round(req.UnitCost, 4, MidpointRounding.AwayFromZero)
                : 0m;

            prepared.Add(new InventoryDocumentLine
            {
                ProductId = req.ProductId,
                ProductBatchId = req.ProductBatchId,
                UnitId = req.UnitId,
                Quantity = decimal.Truncate(req.Quantity),
                BaseQuantity = decimal.Truncate(baseQty),
                UnitCost = unitCost,
                LineTotal = decimal.Round(baseQty * unitCost, 4, MidpointRounding.AwayFromZero),
                StockStatus = req.StockStatus,
                TargetStockStatus = docType == InventoryDocumentType.StockStatusAdjustment ? req.TargetStockStatus : null,
                Reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim(),
                Notes = string.IsNullOrWhiteSpace(req.Notes) ? null : req.Notes.Trim()
            });
        }

        return Result<List<InventoryDocumentLine>>.Success(prepared);
    }

    private async Task<Result<string>> ResolveDocumentNumberAsync(
        InventoryDocumentType docType,
        string? requestedNumber,
        int documentYear,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requestedNumber))
        {
            var trimmed = requestedNumber.Trim();
            var exists = await db.InventoryDocuments.AnyAsync(d => d.DocumentNumber == trimmed, ct);
            if (exists)
                return Result<string>.Failure("Inventory.DuplicateDocumentNumber", $"Document number '{trimmed}' already exists.", ErrorType.Conflict);
            return Result<string>.Success(trimmed);
        }

        var runtime = await settingsAccessor.GetRuntimeSettingsAsync(ct);
        var prefix = docType switch
        {
            InventoryDocumentType.GoodsReceipt => "GRN-",
            InventoryDocumentType.GoodsIssue => "ISS-",
            InventoryDocumentType.WarehouseTransfer => runtime.InventoryTransferPrefix,
            InventoryDocumentType.StockStatusAdjustment => "ADJ-",
            InventoryDocumentType.OpeningBalance => "IOB-",
            _ => "DOC-"
        };

        var existingCount = await db.InventoryDocuments.CountAsync(d => d.DocumentType == docType, ct);
        for (var attempt = 1; attempt <= 25; attempt++)
        {
            var candidate = SettingsFormattingHelper.FormatDocumentNumber(
                prefix,
                documentYear,
                runtime.IncludeYearInDocumentNumber,
                existingCount + attempt,
                runtime.DocumentSequenceDigits);

            if (!await db.InventoryDocuments.AnyAsync(d => d.DocumentNumber == candidate, ct))
                return Result<string>.Success(candidate);
        }

        return Result<string>.Failure("Inventory.DocumentNumberGenerationFailed", "Unable to generate a unique document number.", ErrorType.Conflict);
    }

    private static StockReferenceType MapReferenceType(InventoryDocumentType docType) => docType switch
    {
        InventoryDocumentType.GoodsReceipt => StockReferenceType.GoodsReceipt,
        InventoryDocumentType.GoodsIssue => StockReferenceType.GoodsIssue,
        InventoryDocumentType.WarehouseTransfer => StockReferenceType.WarehouseTransfer,
        InventoryDocumentType.StockStatusAdjustment => StockReferenceType.StockStatusAdjustment,
        InventoryDocumentType.OpeningBalance => StockReferenceType.InventoryOpeningBalance,
        _ => throw new ArgumentOutOfRangeException(nameof(docType), docType, null)
    };

    private sealed class TransactionAbortException(ApiError error) : Exception(error.Message)
    {
        public ApiError Error { get; } = error;
    }
}
