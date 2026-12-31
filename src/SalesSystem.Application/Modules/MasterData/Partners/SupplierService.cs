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

namespace SalesSystem.Application.Modules.MasterData.Partners;

public interface ISupplierService
{
    Task<Result<PagedResult<SupplierDto>>> GetPagedAsync(SupplierFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<SupplierDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<SupplierDto>> CreateAsync(CreateSupplierRequest request, CancellationToken cancellationToken = default);
    Task<Result<SupplierDto>> UpdateAsync(int id, UpdateSupplierRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(SupplierFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(SupplierFilterRequest request, bool isRtl, CancellationToken cancellationToken = default);
}

public sealed class SupplierService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IMasterDataUsageGuard usageGuard,
    IAuditLogger auditLogger,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<SupplierFilterRequest> filterValidator,
    IValidator<CreateSupplierRequest> createValidator,
    IValidator<UpdateSupplierRequest> updateValidator) : ISupplierService
{
    private IQueryable<Supplier> BuildFilteredQuery(SupplierFilterRequest request)
    {
        var query = db.Suppliers.AsNoTracking();

        if (request.CountryId.HasValue)
            query = query.Where(s => s.Area.City.CountryId == request.CountryId.Value);

        if (request.CityId.HasValue)
            query = query.Where(s => s.Area.CityId == request.CityId.Value);

        if (request.AreaId.HasValue)
            query = query.Where(s => s.AreaId == request.AreaId.Value);

        if (request.IsActive.HasValue)
            query = query.Where(s => s.IsActive == request.IsActive.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(s =>
                s.Code.Contains(term) ||
                s.NameAr.Contains(term) ||
                s.NameEn.Contains(term) ||
                (s.Phone != null && s.Phone.Contains(term)));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("code", false) => query.OrderBy(s => s.Code).ThenBy(s => s.Id),
            ("code", true) => query.OrderByDescending(s => s.Code).ThenByDescending(s => s.Id),
            ("namear", false) => query.OrderBy(s => s.NameAr).ThenBy(s => s.Id),
            ("namear", true) => query.OrderByDescending(s => s.NameAr).ThenByDescending(s => s.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(s => s.NameEn).ThenByDescending(s => s.Id)
                : query.OrderBy(s => s.NameEn).ThenBy(s => s.Id)
        };
    }

    public Task<Result<PagedResult<SupplierDto>>> GetPagedAsync(SupplierFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<SupplierDto>>(Permissions.MasterData.PartnersView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var paged = await BuildFilteredQuery(request)
                .Select(s => new SupplierDto(
                    s.Id, s.Code, s.NameAr, s.NameEn, s.Phone, s.Email,
                    s.AreaId, s.Area.NameAr, s.Area.NameEn,
                    s.Area.CityId, s.Area.City.NameAr, s.Area.City.NameEn,
                    s.Area.City.CountryId, s.Area.City.Country.NameAr, s.Area.City.Country.NameEn,
                    s.DetailedAddress, s.IsActive, s.CreatedAtUtc, s.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<SupplierDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<SupplierDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SupplierDto>(Permissions.MasterData.PartnersView) is { } authError)
            return authError;

        var dto = await db.Suppliers.AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => new SupplierDto(
                s.Id, s.Code, s.NameAr, s.NameEn, s.Phone, s.Email,
                s.AreaId, s.Area.NameAr, s.Area.NameEn,
                s.Area.CityId, s.Area.City.NameAr, s.Area.City.NameEn,
                s.Area.City.CountryId, s.Area.City.Country.NameAr, s.Area.City.Country.NameEn,
                s.DetailedAddress, s.IsActive, s.CreatedAtUtc, s.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<SupplierDto>.Failure("Supplier.NotFound", "Supplier not found.", ErrorType.NotFound)
            : Result<SupplierDto>.Success(dto);
    }

    public Task<Result<SupplierDto>> CreateAsync(CreateSupplierRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SupplierDto>(Permissions.MasterData.PartnersCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim();
            if (await db.Suppliers.AnyAsync(s => s.Code == code, cancellationToken))
                return Result<SupplierDto>.Failure("Supplier.DuplicateCode", $"Supplier code '{code}' already exists.", ErrorType.Conflict);

            if (!await db.Areas.AnyAsync(a => a.Id == request.AreaId, cancellationToken))
                return Result<SupplierDto>.Failure("Area.NotFound", "Selected area does not exist.", ErrorType.NotFound);

            var entity = new Supplier
            {
                Code = code,
                NameAr = request.NameAr.Trim(),
                NameEn = request.NameEn.Trim(),
                Phone = request.Phone?.Trim(),
                Email = request.Email?.Trim(),
                AreaId = request.AreaId,
                DetailedAddress = request.DetailedAddress?.Trim(),
                IsActive = request.IsActive
            };

            db.Suppliers.Add(entity);
            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Create", nameof(Supplier), entity.Id.ToString(), null,
                new { entity.Code, entity.NameEn, entity.AreaId }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<SupplierDto>> UpdateAsync(int id, UpdateSupplierRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<SupplierDto>(Permissions.MasterData.PartnersUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
            if (entity is null)
                return Result<SupplierDto>.Failure("Supplier.NotFound", "Supplier not found.", ErrorType.NotFound);

            var code = request.Code.Trim();
            if (await db.Suppliers.AnyAsync(s => s.Id != id && s.Code == code, cancellationToken))
                return Result<SupplierDto>.Failure("Supplier.DuplicateCode", $"Supplier code '{code}' already exists.", ErrorType.Conflict);

            if (!await db.Areas.AnyAsync(a => a.Id == request.AreaId, cancellationToken))
                return Result<SupplierDto>.Failure("Area.NotFound", "Selected area does not exist.", ErrorType.NotFound);

            var oldValues = new { entity.Code, entity.NameEn, entity.AreaId, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);

            entity.Code = code;
            entity.NameAr = request.NameAr.Trim();
            entity.NameEn = request.NameEn.Trim();
            entity.Phone = request.Phone?.Trim();
            entity.Email = request.Email?.Trim();
            entity.AreaId = request.AreaId;
            entity.DetailedAddress = request.DetailedAddress?.Trim();
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Supplier), entity.Id.ToString(), oldValues,
                new { entity.Code, entity.NameEn, entity.AreaId, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.PartnersDelete) is { } authError)
            return authError;

        var entity = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Supplier.NotFound", "Supplier not found.", ErrorType.NotFound);

        if (await usageGuard.SupplierHasTransactionsAsync(id, cancellationToken))
            return Result.Failure("Supplier.HasTransactions", "Cannot delete a supplier with transactions. Deactivate instead.", ErrorType.BusinessRule);

        db.Suppliers.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Supplier), id.ToString(), new { entity.Code, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }

    public async Task<Result<ExportFileResponse>> ExportExcelAsync(SupplierFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = new List<ExportColumn<SupplierDto>>
        {
            new("Code", x => x.Code),
            new("Name (AR)", x => x.NameAr),
            new("Name (EN)", x => x.NameEn),
            new("Phone", x => x.Phone ?? "-"),
            new("Area", x => $"{x.CountryNameEn} / {x.CityNameEn} / {x.AreaNameEn}"),
            new("Active", x => x.IsActive ? "Yes" : "No")
        };

        return Result<ExportFileResponse>.Success(excelExport.Export("Suppliers", "suppliers", rows, columns));
    }

    public async Task<Result<ExportFileResponse>> ExportPdfAsync(SupplierFilterRequest request, bool isRtl, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = isRtl
            ? new List<ExportColumn<SupplierDto>>
            {
                new("الكود", x => x.Code),
                new("الاسم", x => x.NameAr),
                new("الهاتف", x => x.Phone ?? "-"),
                new("المنطقة", x => $"{x.CityNameAr} - {x.AreaNameAr}"),
                new("الحالة", x => x.IsActive ? "نشط" : "غير نشط")
            }
            : new List<ExportColumn<SupplierDto>>
            {
                new("Code", x => x.Code),
                new("Name", x => x.NameEn),
                new("Phone", x => x.Phone ?? "-"),
                new("Area", x => $"{x.CityNameEn} - {x.AreaNameEn}"),
                new("Status", x => x.IsActive ? "Active" : "Inactive")
            };

        return Result<ExportFileResponse>.Success(
            pdfExport.ExportTable(isRtl ? "قائمة الموردين" : "Suppliers Report", "suppliers", isRtl, rows, columns));
    }

    private Task<List<SupplierDto>> BuildExportRowsAsync(SupplierFilterRequest request, CancellationToken cancellationToken) =>
        BuildFilteredQuery(request)
            .Take(5000)
            .Select(s => new SupplierDto(
                s.Id, s.Code, s.NameAr, s.NameEn, s.Phone, s.Email,
                s.AreaId, s.Area.NameAr, s.Area.NameEn,
                s.Area.CityId, s.Area.City.NameAr, s.Area.City.NameEn,
                s.Area.City.CountryId, s.Area.City.Country.NameAr, s.Area.City.Country.NameEn,
                s.DetailedAddress, s.IsActive, s.CreatedAtUtc, s.RowVersion))
            .ToListAsync(cancellationToken);
}
