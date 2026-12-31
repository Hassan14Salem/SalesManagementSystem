using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Domain.Entities.Financial;

namespace SalesSystem.Application.Modules.Financial;

public interface IFinancialAccountService
{
    Task<Result<CashTreasuryDto>> GetCashTreasuryAsync(CancellationToken ct = default);
    Task<Result<CashTreasuryDto>> UpdateCashTreasuryAsync(UpdateCashTreasuryRequest request, CancellationToken ct = default);

    Task<Result<PagedResult<BankAccountDto>>> GetBankAccountsPagedAsync(BankAccountFilterRequest request, CancellationToken ct = default);
    Task<Result<BankAccountDto>> GetBankAccountByIdAsync(int id, CancellationToken ct = default);
    Task<Result<BankAccountDto>> CreateBankAccountAsync(CreateBankAccountRequest request, CancellationToken ct = default);
    Task<Result<BankAccountDto>> UpdateBankAccountAsync(int id, UpdateBankAccountRequest request, CancellationToken ct = default);
    Task<Result> DeleteBankAccountAsync(int id, CancellationToken ct = default);
}

public sealed class FinancialAccountService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IMasterDataUsageGuard usageGuard,
    IValidator<UpdateCashTreasuryRequest> updateTreasuryValidator,
    IValidator<CreateBankAccountRequest> createBankValidator,
    IValidator<UpdateBankAccountRequest> updateBankValidator,
    IValidator<BankAccountFilterRequest> bankFilterValidator) : IFinancialAccountService
{
    public async Task<Result<CashTreasuryDto>> GetCashTreasuryAsync(CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CashTreasuryDto>(Permissions.Treasury.View) is { } authError)
            return authError;

        var existing = await db.CashTreasuries
            .AsNoTracking()
            .Select(t => new CashTreasuryDto(
                t.Id, t.Code, t.NameAr, t.NameEn, t.CurrentBalance, t.CreatedAtUtc, t.UpdatedAtUtc, t.RowVersion))
            .FirstOrDefaultAsync(ct);

        if (existing is not null)
            return Result<CashTreasuryDto>.Success(existing);

        var created = CashTreasury.CreateDefault();
        db.CashTreasuries.Add(created);
        await db.SaveChangesAsync(ct);

        return Result<CashTreasuryDto>.Success(new CashTreasuryDto(
            created.Id, created.Code, created.NameAr, created.NameEn, created.CurrentBalance,
            created.CreatedAtUtc, created.UpdatedAtUtc, created.RowVersion));
    }

    public Task<Result<CashTreasuryDto>> UpdateCashTreasuryAsync(UpdateCashTreasuryRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<CashTreasuryDto>(Permissions.Treasury.Update) is { } authError)
            return Task.FromResult(authError);

        return updateTreasuryValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var treasury = await db.CashTreasuries.FirstOrDefaultAsync(ct);
            if (treasury is null)
            {
                treasury = CashTreasury.CreateDefault();
                db.CashTreasuries.Add(treasury);
                await db.SaveChangesAsync(ct);
            }

            db.SetOriginalRowVersion(treasury, request.RowVersion);
            var oldState = new { treasury.NameAr, treasury.NameEn };
            treasury.NameAr = request.NameAr.Trim();
            treasury.NameEn = request.NameEn.Trim();

            await db.SaveChangesAsync(ct);
            await auditLogger.LogAsync("Update", nameof(CashTreasury), treasury.Id.ToString(), oldState, new { treasury.NameAr, treasury.NameEn }, ct);

            return Result<CashTreasuryDto>.Success(new CashTreasuryDto(
                treasury.Id, treasury.Code, treasury.NameAr, treasury.NameEn, treasury.CurrentBalance,
                treasury.CreatedAtUtc, treasury.UpdatedAtUtc, treasury.RowVersion));
        }, ct);
    }

    public Task<Result<PagedResult<BankAccountDto>>> GetBankAccountsPagedAsync(BankAccountFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<BankAccountDto>>(Permissions.Treasury.View) is { } authError)
            return Task.FromResult(authError);

        return bankFilterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = db.BankAccounts.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var term = request.Search.Trim();
                query = query.Where(b =>
                    b.Code.Contains(term) ||
                    b.BankNameAr.Contains(term) ||
                    b.BankNameEn.Contains(term) ||
                    b.AccountNumber.Contains(term));
            }

            if (request.IsActive.HasValue)
                query = query.Where(b => b.IsActive == request.IsActive.Value);

            var desc = request.SortDescending;
            query = (request.SortBy ?? string.Empty).ToLowerInvariant() switch
            {
                "code" => desc ? query.OrderByDescending(b => b.Code).ThenByDescending(b => b.Id) : query.OrderBy(b => b.Code).ThenBy(b => b.Id),
                "name" => desc ? query.OrderByDescending(b => b.BankNameEn).ThenByDescending(b => b.Id) : query.OrderBy(b => b.BankNameEn).ThenBy(b => b.Id),
                "balance" => desc ? query.OrderByDescending(b => b.CurrentBalance).ThenByDescending(b => b.Id) : query.OrderBy(b => b.CurrentBalance).ThenBy(b => b.Id),
                _ => query.OrderBy(b => b.BankNameEn).ThenBy(b => b.Id)
            };

            var page = await query.Select(b => new BankAccountDto(
                b.Id, b.Code, b.BankNameAr, b.BankNameEn, b.AccountNumber, b.Iban, b.BranchName, b.CurrentBalance, b.IsActive, b.CreatedAtUtc, b.RowVersion))
                .ToPagedResultAsync(request, ct);

            return Result<PagedResult<BankAccountDto>>.Success(page);
        }, ct);
    }

    public async Task<Result<BankAccountDto>> GetBankAccountByIdAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<BankAccountDto>(Permissions.Treasury.View) is { } authError)
            return authError;

        var dto = await db.BankAccounts
            .AsNoTracking()
            .Where(b => b.Id == id)
            .Select(b => new BankAccountDto(
                b.Id, b.Code, b.BankNameAr, b.BankNameEn, b.AccountNumber, b.Iban, b.BranchName, b.CurrentBalance, b.IsActive, b.CreatedAtUtc, b.RowVersion))
            .FirstOrDefaultAsync(ct);

        return dto is null
            ? Result<BankAccountDto>.Failure("Financial.BankAccountNotFound", "Bank account not found.", ErrorType.NotFound)
            : Result<BankAccountDto>.Success(dto);
    }

    public Task<Result<BankAccountDto>> CreateBankAccountAsync(CreateBankAccountRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<BankAccountDto>(Permissions.Treasury.Create) is { } authError)
            return Task.FromResult(authError);

        return createBankValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var code = request.Code.Trim().ToUpperInvariant();
            var accNum = request.AccountNumber.Trim();

            var duplicate = await db.BankAccounts.AnyAsync(b => b.Code == code || b.AccountNumber == accNum, ct);
            if (duplicate)
            {
                return Result<BankAccountDto>.Failure(
                    "Financial.DuplicateBankAccount",
                    $"A bank account with code '{code}' or account number '{accNum}' already exists.",
                    ErrorType.Conflict);
            }

            var entity = new BankAccount
            {
                Code = code,
                BankNameAr = request.BankNameAr.Trim(),
                BankNameEn = request.BankNameEn.Trim(),
                AccountNumber = accNum,
                Iban = string.IsNullOrWhiteSpace(request.Iban) ? null : request.Iban.Trim().ToUpperInvariant(),
                BranchName = string.IsNullOrWhiteSpace(request.BranchName) ? null : request.BranchName.Trim(),
                CurrentBalance = 0m,
                IsActive = request.IsActive
            };

            db.BankAccounts.Add(entity);
            await db.SaveChangesAsync(ct);
            await auditLogger.LogAsync("Create", nameof(BankAccount), entity.Id.ToString(), null, new { entity.Code, entity.BankNameEn, entity.AccountNumber }, ct);

            return await GetBankAccountByIdAsync(entity.Id, ct);
        }, ct);
    }

    public Task<Result<BankAccountDto>> UpdateBankAccountAsync(int id, UpdateBankAccountRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<BankAccountDto>(Permissions.Treasury.Update) is { } authError)
            return Task.FromResult(authError);

        return updateBankValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var entity = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == id, ct);
            if (entity is null)
                return Result<BankAccountDto>.Failure("Financial.BankAccountNotFound", "Bank account not found.", ErrorType.NotFound);

            var code = request.Code.Trim().ToUpperInvariant();
            var accNum = request.AccountNumber.Trim();

            var duplicate = await db.BankAccounts.AnyAsync(b => b.Id != id && (b.Code == code || b.AccountNumber == accNum), ct);
            if (duplicate)
            {
                return Result<BankAccountDto>.Failure(
                    "Financial.DuplicateBankAccount",
                    $"Another bank account with code '{code}' or account number '{accNum}' already exists.",
                    ErrorType.Conflict);
            }

            db.SetOriginalRowVersion(entity, request.RowVersion);
            var oldState = new { entity.Code, entity.BankNameEn, entity.AccountNumber, entity.IsActive };

            entity.Code = code;
            entity.BankNameAr = request.BankNameAr.Trim();
            entity.BankNameEn = request.BankNameEn.Trim();
            entity.AccountNumber = accNum;
            entity.Iban = string.IsNullOrWhiteSpace(request.Iban) ? null : request.Iban.Trim().ToUpperInvariant();
            entity.BranchName = string.IsNullOrWhiteSpace(request.BranchName) ? null : request.BranchName.Trim();
            entity.IsActive = request.IsActive;

            await db.SaveChangesAsync(ct);
            await auditLogger.LogAsync("Update", nameof(BankAccount), entity.Id.ToString(), oldState, new { entity.Code, entity.BankNameEn, entity.AccountNumber, entity.IsActive }, ct);

            return await GetBankAccountByIdAsync(entity.Id, ct);
        }, ct);
    }

    public async Task<Result> DeleteBankAccountAsync(int id, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission(Permissions.Treasury.Delete) is { } authError)
            return authError;

        var entity = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == id, ct);
        if (entity is null)
            return Result.Failure("Financial.BankAccountNotFound", "Bank account not found.", ErrorType.NotFound);

        if (await usageGuard.BankAccountHasTransactionsAsync(id, ct))
        {
            return Result.Failure(
                "Financial.BankAccountInUse",
                $"Bank account '{entity.BankNameEn}' has historical transactions and cannot be deleted. Deactivate it instead.",
                ErrorType.BusinessRule);
        }

        db.BankAccounts.Remove(entity);
        await db.SaveChangesAsync(ct);
        await auditLogger.LogAsync("Delete", nameof(BankAccount), id.ToString(), new { entity.Code, entity.BankNameEn }, null, ct);

        return Result.Success();
    }
}
