using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;

namespace SalesSystem.Application.Modules.Financial;

public sealed class CompensationReadService(
    IApplicationDbContext db,
    ICurrentUserService currentUser) : ICompensationReadService
{
    public async Task<Result<IReadOnlyList<SalesRepresentativeSalaryDto>>> GetRepresentativeSalariesAsync(
        RepresentativeCompensationFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<SalesRepresentativeSalaryDto>>(Permissions.Treasury.View) is { } authError)
            return authError;

        var query = db.SalesRepresentativeSalaries.AsNoTracking()
            .Include(s => s.SalesRepresentative)
            .AsQueryable();

        if (request.RepresentativeId.HasValue)
            query = query.Where(s => s.SalesRepresentativeId == request.RepresentativeId.Value);

        if (request.FromDate.HasValue)
            query = query.Where(s => !s.EffectiveToDate.HasValue || s.EffectiveToDate.Value >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(s => s.EffectiveFromDate <= request.ToDate.Value);

        var list = await query
            .OrderBy(s => s.SalesRepresentative.Code)
            .ThenByDescending(s => s.EffectiveFromDate)
            .Select(s => new SalesRepresentativeSalaryDto(
                s.Id,
                s.SalesRepresentativeId,
                s.SalesRepresentative.Code,
                s.SalesRepresentative.NameAr,
                s.SalesRepresentative.NameEn,
                s.MonthlyBaseSalary,
                s.EffectiveFromDate,
                s.EffectiveToDate,
                s.IsCurrent,
                s.Notes,
                s.CreatedAtUtc,
                null))
            .ToListAsync(ct);

        var voucherQuery = db.FinancialVouchers.AsNoTracking()
            .Include(v => v.SalesRepresentative)
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.ExpensePayment &&
                        v.ExpenseCategory == FinancialExpenseCategory.Salaries &&
                        v.SalesRepresentativeId.HasValue);

        if (request.RepresentativeId.HasValue)
            voucherQuery = voucherQuery.Where(v => v.SalesRepresentativeId == request.RepresentativeId.Value);

        if (request.FromDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate <= request.ToDate.Value);

        var voucherItems = await voucherQuery
            .OrderByDescending(v => v.VoucherDate)
            .ThenByDescending(v => v.Id)
            .Select(v => new SalesRepresentativeSalaryDto(
                -v.Id,
                v.SalesRepresentativeId!.Value,
                v.SalesRepresentative!.Code,
                v.SalesRepresentative.NameAr,
                v.SalesRepresentative.NameEn,
                v.Amount,
                v.VoucherDate,
                v.VoucherDate,
                true,
                string.IsNullOrWhiteSpace(v.Notes) ? v.Description : $"{v.Description} ({v.Notes})",
                v.CreatedAtUtc,
                v.VoucherNumber))
            .ToListAsync(ct);

        var combined = list.Concat(voucherItems)
            .OrderBy(s => s.SalesRepresentativeCode)
            .ThenByDescending(s => s.EffectiveFromDate)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToList();

        return Result<IReadOnlyList<SalesRepresentativeSalaryDto>>.Success(combined);
    }

    public async Task<Result<IReadOnlyList<EmployeeSalaryDto>>> GetEmployeeSalariesAsync(
        EmployeeCompensationFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<EmployeeSalaryDto>>(Permissions.Treasury.View) is { } authError)
            return authError;

        var query = db.EmployeeSalaries.AsNoTracking()
            .Include(s => s.Employee)
            .AsQueryable();

        if (request.EmployeeId.HasValue)
            query = query.Where(s => s.EmployeeId == request.EmployeeId.Value);

        if (request.FromDate.HasValue)
            query = query.Where(s => !s.EffectiveToDate.HasValue || s.EffectiveToDate.Value >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(s => s.EffectiveFromDate <= request.ToDate.Value);

        var list = await query
            .OrderBy(s => s.Employee.Code)
            .ThenByDescending(s => s.EffectiveFromDate)
            .Select(s => new EmployeeSalaryDto(
                s.Id,
                s.EmployeeId,
                s.Employee.Code,
                s.Employee.NameAr,
                s.Employee.NameEn,
                s.Employee.Department,
                s.Employee.JobTitle,
                s.MonthlyBaseSalary,
                s.EffectiveFromDate,
                s.EffectiveToDate,
                s.IsCurrent,
                s.Notes,
                s.CreatedAtUtc,
                null))
            .ToListAsync(ct);

        var voucherQuery = db.FinancialVouchers.AsNoTracking()
            .Include(v => v.Employee)
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.ExpensePayment &&
                        v.ExpenseCategory == FinancialExpenseCategory.Salaries &&
                        v.EmployeeId.HasValue);

        if (request.EmployeeId.HasValue)
            voucherQuery = voucherQuery.Where(v => v.EmployeeId == request.EmployeeId.Value);

        if (request.FromDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate <= request.ToDate.Value);

        var voucherItems = await voucherQuery
            .OrderByDescending(v => v.VoucherDate)
            .ThenByDescending(v => v.Id)
            .Select(v => new EmployeeSalaryDto(
                -v.Id,
                v.EmployeeId!.Value,
                v.Employee!.Code,
                v.Employee.NameAr,
                v.Employee.NameEn,
                v.Employee.Department,
                v.Employee.JobTitle,
                v.Amount,
                v.VoucherDate,
                v.VoucherDate,
                true,
                string.IsNullOrWhiteSpace(v.Notes) ? v.Description : $"{v.Description} ({v.Notes})",
                v.CreatedAtUtc,
                v.VoucherNumber))
            .ToListAsync(ct);

        var combined = list.Concat(voucherItems)
            .OrderBy(s => s.EmployeeCode)
            .ThenByDescending(s => s.EffectiveFromDate)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToList();

        return Result<IReadOnlyList<EmployeeSalaryDto>>.Success(combined);
    }

    public async Task<Result<IReadOnlyList<SalesRepresentativeIncentiveDto>>> GetRepresentativeIncentivesAsync(
        RepresentativeCompensationFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<SalesRepresentativeIncentiveDto>>(Permissions.Treasury.View) is { } authError)
            return authError;

        var query = db.SalesRepresentativeIncentives.AsNoTracking()
            .Include(i => i.SalesRepresentative)
            .AsQueryable();

        if (request.RepresentativeId.HasValue)
            query = query.Where(i => i.SalesRepresentativeId == request.RepresentativeId.Value);

        if (request.Year.HasValue)
            query = query.Where(i => i.Year == request.Year.Value);

        if (request.FromDate.HasValue)
            query = query.Where(i => i.TransactionDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(i => i.TransactionDate <= request.ToDate.Value);

        var list = await query
            .OrderByDescending(i => i.TransactionDate)
            .Select(i => new SalesRepresentativeIncentiveDto(
                i.Id,
                i.SalesRepresentativeId,
                i.SalesRepresentative.Code,
                i.SalesRepresentative.NameAr,
                i.SalesRepresentative.NameEn,
                i.Year,
                i.Month,
                i.TransactionDate,
                i.Amount,
                i.Description,
                i.Status,
                i.CreatedAtUtc,
                null))
            .ToListAsync(ct);

        var voucherQuery = db.FinancialVouchers.AsNoTracking()
            .Include(v => v.SalesRepresentative)
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.ExpensePayment &&
                        v.ExpenseCategory == FinancialExpenseCategory.Incentives &&
                        v.SalesRepresentativeId.HasValue);

        if (request.RepresentativeId.HasValue)
            voucherQuery = voucherQuery.Where(v => v.SalesRepresentativeId == request.RepresentativeId.Value);

        if (request.Year.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate.Year == request.Year.Value);

        if (request.FromDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate <= request.ToDate.Value);

        var voucherItems = await voucherQuery
            .OrderByDescending(v => v.VoucherDate)
            .ThenByDescending(v => v.Id)
            .Select(v => new SalesRepresentativeIncentiveDto(
                -v.Id,
                v.SalesRepresentativeId!.Value,
                v.SalesRepresentative!.Code,
                v.SalesRepresentative.NameAr,
                v.SalesRepresentative.NameEn,
                v.VoucherDate.Year,
                v.VoucherDate.Month,
                v.VoucherDate,
                v.Amount,
                v.Description,
                "Approved",
                v.CreatedAtUtc,
                v.VoucherNumber))
            .ToListAsync(ct);

        var combined = list.Concat(voucherItems)
            .OrderByDescending(i => i.TransactionDate)
            .ThenByDescending(i => i.CreatedAtUtc)
            .ToList();

        return Result<IReadOnlyList<SalesRepresentativeIncentiveDto>>.Success(combined);
    }

    public async Task<Result<IReadOnlyList<EmployeeIncentiveDto>>> GetEmployeeIncentivesAsync(
        EmployeeCompensationFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<IReadOnlyList<EmployeeIncentiveDto>>(Permissions.Treasury.View) is { } authError)
            return authError;

        var query = db.EmployeeIncentives.AsNoTracking()
            .Include(i => i.Employee)
            .AsQueryable();

        if (request.EmployeeId.HasValue)
            query = query.Where(i => i.EmployeeId == request.EmployeeId.Value);

        if (request.Year.HasValue)
            query = query.Where(i => i.Year == request.Year.Value);

        if (request.FromDate.HasValue)
            query = query.Where(i => i.TransactionDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            query = query.Where(i => i.TransactionDate <= request.ToDate.Value);

        var list = await query
            .OrderByDescending(i => i.TransactionDate)
            .Select(i => new EmployeeIncentiveDto(
                i.Id,
                i.EmployeeId,
                i.Employee.Code,
                i.Employee.NameAr,
                i.Employee.NameEn,
                i.Employee.Department,
                i.Employee.JobTitle,
                i.Year,
                i.Month,
                i.TransactionDate,
                i.Amount,
                i.Description,
                i.Status,
                i.CreatedAtUtc,
                null))
            .ToListAsync(ct);

        var voucherQuery = db.FinancialVouchers.AsNoTracking()
            .Include(v => v.Employee)
            .Where(v => v.Status == DocumentStatus.Approved &&
                        v.VoucherType == FinancialVoucherType.ExpensePayment &&
                        v.ExpenseCategory == FinancialExpenseCategory.Incentives &&
                        v.EmployeeId.HasValue);

        if (request.EmployeeId.HasValue)
            voucherQuery = voucherQuery.Where(v => v.EmployeeId == request.EmployeeId.Value);

        if (request.Year.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate.Year == request.Year.Value);

        if (request.FromDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate >= request.FromDate.Value);

        if (request.ToDate.HasValue)
            voucherQuery = voucherQuery.Where(v => v.VoucherDate <= request.ToDate.Value);

        var voucherItems = await voucherQuery
            .OrderByDescending(v => v.VoucherDate)
            .ThenByDescending(v => v.Id)
            .Select(v => new EmployeeIncentiveDto(
                -v.Id,
                v.EmployeeId!.Value,
                v.Employee!.Code,
                v.Employee.NameAr,
                v.Employee.NameEn,
                v.Employee.Department,
                v.Employee.JobTitle,
                v.VoucherDate.Year,
                v.VoucherDate.Month,
                v.VoucherDate,
                v.Amount,
                v.Description,
                "Approved",
                v.CreatedAtUtc,
                v.VoucherNumber))
            .ToListAsync(ct);

        var combined = list.Concat(voucherItems)
            .OrderByDescending(i => i.TransactionDate)
            .ThenByDescending(i => i.CreatedAtUtc)
            .ToList();

        return Result<IReadOnlyList<EmployeeIncentiveDto>>.Success(combined);
    }
}
