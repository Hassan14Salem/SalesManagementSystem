using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Warehouses;

public interface IWarehouseService
{
    Task<Result<PagedResult<WarehouseDto>>> GetPagedAsync(WarehouseFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<WarehouseDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<WarehouseDto>> CreateAsync(CreateWarehouseRequest request, CancellationToken cancellationToken = default);
    Task<Result<WarehouseDto>> UpdateAsync(int id, UpdateWarehouseRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(WarehouseFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(WarehouseFilterRequest request, bool isRtl, CancellationToken cancellationToken = default);
}

public sealed class WarehouseService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IMasterDataUsageGuard usageGuard,
    IAuditLogger auditLogger,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<WarehouseFilterRequest> filterValidator,
    IValidator<CreateWarehouseRequest> createValidator,
    IValidator<UpdateWarehouseRequest> updateValidator) : IWarehouseService
{
    private IQueryable<Warehouse> BuildFilteredQuery(WarehouseFilterRequest request)
    {
        var query = db.Warehouses.AsNoTracking();

        if (!currentUser.CanAccessAllWarehouses)
        {
            var allowedIds = currentUser.AllowedWarehouseIds;
            query = query.Where(w => allowedIds.Contains(w.Id));
        }

        if (request.Type.HasValue)
            query = query.Where(w => w.Type == request.Type.Value);

        if (request.IsActive.HasValue)
            query = query.Where(w => w.IsActive == request.IsActive.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(w => w.Code.Contains(term) || w.NameAr.Contains(term) || w.NameEn.Contains(term));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("code", false) => query.OrderBy(w => w.Code).ThenBy(w => w.Id),
            ("code", true) => query.OrderByDescending(w => w.Code).ThenByDescending(w => w.Id),
            ("namear", false) => query.OrderBy(w => w.NameAr).ThenBy(w => w.Id),
            ("namear", true) => query.OrderByDescending(w => w.NameAr).ThenByDescending(w => w.Id),
            ("type", false) => query.OrderBy(w => w.Type).ThenBy(w => w.Id),
            ("type", true) => query.OrderByDescending(w => w.Type).ThenByDescending(w => w.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(w => w.NameEn).ThenByDescending(w => w.Id)
                : query.OrderBy(w => w.Type).ThenBy(w => w.NameEn).ThenBy(w => w.Id)
        };
    }

    public Task<Result<PagedResult<WarehouseDto>>> GetPagedAsync(WarehouseFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<WarehouseDto>>(Permissions.MasterData.WarehousesView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var paged = await BuildFilteredQuery(request)
                .Select(w => new WarehouseDto(
                    w.Id,
                    w.Code,
                    w.NameAr,
                    w.NameEn,
                    w.Type,
                    w.SalesRepresentativeId,
                    w.SalesRepresentative != null ? w.SalesRepresentative.NameAr : null,
                    w.SalesRepresentative != null ? w.SalesRepresentative.NameEn : null,
                    w.IsActive,
                    w.CreatedAtUtc,
                    w.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<WarehouseDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<WarehouseDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<WarehouseDto>(Permissions.MasterData.WarehousesView) is { } authError)
            return authError;

        if (!currentUser.CanAccessWarehouse(id))
            return Result<WarehouseDto>.Failure("Warehouse.AccessDenied", "You do not have access to this warehouse.", ErrorType.Forbidden);

        var dto = await db.Warehouses.AsNoTracking()
            .Where(w => w.Id == id)
            .Select(w => new WarehouseDto(
                w.Id,
                w.Code,
                w.NameAr,
                w.NameEn,
                w.Type,
                w.SalesRepresentativeId,
                w.SalesRepresentative != null ? w.SalesRepresentative.NameAr : null,
                w.SalesRepresentative != null ? w.SalesRepresentative.NameEn : null,
                w.IsActive,
                w.CreatedAtUtc,
                w.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<WarehouseDto>.Failure("Warehouse.NotFound", "Warehouse not found.", ErrorType.NotFound)
            : Result<WarehouseDto>.Success(dto);
    }

    public Task<Result<WarehouseDto>> CreateAsync(CreateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<WarehouseDto>(Permissions.MasterData.WarehousesCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim();
            if (await db.Warehouses.AnyAsync(w => w.Code == code, cancellationToken))
                return Result<WarehouseDto>.Failure("Warehouse.DuplicateCode", $"Warehouse code '{code}' already exists.", ErrorType.Conflict);

            if (request.Type == WarehouseType.Main &&
                await db.Warehouses.AnyAsync(w => w.Type == WarehouseType.Main, cancellationToken))
            {
                return Result<WarehouseDto>.Failure(
                    "Warehouse.MultipleMainNotAllowed",
                    "Only one Main Warehouse is allowed in the system.",
                    ErrorType.BusinessRule);
            }

            if (request.SalesRepresentativeId.HasValue)
            {
                var repExists = await db.SalesRepresentatives.AnyAsync(r => r.Id == request.SalesRepresentativeId.Value, cancellationToken);
                if (!repExists)
                    return Result<WarehouseDto>.Failure("SalesRep.NotFound", "Selected sales representative does not exist.", ErrorType.NotFound);

                var repAssigned = await db.Warehouses.AnyAsync(w => w.SalesRepresentativeId == request.SalesRepresentativeId.Value, cancellationToken);
                if (repAssigned)
                    return Result<WarehouseDto>.Failure("Warehouse.SalesRepAlreadyAssigned", "This sales representative already has a dedicated warehouse.", ErrorType.Conflict);
            }

            var entity = new Warehouse
            {
                Code = code,
                NameAr = request.NameAr.Trim(),
                NameEn = request.NameEn.Trim(),
                Type = request.Type,
                SalesRepresentativeId = request.Type == WarehouseType.Main ? null : request.SalesRepresentativeId,
                IsActive = request.IsActive
            };

            db.Warehouses.Add(entity);
            await db.SaveChangesAsync(cancellationToken);

            await auditLogger.LogAsync("Create", nameof(Warehouse), entity.Id.ToString(), null, new { entity.Code, entity.NameEn, entity.Type, entity.SalesRepresentativeId }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<WarehouseDto>> UpdateAsync(int id, UpdateWarehouseRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<WarehouseDto>(Permissions.MasterData.WarehousesUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Warehouses.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
            if (entity is null)
                return Result<WarehouseDto>.Failure("Warehouse.NotFound", "Warehouse not found.", ErrorType.NotFound);

            if (!currentUser.CanAccessWarehouse(id))
                return Result<WarehouseDto>.Failure("Warehouse.AccessDenied", "You do not have access to this warehouse.", ErrorType.Forbidden);

            var code = request.Code.Trim();
            if (await db.Warehouses.AnyAsync(w => w.Id != id && w.Code == code, cancellationToken))
                return Result<WarehouseDto>.Failure("Warehouse.DuplicateCode", $"Warehouse code '{code}' already exists.", ErrorType.Conflict);

            if (request.Type == WarehouseType.Main &&
                await db.Warehouses.AnyAsync(w => w.Id != id && w.Type == WarehouseType.Main, cancellationToken))
            {
                return Result<WarehouseDto>.Failure(
                    "Warehouse.MultipleMainNotAllowed",
                    "Only one Main Warehouse is allowed in the system.",
                    ErrorType.BusinessRule);
            }

            if (request.SalesRepresentativeId.HasValue)
            {
                var repExists = await db.SalesRepresentatives.AnyAsync(r => r.Id == request.SalesRepresentativeId.Value, cancellationToken);
                if (!repExists)
                    return Result<WarehouseDto>.Failure("SalesRep.NotFound", "Selected sales representative does not exist.", ErrorType.NotFound);

                var repAssigned = await db.Warehouses.AnyAsync(
                    w => w.Id != id && w.SalesRepresentativeId == request.SalesRepresentativeId.Value, cancellationToken);
                if (repAssigned)
                    return Result<WarehouseDto>.Failure("Warehouse.SalesRepAlreadyAssigned", "This sales representative already has a dedicated warehouse.", ErrorType.Conflict);
            }

            var oldValues = new { entity.Code, entity.NameEn, entity.Type, entity.SalesRepresentativeId, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);
            entity.Code = code;
            entity.NameAr = request.NameAr.Trim();
            entity.NameEn = request.NameEn.Trim();
            entity.Type = request.Type;
            entity.SalesRepresentativeId = request.Type == WarehouseType.Main ? null : request.SalesRepresentativeId;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Warehouse), entity.Id.ToString(), oldValues, new { entity.Code, entity.NameEn, entity.Type, entity.SalesRepresentativeId, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.WarehousesDelete) is { } authError)
            return authError;

        if (!currentUser.CanAccessWarehouse(id))
            return Result.Failure("Warehouse.AccessDenied", "You do not have access to this warehouse.", ErrorType.Forbidden);

        var entity = await db.Warehouses.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Warehouse.NotFound", "Warehouse not found.", ErrorType.NotFound);

        if (await usageGuard.WarehouseHasTransactionsAsync(id, cancellationToken))
        {
            return Result.Failure(
                "Warehouse.HasTransactions",
                "Cannot delete a warehouse that has stock transactions. Deactivate it instead.",
                ErrorType.BusinessRule);
        }

        db.Warehouses.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Warehouse), id.ToString(), new { entity.Code, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }

    public async Task<Result<ExportFileResponse>> ExportExcelAsync(WarehouseFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = new List<ExportColumn<WarehouseDto>>
        {
            new("Code", x => x.Code),
            new("Name (AR)", x => x.NameAr),
            new("Name (EN)", x => x.NameEn),
            new("Type", x => x.Type.ToString()),
            new("Sales Representative", x => x.SalesRepresentativeNameEn ?? "-"),
            new("Active", x => x.IsActive ? "Yes" : "No")
        };

        return Result<ExportFileResponse>.Success(excelExport.Export("Warehouses", "warehouses", rows, columns));
    }

    public async Task<Result<ExportFileResponse>> ExportPdfAsync(WarehouseFilterRequest request, bool isRtl, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = isRtl
            ? new List<ExportColumn<WarehouseDto>>
            {
                new("الكود", x => x.Code),
                new("الاسم بالعربية", x => x.NameAr),
                new("الاسم بالإنجليزية", x => x.NameEn),
                new("النوع", x => x.Type == WarehouseType.Main ? "رئيسي" : "فرعي"),
                new("مندوب المبيعات", x => x.SalesRepresentativeNameAr ?? "-"),
                new("الحالة", x => x.IsActive ? "نشط" : "غير نشط")
            }
            : new List<ExportColumn<WarehouseDto>>
            {
                new("Code", x => x.Code),
                new("Name (AR)", x => x.NameAr),
                new("Name (EN)", x => x.NameEn),
                new("Type", x => x.Type.ToString()),
                new("Sales Rep", x => x.SalesRepresentativeNameEn ?? "-"),
                new("Status", x => x.IsActive ? "Active" : "Inactive")
            };

        return Result<ExportFileResponse>.Success(
            pdfExport.ExportTable(isRtl ? "قائمة المستودعات" : "Warehouses Report", "warehouses", isRtl, rows, columns));
    }

    private Task<List<WarehouseDto>> BuildExportRowsAsync(WarehouseFilterRequest request, CancellationToken cancellationToken) =>
        BuildFilteredQuery(request)
            .Take(5000)
            .Select(w => new WarehouseDto(
                w.Id, w.Code, w.NameAr, w.NameEn, w.Type, w.SalesRepresentativeId,
                w.SalesRepresentative != null ? w.SalesRepresentative.NameAr : null,
                w.SalesRepresentative != null ? w.SalesRepresentative.NameEn : null,
                w.IsActive, w.CreatedAtUtc, w.RowVersion))
            .ToListAsync(cancellationToken);
}
