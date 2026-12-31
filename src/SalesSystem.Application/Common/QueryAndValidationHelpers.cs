using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Application.Common;

public static class PaginationExtensions
{
    public static (int PageNumber, int PageSize) Normalize(PagedRequest request)
    {
        var pageNumber = request.PageNumber < 1 ? PaginationDefaults.DefaultPageNumber : request.PageNumber;
        var pageSize = request.PageSize switch
        {
            < 1 => PaginationDefaults.DefaultPageSize,
            > PaginationDefaults.MaxPageSize => PaginationDefaults.MaxPageSize,
            _ => request.PageSize
        };

        return (pageNumber, pageSize);
    }

    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        var (pageNumber, pageSize) = Normalize(request);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = totalCount == 0
            ? []
            : await query
                .Skip((pageNumber - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

        return new PagedResult<T>(items, totalCount, pageNumber, pageSize);
    }
}

public static class ValidationExtensions
{
    public static IRuleBuilderOptions<T, decimal> MustBeIntegerQuantity<T>(this IRuleBuilder<T, decimal> ruleBuilder)
    {
        return ruleBuilder
            .GreaterThan(0m).WithMessage("Quantity must be greater than zero.")
            .Must(q => q == decimal.Truncate(q)).WithMessage("Quantity must be a whole number (integer). Fractional quantities are not permitted.");
    }

    public static IRuleBuilderOptions<T, decimal?> MustBeIntegerQuantity<T>(this IRuleBuilder<T, decimal?> ruleBuilder)
    {
        return ruleBuilder
            .Must(q => !q.HasValue || (q.Value > 0m && q.Value == decimal.Truncate(q.Value)))
            .WithMessage("Quantity must be a whole number (integer) greater than zero.");
    }

    public static async Task<Result<T>> ValidateAndExecuteAsync<TRequest, T>(
        this IValidator<TRequest> validator,
        TRequest request,
        Func<Task<Result<T>>> action,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            return Result<T>.Failure(
                "Validation.Failed",
                "One or more validation errors occurred.",
                ErrorType.Validation,
                errors);
        }

        return await action();
    }

    public static async Task<Result> ValidateAndExecuteAsync<TRequest>(
        this IValidator<TRequest> validator,
        TRequest request,
        Func<Task<Result>> action,
        CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            var errors = validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

            return Result.Failure(
                "Validation.Failed",
                "One or more validation errors occurred.",
                ErrorType.Validation,
                errors);
        }

        return await action();
    }
}

public static class AuthorizationExtensions
{
    public static Result<T>? CheckPermission<T>(this ICurrentUserService user, string permissionCode)
    {
        if (!user.IsAuthenticated)
        {
            return Result<T>.Failure("Auth.Unauthorized", "Authentication is required.", ErrorType.Unauthorized);
        }

        if (!user.IsAdmin && !user.HasPermission(permissionCode))
        {
            return Result<T>.Failure("Auth.Forbidden", $"Missing required permission '{permissionCode}'.", ErrorType.Forbidden);
        }

        return null;
    }

    public static Result? CheckPermission(this ICurrentUserService user, string permissionCode)
    {
        if (!user.IsAuthenticated)
        {
            return Result.Failure("Auth.Unauthorized", "Authentication is required.", ErrorType.Unauthorized);
        }

        if (!user.IsAdmin && !user.HasPermission(permissionCode))
        {
            return Result.Failure("Auth.Forbidden", $"Missing required permission '{permissionCode}'.", ErrorType.Forbidden);
        }

        return null;
    }

    public static Result<T> WarehouseForbidden<T>(this ICurrentUserService _, int warehouseId) =>
        Result<T>.Failure("Auth.WarehouseForbidden", $"Access to warehouse {warehouseId} is forbidden.", ErrorType.Forbidden);
}

public abstract class PagedRequestValidator<TRequest> : AbstractValidator<TRequest>
    where TRequest : PagedRequest
{
    protected PagedRequestValidator()
    {
        RuleFor(x => x.PageNumber)
            .GreaterThanOrEqualTo(1)
            .WithMessage("PageNumber must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, PaginationDefaults.MaxPageSize)
            .WithMessage($"PageSize must be between 1 and {PaginationDefaults.MaxPageSize}.");

        RuleFor(x => x.Search)
            .MaximumLength(150);
    }
}
