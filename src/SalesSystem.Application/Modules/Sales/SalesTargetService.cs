using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Application.Modules.Sales;

public sealed class SalesTargetService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime) : ISalesTargetService
{
    public async Task<Result<IReadOnlyList<SalesRepresentativeTargetDto>>> GetTargetsAsync(SalesTargetFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<SalesRepresentativeTargetDto>>(Permissions.Sales.View) is { } authError)
            return authError;

        var query = db.SalesRepresentativeTargets.AsNoTracking()
            .Include(t => t.SalesRepresentative)
            .AsQueryable();

        if (request.SalesRepresentativeId.HasValue)
            query = query.Where(t => t.SalesRepresentativeId == request.SalesRepresentativeId.Value);

        if (request.FinancialYear.HasValue)
            query = query.Where(t => t.FinancialYear == request.FinancialYear.Value);

        if (!request.IncludeHistory)
            query = query.Where(t => t.IsCurrent);

        var entities = await query
            .OrderBy(t => t.FinancialYear)
            .ThenBy(t => t.SalesRepresentative.Code)
            .ThenByDescending(t => t.Version)
            .ToListAsync(ct);

        var list = entities.Select(MapToDto).ToList();

        return Result<IReadOnlyList<SalesRepresentativeTargetDto>>.Success(list);
    }

    public async Task<Result<SalesRepresentativeTargetDto>> GetTargetByRepAndYearAsync(int representativeId, int financialYear, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<SalesRepresentativeTargetDto>(Permissions.Sales.View) is { } authError)
            return authError;

        var target = await db.SalesRepresentativeTargets.AsNoTracking()
            .Include(t => t.SalesRepresentative)
            .Where(t => t.SalesRepresentativeId == representativeId && t.FinancialYear == financialYear && t.IsCurrent)
            .OrderByDescending(t => t.Version)
            .FirstOrDefaultAsync(ct);

        if (target is null)
            return Result<SalesRepresentativeTargetDto>.Failure("SalesTarget.NotFound", $"No active sales target found for representative {representativeId} in year {financialYear}.", ErrorType.NotFound);

        return Result<SalesRepresentativeTargetDto>.Success(MapToDto(target));
    }

    public async Task<Result<IReadOnlyList<SalesRepresentativeTargetDto>>> GetTargetHistoryAsync(int representativeId, int financialYear, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<SalesRepresentativeTargetDto>>(Permissions.Sales.View) is { } authError)
            return authError;

        var entities = await db.SalesRepresentativeTargets.AsNoTracking()
            .Include(t => t.SalesRepresentative)
            .Where(t => t.SalesRepresentativeId == representativeId && t.FinancialYear == financialYear)
            .OrderByDescending(t => t.Version)
            .ToListAsync(ct);

        var list = entities.Select(MapToDto).ToList();

        return Result<IReadOnlyList<SalesRepresentativeTargetDto>>.Success(list);
    }

    public async Task<Result<SalesRepresentativeTargetDto>> SetTargetAsync(SetSalesRepresentativeTargetRequest request, CancellationToken ct = default)
    {
        if (!currentUser.IsAuthenticated)
            return currentUser.CheckPermission<SalesRepresentativeTargetDto>(Permissions.Sales.Create)!;

        if (!currentUser.IsAdmin &&
            !currentUser.HasPermission(Permissions.Sales.Create) &&
            !currentUser.HasPermission(Permissions.Sales.Update))
        {
            return currentUser.CheckPermission<SalesRepresentativeTargetDto>(Permissions.Sales.Create)!;
        }

        if (request.SalesRepresentativeId <= 0)
            return Result<SalesRepresentativeTargetDto>.Failure("Validation.SalesRepresentativeId", "Sales representative ID is required.", ErrorType.Validation);

        if (request.FinancialYear < 2000 || request.FinancialYear > 2100)
            return Result<SalesRepresentativeTargetDto>.Failure("Validation.FinancialYear", "A valid financial year between 2000 and 2100 is required.", ErrorType.Validation);

        var months = new[]
        {
            request.Month1Amount, request.Month2Amount, request.Month3Amount, request.Month4Amount,
            request.Month5Amount, request.Month6Amount, request.Month7Amount, request.Month8Amount,
            request.Month9Amount, request.Month10Amount, request.Month11Amount, request.Month12Amount
        };

        if (months.Any(m => m < 0m))
            return Result<SalesRepresentativeTargetDto>.Failure("Validation.NegativeTarget", "Monthly target amounts cannot be negative.", ErrorType.Validation);

        var rep = await db.SalesRepresentatives.FirstOrDefaultAsync(r => r.Id == request.SalesRepresentativeId, ct);
        if (rep is null)
            return Result<SalesRepresentativeTargetDto>.Failure("SalesRepresentative.NotFound", $"Sales representative with ID {request.SalesRepresentativeId} does not exist.", ErrorType.NotFound);

        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        var existingCurrent = await db.SalesRepresentativeTargets
            .Where(t => t.SalesRepresentativeId == request.SalesRepresentativeId && t.FinancialYear == request.FinancialYear && t.IsCurrent)
            .OrderByDescending(t => t.Version)
            .FirstOrDefaultAsync(ct);

        var requiredPermission = existingCurrent is not null ? Permissions.Sales.Update : Permissions.Sales.Create;
        if (currentUser.CheckPermission<SalesRepresentativeTargetDto>(requiredPermission) is { } authError)
            return authError;

        int newVersion = 1;
        if (existingCurrent is not null)
        {
            existingCurrent.IsCurrent = false;
            existingCurrent.SupersededAtUtc = now;
            existingCurrent.SupersededBy = actor;
            newVersion = existingCurrent.Version + 1;
        }

        var annualTarget = months.Sum();

        var newTarget = new SalesRepresentativeTarget
        {
            SalesRepresentativeId = request.SalesRepresentativeId,
            SalesRepresentative = rep,
            FinancialYear = request.FinancialYear,
            Version = newVersion,
            IsCurrent = true,
            Month1Amount = decimal.Round(request.Month1Amount, 4),
            Month2Amount = decimal.Round(request.Month2Amount, 4),
            Month3Amount = decimal.Round(request.Month3Amount, 4),
            Month4Amount = decimal.Round(request.Month4Amount, 4),
            Month5Amount = decimal.Round(request.Month5Amount, 4),
            Month6Amount = decimal.Round(request.Month6Amount, 4),
            Month7Amount = decimal.Round(request.Month7Amount, 4),
            Month8Amount = decimal.Round(request.Month8Amount, 4),
            Month9Amount = decimal.Round(request.Month9Amount, 4),
            Month10Amount = decimal.Round(request.Month10Amount, 4),
            Month11Amount = decimal.Round(request.Month11Amount, 4),
            Month12Amount = decimal.Round(request.Month12Amount, 4),
            AnnualTargetAmount = decimal.Round(annualTarget, 4),
            Notes = request.Notes
        };

        db.SalesRepresentativeTargets.Add(newTarget);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<SalesRepresentativeTargetDto>.Failure(
                "SalesTarget.Conflict",
                "Sales target was modified concurrently. Please reload and try again.",
                ErrorType.Conflict);
        }
        catch (DbUpdateException)
        {
            return Result<SalesRepresentativeTargetDto>.Failure(
                "SalesTarget.Conflict",
                "A concurrent change conflicted with this sales target update. Please reload and try again.",
                ErrorType.Conflict);
        }

        return Result<SalesRepresentativeTargetDto>.Success(MapToDto(newTarget));
    }

    private static SalesRepresentativeTargetDto MapToDto(SalesRepresentativeTarget t) =>
        new(
            t.Id,
            t.SalesRepresentativeId,
            t.SalesRepresentative?.Code ?? string.Empty,
            t.SalesRepresentative?.NameAr ?? string.Empty,
            t.SalesRepresentative?.NameEn ?? string.Empty,
            t.FinancialYear,
            t.Version,
            t.IsCurrent,
            t.Month1Amount,
            t.Month2Amount,
            t.Month3Amount,
            t.Month4Amount,
            t.Month5Amount,
            t.Month6Amount,
            t.Month7Amount,
            t.Month8Amount,
            t.Month9Amount,
            t.Month10Amount,
            t.Month11Amount,
            t.Month12Amount,
            t.AnnualTargetAmount,
            t.Notes,
            t.CreatedAtUtc,
            t.CreatedBy ?? string.Empty,
            t.SupersededAtUtc,
            t.SupersededBy);
}
