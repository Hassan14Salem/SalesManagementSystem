using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Domain.Entities.Expenses;

namespace SalesSystem.Application.Modules.Expenses;

public interface IExpenseCategoryService
{
    Task<Result<PagedResult<ExpenseCategoryDto>>> GetPagedAsync(ExpenseCategoryFilterRequest request, CancellationToken ct = default);
    Task<Result<ExpenseCategoryDto>> GetByIdAsync(int id, CancellationToken ct = default);
    Task<Result<ExpenseCategoryDto>> CreateAsync(CreateExpenseCategoryRequest request, CancellationToken ct = default);
    Task<Result<ExpenseCategoryDto>> UpdateAsync(int id, UpdateExpenseCategoryRequest request, CancellationToken ct = default);
    Task<Result> DeleteAsync(int id, CancellationToken ct = default);
}

public sealed class ExpenseCategoryService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IMasterDataUsageGuard usageGuard,
    IAuditLogger auditLogger,
    IValidator<ExpenseCategoryFilterRequest> filterValidator,
    IValidator<CreateExpenseCategoryRequest> createValidator,
    IValidator<UpdateExpenseCategoryRequest> updateValidator) : IExpenseCategoryService
{
    public Task<Result<PagedResult<ExpenseCategoryDto>>> GetPagedAsync(ExpenseCategoryFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<ExpenseCategoryDto>>(Permissions.Expenses.View) is not null &&
            currentUser.CheckPermission<PagedResult<ExpenseCategoryDto>>(Permissions.Reports.View) is not null)
        {
            return Task.FromResult(Result<PagedResult<ExpenseCategoryDto>>.Failure("Auth.Forbidden", "Permission 'Expenses.View' is required.", ErrorType.Forbidden));
        }

        return filterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.ExpenseCategories.AsNoTracking();

            if (request.IsActive.HasValue)
                query = query.Where(c => c.IsActive == request.IsActive.Value);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(c => c.Code.Contains(term) || c.NameAr.Contains(term) || c.NameEn.Contains(term));
            }

            query = (request.SortBy?.ToLowerInvariant(), request.SortDescending) switch
            {
                ("code", false) => query.OrderBy(c => c.Code).ThenBy(c => c.Id),
                ("code", true) => query.OrderByDescending(c => c.Code).ThenByDescending(c => c.Id),
                ("namear", false) => query.OrderBy(c => c.NameAr).ThenBy(c => c.Id),
                ("namear", true) => query.OrderByDescending(c => c.NameAr).ThenByDescending(c => c.Id),
                _ => request.SortDescending
                    ? query.OrderByDescending(c => c.NameEn).ThenByDescending(c => c.Id)
                    : query.OrderBy(c => c.NameEn).ThenBy(c => c.Id)
            };

            var page = await query
                .Select(c => new ExpenseCategoryDto(c.Id, c.Code, c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
                .ToPagedResultAsync(request, ct);

            return Result<PagedResult<ExpenseCategoryDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<ExpenseCategoryDto>> GetByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseCategoryDto>(Permissions.Expenses.View) is { } authError)
            return authError;

        var dto = await db.ExpenseCategories.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new ExpenseCategoryDto(c.Id, c.Code, c.NameAr, c.NameEn, c.IsActive, c.CreatedAtUtc, c.RowVersion))
            .FirstOrDefaultAsync(ct);

        return dto is null
            ? Result<ExpenseCategoryDto>.Failure("ExpenseCategory.NotFound", "Expense category not found.", ErrorType.NotFound)
            : Result<ExpenseCategoryDto>.Success(dto);
    }

    public Task<Result<ExpenseCategoryDto>> CreateAsync(CreateExpenseCategoryRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseCategoryDto>(Permissions.Expenses.Create) is { } authError)
            return Task.FromResult(authError);

        return createValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim().ToUpperInvariant();
            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.ExpenseCategories.AnyAsync(c => c.Code == code || c.NameAr == nameAr || c.NameEn == nameEn, ct))
                return Result<ExpenseCategoryDto>.Failure("ExpenseCategory.Duplicate", "An expense category with the same code or name already exists.", ErrorType.Conflict);

            var entity = new ExpenseCategory
            {
                Code = code,
                NameAr = nameAr,
                NameEn = nameEn,
                IsActive = request.IsActive
            };

            db.ExpenseCategories.Add(entity);
            await db.SaveChangesAsync(ct);
            await auditLogger.LogAsync("Create", nameof(ExpenseCategory), entity.Id.ToString(), null, new { entity.Code, entity.NameAr, entity.NameEn }, ct);

            return Result<ExpenseCategoryDto>.Success(
                new ExpenseCategoryDto(entity.Id, entity.Code, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, ct);
    }

    public Task<Result<ExpenseCategoryDto>> UpdateAsync(int id, UpdateExpenseCategoryRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<ExpenseCategoryDto>(Permissions.Expenses.Update) is { } authError)
            return Task.FromResult(authError);

        return updateValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.ExpenseCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (entity is null)
                return Result<ExpenseCategoryDto>.Failure("ExpenseCategory.NotFound", "Expense category not found.", ErrorType.NotFound);

            var code = request.Code.Trim().ToUpperInvariant();
            var nameAr = request.NameAr.Trim();
            var nameEn = request.NameEn.Trim();

            if (await db.ExpenseCategories.AnyAsync(c => c.Id != id && (c.Code == code || c.NameAr == nameAr || c.NameEn == nameEn), ct))
                return Result<ExpenseCategoryDto>.Failure("ExpenseCategory.Duplicate", "Another expense category already uses this code or name.", ErrorType.Conflict);

            var old = new { entity.Code, entity.NameAr, entity.NameEn, entity.IsActive };
            db.SetOriginalRowVersion(entity, request.RowVersion);

            entity.Code = code;
            entity.NameAr = nameAr;
            entity.NameEn = nameEn;
            entity.IsActive = request.IsActive;

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Result<ExpenseCategoryDto>.Failure("Concurrency.Conflict", "Expense category was modified by another user. Reload and try again.", ErrorType.Conflict);
            }

            await auditLogger.LogAsync("Update", nameof(ExpenseCategory), entity.Id.ToString(), old, new { entity.Code, entity.NameAr, entity.NameEn, entity.IsActive }, ct);
            return Result<ExpenseCategoryDto>.Success(
                new ExpenseCategoryDto(entity.Id, entity.Code, entity.NameAr, entity.NameEn, entity.IsActive, entity.CreatedAtUtc, entity.RowVersion));
        }, ct);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Expenses.Delete) is { } authError)
            return authError;

        var entity = await db.ExpenseCategories.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entity is null)
            return Result.Failure("ExpenseCategory.NotFound", "Expense category not found.", ErrorType.NotFound);

        if (await usageGuard.ExpenseCategoryHasTransactionsAsync(id, ct))
        {
            return Result.Failure(
                "ExpenseCategory.InUse",
                $"Expense category '{entity.NameEn}' is linked to existing expenses and cannot be deleted. Deactivate it instead.",
                ErrorType.BusinessRule);
        }

        db.ExpenseCategories.Remove(entity);
        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("Delete", nameof(ExpenseCategory), id.ToString(), new { entity.Code, entity.NameEn }, null, ct);

        return Result.Success();
    }
}
