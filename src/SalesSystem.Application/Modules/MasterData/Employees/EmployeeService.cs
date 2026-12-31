using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Application.Modules.MasterData.Employees;

public interface IEmployeeService
{
    Task<Result<PagedResult<EmployeeDto>>> GetPagedAsync(EmployeeFilterRequest request, CancellationToken ct = default);
    Task<Result<EmployeeDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<EmployeeDto>> CreateAsync(CreateEmployeeRequest request, CancellationToken ct = default);
    Task<Result<EmployeeDto>> UpdateAsync(int id, UpdateEmployeeRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
}

public sealed class EmployeeService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IValidator<EmployeeFilterRequest> filterValidator,
    IValidator<CreateEmployeeRequest> createValidator,
    IValidator<UpdateEmployeeRequest> updateValidator) : IEmployeeService
{
    private IQueryable<Employee> BuildFilteredQuery(EmployeeFilterRequest request)
    {
        var query = db.Employees.AsNoTracking().Include(e => e.User).AsQueryable();

        if (request.IsActive.HasValue)
            query = query.Where(e => e.IsActive == request.IsActive.Value);

        if (!string.IsNullOrWhiteSpace(request.Department))
            query = query.Where(e => e.Department != null && e.Department.Contains(request.Department.Trim()));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(e =>
                e.Code.Contains(term) ||
                e.NameAr.Contains(term) ||
                e.NameEn.Contains(term) ||
                e.JobTitle.Contains(term) ||
                (e.Phone != null && e.Phone.Contains(term)) ||
                (e.NationalId != null && e.NationalId.Contains(term)));
        }

        return (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
        {
            ("code", false) => query.OrderBy(e => e.Code).ThenBy(e => e.Id),
            ("code", true) => query.OrderByDescending(e => e.Code).ThenByDescending(e => e.Id),
            ("namear", false) => query.OrderBy(e => e.NameAr).ThenBy(e => e.Id),
            ("namear", true) => query.OrderByDescending(e => e.NameAr).ThenByDescending(e => e.Id),
            ("nameen", false) => query.OrderBy(e => e.NameEn).ThenBy(e => e.Id),
            ("nameen", true) => query.OrderByDescending(e => e.NameEn).ThenByDescending(e => e.Id),
            ("jobtitle", false) => query.OrderBy(e => e.JobTitle).ThenBy(e => e.Id),
            ("jobtitle", true) => query.OrderByDescending(e => e.JobTitle).ThenByDescending(e => e.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(e => e.Id)
                : query.OrderBy(e => e.Id)
        };
    }

    private static EmployeeDto MapToDto(Employee e) =>
        new(
            e.Id,
            e.Code,
            e.NameAr,
            e.NameEn,
            e.JobTitle,
            e.Department,
            e.Phone,
            e.Email,
            e.NationalId,
            e.UserId,
            e.User?.Username,
            e.IsActive,
            e.CreatedAtUtc,
            e.RowVersion);

    public Task<Result<PagedResult<EmployeeDto>>> GetPagedAsync(EmployeeFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<EmployeeDto>>(Permissions.Employees.View) is { } authError)
            return Task.FromResult(authError);

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = BuildFilteredQuery(request);
            var totalCount = await query.CountAsync(ct);
            var items = await query
                .Skip((request.PageNumber - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(e => MapToDto(e))
                .ToListAsync(ct);

            return Result<PagedResult<EmployeeDto>>.Success(new PagedResult<EmployeeDto>(items, totalCount, request.PageNumber, request.PageSize));
        }, ct);
    }

    public async Task<Result<EmployeeDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<EmployeeDto>(Permissions.Employees.View) is { } authError)
            return authError;

        var entity = await db.Employees
            .AsNoTracking()
            .Include(e => e.User)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

        if (entity is null)
            return Result<EmployeeDto>.Failure("Employee.NotFound", "Employee not found.", ErrorType.NotFound);

        return Result<EmployeeDto>.Success(MapToDto(entity));
    }

    public Task<Result<EmployeeDto>> CreateAsync(CreateEmployeeRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<EmployeeDto>(Permissions.Employees.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim().ToUpperInvariant();
            if (await db.Employees.AnyAsync(e => e.Code == code, ct))
                return Result<EmployeeDto>.Failure("Employee.DuplicateCode", $"Employee with code '{code}' already exists.", ErrorType.Conflict);

            var entity = new Employee
            {
                Code = code,
                NameAr = request.NameAr.Trim(),
                NameEn = request.NameEn.Trim(),
                JobTitle = request.JobTitle.Trim(),
                Department = string.IsNullOrWhiteSpace(request.Department) ? null : request.Department.Trim(),
                Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
                Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim(),
                NationalId = string.IsNullOrWhiteSpace(request.NationalId) ? null : request.NationalId.Trim(),
                UserId = request.UserId,
                IsActive = request.IsActive
            };

            db.Employees.Add(entity);
            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Create", nameof(Employee), entity.Id.ToString(), null,
                new { entity.Code, entity.NameAr, entity.NameEn, entity.JobTitle }, ct);

            return await GetByIdAsync(entity.Id, ct);
        }, ct);
    }

    public Task<Result<EmployeeDto>> UpdateAsync(int id, UpdateEmployeeRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<EmployeeDto>(Permissions.Employees.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct);
            if (entity is null)
                return Result<EmployeeDto>.Failure("Employee.NotFound", "Employee not found.", ErrorType.NotFound);

            db.SetOriginalRowVersion(entity, request.RowVersion);
            var oldValues = new { entity.NameAr, entity.NameEn, entity.JobTitle, entity.IsActive };

            entity.NameAr = request.NameAr.Trim();
            entity.NameEn = request.NameEn.Trim();
            entity.JobTitle = request.JobTitle.Trim();
            entity.Department = string.IsNullOrWhiteSpace(request.Department) ? null : request.Department.Trim();
            entity.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
            entity.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
            entity.NationalId = string.IsNullOrWhiteSpace(request.NationalId) ? null : request.NationalId.Trim();
            entity.UserId = request.UserId;
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(ct);

            await auditLogger.LogAsync("Update", nameof(Employee), entity.Id.ToString(), oldValues,
                new { entity.NameAr, entity.NameEn, entity.JobTitle, entity.IsActive }, ct);

            return await GetByIdAsync(entity.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Employees.Delete) is { } authError)
            return authError;

        var entity = await db.Employees.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entity is null)
            return Result.Failure("Employee.NotFound", "Employee not found.", ErrorType.NotFound);

        var hasAssignments = await db.VehicleAssignments.AnyAsync(a => a.EmployeeId == id, ct);
        if (hasAssignments)
            return Result.Failure("Employee.HasVehicleAssignments", "Cannot delete an employee assigned to vehicles. Deactivate the employee instead.", ErrorType.BusinessRule);

        db.Employees.Remove(entity);
        await db.SaveChangesAsync(ct);

        await auditLogger.LogAsync("Delete", nameof(Employee), id.ToString(), new { entity.Code, entity.NameAr }, null, ct);

        return Result.Success();
    }
}
