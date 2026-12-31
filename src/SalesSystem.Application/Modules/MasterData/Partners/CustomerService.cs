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

public interface ICustomerService
{
    Task<Result<PagedResult<CustomerDto>>> GetPagedAsync(CustomerFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<CustomerDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<CustomerDto>> CreateAsync(CreateCustomerRequest request, CancellationToken cancellationToken = default);
    Task<Result<CustomerDto>> UpdateAsync(int id, UpdateCustomerRequest request, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<CustomerSalesRepresentativeAssignmentDto>>> GetAssignmentHistoryAsync(int customerId, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportExcelAsync(CustomerFilterRequest request, CancellationToken cancellationToken = default);
    Task<Result<ExportFileResponse>> ExportPdfAsync(CustomerFilterRequest request, bool isRtl, CancellationToken cancellationToken = default);
}

public sealed class CustomerService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IMasterDataUsageGuard usageGuard,
    IAuditLogger auditLogger,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<CustomerFilterRequest> filterValidator,
    IValidator<CreateCustomerRequest> createValidator,
    IValidator<UpdateCustomerRequest> updateValidator) : ICustomerService
{
    private IQueryable<Customer> BuildFilteredQuery(CustomerFilterRequest request)
    {
        var query = db.Customers.AsNoTracking();

        if (request.CountryId.HasValue)
            query = query.Where(c => c.Area.City.CountryId == request.CountryId.Value);

        if (request.CityId.HasValue)
            query = query.Where(c => c.Area.CityId == request.CityId.Value);

        if (request.AreaId.HasValue)
            query = query.Where(c => c.AreaId == request.AreaId.Value);

        if (request.SalesRepresentativeId.HasValue)
            query = query.Where(c => c.SalesRepresentativeId == request.SalesRepresentativeId.Value);

        if (request.IsActive.HasValue)
            query = query.Where(c => c.IsActive == request.IsActive.Value);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(c =>
                c.Code.Contains(term) ||
                c.NameAr.Contains(term) ||
                c.NameEn.Contains(term) ||
                (c.Phone != null && c.Phone.Contains(term)));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("code", false) => query.OrderBy(c => c.Code).ThenBy(c => c.Id),
            ("code", true) => query.OrderByDescending(c => c.Code).ThenByDescending(c => c.Id),
            ("namear", false) => query.OrderBy(c => c.NameAr).ThenBy(c => c.Id),
            ("namear", true) => query.OrderByDescending(c => c.NameAr).ThenByDescending(c => c.Id),
            ("creditlimit", false) => query.OrderBy(c => c.CreditLimit).ThenBy(c => c.Id),
            ("creditlimit", true) => query.OrderByDescending(c => c.CreditLimit).ThenByDescending(c => c.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(c => c.NameEn).ThenByDescending(c => c.Id)
                : query.OrderBy(c => c.NameEn).ThenBy(c => c.Id)
        };
    }

    public Task<Result<PagedResult<CustomerDto>>> GetPagedAsync(CustomerFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<PagedResult<CustomerDto>>(Permissions.MasterData.PartnersView) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var paged = await BuildFilteredQuery(request)
                .Select(c => new CustomerDto(
                    c.Id, c.Code, c.NameAr, c.NameEn, c.Phone, c.Email,
                    c.AreaId, c.Area.NameAr, c.Area.NameEn,
                    c.Area.CityId, c.Area.City.NameAr, c.Area.City.NameEn,
                    c.Area.City.CountryId, c.Area.City.Country.NameAr, c.Area.City.Country.NameEn,
                    c.DetailedAddress, c.CreditLimit, c.HasUnlimitedCredit,
                    c.SalesRepresentativeId,
                    c.SalesRepresentative != null ? c.SalesRepresentative.Code : null,
                    c.SalesRepresentative != null ? c.SalesRepresentative.NameAr : null,
                    c.SalesRepresentative != null ? c.SalesRepresentative.NameEn : null,
                    c.IsActive, c.CreatedAtUtc, c.RowVersion))
                .ToPagedResultAsync(request, cancellationToken);

            return Result<PagedResult<CustomerDto>>.Success(paged);
        }, cancellationToken);
    }

    public async Task<Result<CustomerDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CustomerDto>(Permissions.MasterData.PartnersView) is { } authError)
            return authError;

        var dto = await db.Customers.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CustomerDto(
                c.Id, c.Code, c.NameAr, c.NameEn, c.Phone, c.Email,
                c.AreaId, c.Area.NameAr, c.Area.NameEn,
                c.Area.CityId, c.Area.City.NameAr, c.Area.City.NameEn,
                c.Area.City.CountryId, c.Area.City.Country.NameAr, c.Area.City.Country.NameEn,
                c.DetailedAddress, c.CreditLimit, c.HasUnlimitedCredit,
                c.SalesRepresentativeId,
                c.SalesRepresentative != null ? c.SalesRepresentative.Code : null,
                c.SalesRepresentative != null ? c.SalesRepresentative.NameAr : null,
                c.SalesRepresentative != null ? c.SalesRepresentative.NameEn : null,
                c.IsActive, c.CreatedAtUtc, c.RowVersion))
            .FirstOrDefaultAsync(cancellationToken);

        return dto is null
            ? Result<CustomerDto>.Failure("Customer.NotFound", "Customer not found.", ErrorType.NotFound)
            : Result<CustomerDto>.Success(dto);
    }

    public Task<Result<CustomerDto>> CreateAsync(CreateCustomerRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CustomerDto>(Permissions.MasterData.PartnersCreate) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim();
            if (await db.Customers.AnyAsync(c => c.Code == code, cancellationToken))
                return Result<CustomerDto>.Failure("Customer.DuplicateCode", $"Customer code '{code}' already exists.", ErrorType.Conflict);

            if (!await db.Areas.AnyAsync(a => a.Id == request.AreaId, cancellationToken))
                return Result<CustomerDto>.Failure("Area.NotFound", "Selected area does not exist.", ErrorType.NotFound);

            var rep = await db.SalesRepresentatives.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.SalesRepresentativeId, cancellationToken);
            if (rep is null)
                return Result<CustomerDto>.Failure("SalesRepresentative.NotFound", "Selected sales representative does not exist.", ErrorType.NotFound);
            if (!rep.IsActive)
                return Result<CustomerDto>.Failure("SalesRepresentative.Inactive", "Cannot assign an inactive sales representative.", ErrorType.BusinessRule);

            var entity = new Customer
            {
                Code = code,
                NameAr = request.NameAr.Trim(),
                NameEn = request.NameEn.Trim(),
                Phone = request.Phone?.Trim(),
                Email = request.Email?.Trim(),
                AreaId = request.AreaId,
                DetailedAddress = request.DetailedAddress?.Trim(),
                HasUnlimitedCredit = request.HasUnlimitedCredit,
                CreditLimit = request.HasUnlimitedCredit ? 0m : request.CreditLimit,
                SalesRepresentativeId = request.SalesRepresentativeId,
                IsActive = request.IsActive
            };

            db.Customers.Add(entity);

            var assignment = new CustomerSalesRepresentativeAssignment
            {
                Customer = entity,
                SalesRepresentativeId = request.SalesRepresentativeId,
                AssignedAtUtc = dateTime.UtcNow,
                AssignedBy = currentUser.Username ?? "System",
                IsCurrent = true,
                Notes = "Initial assignment on customer creation"
            };
            db.CustomerSalesRepresentativeAssignments.Add(assignment);

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Create", nameof(Customer), entity.Id.ToString(), null,
                new { entity.Code, entity.NameEn, entity.AreaId, entity.SalesRepresentativeId, entity.HasUnlimitedCredit, entity.CreditLimit }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public Task<Result<CustomerDto>> UpdateAsync(int id, UpdateCustomerRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<CustomerDto>(Permissions.MasterData.PartnersUpdate) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
            if (entity is null)
                return Result<CustomerDto>.Failure("Customer.NotFound", "Customer not found.", ErrorType.NotFound);

            var code = request.Code.Trim();
            if (await db.Customers.AnyAsync(c => c.Id != id && c.Code == code, cancellationToken))
                return Result<CustomerDto>.Failure("Customer.DuplicateCode", $"Customer code '{code}' already exists.", ErrorType.Conflict);

            if (!await db.Areas.AnyAsync(a => a.Id == request.AreaId, cancellationToken))
                return Result<CustomerDto>.Failure("Area.NotFound", "Selected area does not exist.", ErrorType.NotFound);

            var rep = await db.SalesRepresentatives.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == request.SalesRepresentativeId, cancellationToken);
            if (rep is null)
                return Result<CustomerDto>.Failure("SalesRepresentative.NotFound", "Selected sales representative does not exist.", ErrorType.NotFound);
            if (!rep.IsActive)
                return Result<CustomerDto>.Failure("SalesRepresentative.Inactive", "Cannot assign an inactive sales representative.", ErrorType.BusinessRule);

            var oldValues = new { entity.Code, entity.NameEn, entity.AreaId, entity.SalesRepresentativeId, entity.HasUnlimitedCredit, entity.CreditLimit, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);

            bool repChanged = entity.SalesRepresentativeId != request.SalesRepresentativeId;

            entity.Code = code;
            entity.NameAr = request.NameAr.Trim();
            entity.NameEn = request.NameEn.Trim();
            entity.Phone = request.Phone?.Trim();
            entity.Email = request.Email?.Trim();
            entity.AreaId = request.AreaId;
            entity.DetailedAddress = request.DetailedAddress?.Trim();
            entity.HasUnlimitedCredit = request.HasUnlimitedCredit;
            entity.CreditLimit = request.HasUnlimitedCredit ? 0m : request.CreditLimit;
            entity.IsActive = request.IsActive;

            if (repChanged)
            {
                var currentAssignments = await db.CustomerSalesRepresentativeAssignments
                    .Where(a => a.CustomerId == id && a.IsCurrent)
                    .ToListAsync(cancellationToken);

                foreach (var cur in currentAssignments)
                {
                    cur.IsCurrent = false;
                    cur.EndedAtUtc = dateTime.UtcNow;
                    cur.EndedBy = currentUser.Username ?? "System";
                }

                entity.SalesRepresentativeId = request.SalesRepresentativeId;

                var newAssignment = new CustomerSalesRepresentativeAssignment
                {
                    CustomerId = entity.Id,
                    SalesRepresentativeId = request.SalesRepresentativeId,
                    AssignedAtUtc = dateTime.UtcNow,
                    AssignedBy = currentUser.Username ?? "System",
                    IsCurrent = true,
                    Notes = "Reassigned via customer update"
                };
                db.CustomerSalesRepresentativeAssignments.Add(newAssignment);
            }

            await db.SaveChangesAsync(cancellationToken);
            await auditLogger.LogAsync("Update", nameof(Customer), entity.Id.ToString(), oldValues,
                new { entity.Code, entity.NameEn, entity.AreaId, entity.SalesRepresentativeId, entity.HasUnlimitedCredit, entity.CreditLimit, entity.IsActive }, cancellationToken);

            return await GetByIdAsync(entity.Id, cancellationToken);
        }, cancellationToken);
    }

    public async Task<Result<IReadOnlyList<CustomerSalesRepresentativeAssignmentDto>>> GetAssignmentHistoryAsync(int customerId, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<CustomerSalesRepresentativeAssignmentDto>>(Permissions.MasterData.PartnersView) is { } authError)
            return authError;

        if (!await db.Customers.AnyAsync(c => c.Id == customerId, cancellationToken))
            return Result<IReadOnlyList<CustomerSalesRepresentativeAssignmentDto>>.Failure("Customer.NotFound", "Customer not found.", ErrorType.NotFound);

        var list = await db.CustomerSalesRepresentativeAssignments.AsNoTracking()
            .Where(a => a.CustomerId == customerId)
            .OrderByDescending(a => a.AssignedAtUtc)
            .Select(a => new CustomerSalesRepresentativeAssignmentDto(
                a.Id,
                a.CustomerId,
                a.SalesRepresentativeId,
                a.SalesRepresentative.Code,
                a.SalesRepresentative.NameAr,
                a.SalesRepresentative.NameEn,
                a.AssignedAtUtc,
                a.AssignedBy,
                a.EndedAtUtc,
                a.EndedBy,
                a.IsCurrent,
                a.Notes))
            .ToListAsync(cancellationToken);

        return Result<IReadOnlyList<CustomerSalesRepresentativeAssignmentDto>>.Success(list);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission(Permissions.MasterData.PartnersDelete) is { } authError)
            return authError;

        var entity = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (entity is null)
            return Result.Failure("Customer.NotFound", "Customer not found.", ErrorType.NotFound);

        if (await usageGuard.CustomerHasTransactionsAsync(id, cancellationToken))
            return Result.Failure("Customer.HasTransactions", "Cannot delete a customer with transactions. Deactivate instead.", ErrorType.BusinessRule);

        db.Customers.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await auditLogger.LogAsync("Delete", nameof(Customer), id.ToString(), new { entity.Code, entity.NameEn }, null, cancellationToken);

        return Result.Success();
    }

    public async Task<Result<ExportFileResponse>> ExportExcelAsync(CustomerFilterRequest request, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = new List<ExportColumn<CustomerDto>>
        {
            new("Code", x => x.Code),
            new("Name (AR)", x => x.NameAr),
            new("Name (EN)", x => x.NameEn),
            new("Sales Rep", x => x.SalesRepresentativeNameEn ?? "-"),
            new("Phone", x => x.Phone ?? "-"),
            new("Area", x => $"{x.CountryNameEn} / {x.CityNameEn} / {x.AreaNameEn}"),
            new("Credit Limit", x => x.HasUnlimitedCredit ? "Unlimited" : x.CreditLimit),
            new("Active", x => x.IsActive ? "Yes" : "No")
        };

        return Result<ExportFileResponse>.Success(excelExport.Export("Customers", "customers", rows, columns));
    }

    public async Task<Result<ExportFileResponse>> ExportPdfAsync(CustomerFilterRequest request, bool isRtl, CancellationToken cancellationToken = default)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.MasterData.Export) is { } authError)
            return authError;

        var rows = await BuildExportRowsAsync(request, cancellationToken);
        var columns = isRtl
            ? new List<ExportColumn<CustomerDto>>
            {
                new("الكود", x => x.Code),
                new("الاسم", x => x.NameAr),
                new("مندوب المبيعات", x => x.SalesRepresentativeNameAr ?? "-"),
                new("الهاتف", x => x.Phone ?? "-"),
                new("المنطقة", x => $"{x.CityNameAr} - {x.AreaNameAr}"),
                new("حد الائتمان", x => x.HasUnlimitedCredit ? "غير محدود" : x.CreditLimit.ToString("N2")),
                new("الحالة", x => x.IsActive ? "نشط" : "غير نشط")
            }
            : new List<ExportColumn<CustomerDto>>
            {
                new("Code", x => x.Code),
                new("Name", x => x.NameEn),
                new("Sales Rep", x => x.SalesRepresentativeNameEn ?? "-"),
                new("Phone", x => x.Phone ?? "-"),
                new("Area", x => $"{x.CityNameEn} - {x.AreaNameEn}"),
                new("Credit Limit", x => x.HasUnlimitedCredit ? "Unlimited" : x.CreditLimit.ToString("N2")),
                new("Status", x => x.IsActive ? "Active" : "Inactive")
            };

        return Result<ExportFileResponse>.Success(
            pdfExport.ExportTable(isRtl ? "قائمة العملاء" : "Customers Report", "customers", isRtl, rows, columns));
    }

    private Task<List<CustomerDto>> BuildExportRowsAsync(CustomerFilterRequest request, CancellationToken cancellationToken) =>
        BuildFilteredQuery(request)
            .Take(5000)
            .Select(c => new CustomerDto(
                c.Id, c.Code, c.NameAr, c.NameEn, c.Phone, c.Email,
                c.AreaId, c.Area.NameAr, c.Area.NameEn,
                c.Area.CityId, c.Area.City.NameAr, c.Area.City.NameEn,
                c.Area.City.CountryId, c.Area.City.Country.NameAr, c.Area.City.Country.NameEn,
                c.DetailedAddress, c.CreditLimit, c.HasUnlimitedCredit,
                c.SalesRepresentativeId,
                c.SalesRepresentative != null ? c.SalesRepresentative.Code : null,
                c.SalesRepresentative != null ? c.SalesRepresentative.NameAr : null,
                c.SalesRepresentative != null ? c.SalesRepresentative.NameEn : null,
                c.IsActive, c.CreatedAtUtc, c.RowVersion))
            .ToListAsync(cancellationToken);
}
