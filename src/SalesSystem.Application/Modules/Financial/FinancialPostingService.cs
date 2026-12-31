using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Financial;

namespace SalesSystem.Application.Modules.Financial;

public sealed record FinancialMovementRequest(
    DateOnly TransactionDate,
    FinancialTransactionType TransactionType,
    FinancialTransactionDirection Direction,
    PaymentAccountType AccountType,
    int? BankAccountId,
    string? BankAccountNameFallback,
    PaymentMethod PaymentMethod,
    decimal Amount,
    string? RelatedPartyType,
    int? RelatedPartyId,
    string? RelatedPartyNameAr,
    string? RelatedPartyNameEn,
    string ReferenceType,
    int ReferenceId,
    string ReferenceNumber,
    bool IsReversal,
    string? Notes,
    int AccountLeg = 1,
    bool RequireRegisteredActiveBank = false);

public interface IFinancialPostingService
{
    Task<Result<FinancialTransaction>> PostAccountMovementAsync(FinancialMovementRequest request, CancellationToken ct = default);
    Task<Result<FinancialSummaryDto>> GetSummaryAsync(CancellationToken ct = default);
    Task<Result<PagedResult<FinancialTransactionDto>>> GetTransactionsAsync(FinancialTransactionFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportTransactionsExcelAsync(FinancialTransactionFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportTransactionsPdfAsync(FinancialTransactionFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<AccountStatementDto>> GetCustomerStatementAsync(AccountStatementFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomerStatementExcelAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportCustomerStatementPdfAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<AccountStatementDto>> GetSupplierStatementAsync(AccountStatementFilterRequest request, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportSupplierStatementExcelAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default);
    Task<Result<ExportFileResponse>> ExportSupplierStatementPdfAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default);
}

public sealed class FinancialPostingService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime,
    IExcelExportService excelExport,
    IPdfExportService pdfExport,
    IValidator<FinancialTransactionFilterRequest> txFilterValidator,
    IAccountStatementService accountStatementService) : IFinancialPostingService
{
    private const int MaxExportRows = 5000;

    public async Task<Result<FinancialTransaction>> PostAccountMovementAsync(FinancialMovementRequest request, CancellationToken ct = default)
    {
        if (request.Amount <= 0m)
            return Result<FinancialTransaction>.Failure("Financial.InvalidAmount", "Financial movement amount must be positive.", ErrorType.Validation);

        var duplicateExists = await db.FinancialTransactions.AnyAsync(t =>
            t.ReferenceType == request.ReferenceType &&
            t.ReferenceId == request.ReferenceId &&
            t.TransactionType == request.TransactionType &&
            t.AccountLeg == request.AccountLeg &&
            t.IsReversal == request.IsReversal, ct);

        if (duplicateExists)
        {
            return Result<FinancialTransaction>.Failure(
                "Financial.DuplicatePosting",
                $"Duplicate financial posting detected for {request.ReferenceType} #{request.ReferenceNumber} ({request.TransactionType}).",
                ErrorType.Conflict);
        }

        var roundedAmount = decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero);
        var signedAmount = request.Direction == FinancialTransactionDirection.Inflow ? roundedAmount : -roundedAmount;

        int? resolvedBankId = request.BankAccountId;
        string accountNameAr;
        string accountNameEn;
        decimal balanceAfter;

        if (request.AccountType == PaymentAccountType.MainCashTreasury)
        {
            var treasury = await GetOrCreateTreasuryAsync(ct);
            try
            {
                treasury.ApplyMovement(signedAmount);
            }
            catch (DomainException ex)
            {
                return Result<FinancialTransaction>.Failure("Treasury.InsufficientCashBalance", ex.Message, ErrorType.Validation);
            }

            accountNameAr = treasury.NameAr;
            accountNameEn = treasury.NameEn;
            balanceAfter = treasury.CurrentBalance;
            resolvedBankId = null;
        }
        else
        {
            BankAccount? bank = null;
            if (resolvedBankId.HasValue)
            {
                bank = db.BankAccounts.Local.FirstOrDefault(b => b.Id == resolvedBankId.Value)
                    ?? await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == resolvedBankId.Value, ct);

                if (bank is null)
                    return Result<FinancialTransaction>.Failure("Financial.BankAccountNotFound", $"Bank account {resolvedBankId.Value} was not found.", ErrorType.Validation);

                if (!request.IsReversal && !bank.IsActive)
                    return Result<FinancialTransaction>.Failure("Financial.InactiveBankAccount", $"Bank account '{bank.BankNameEn}' is inactive.", ErrorType.Validation);
            }
            else if (!string.IsNullOrWhiteSpace(request.BankAccountNameFallback))
            {
                var name = request.BankAccountNameFallback.Trim();
                bank = db.BankAccounts.Local.FirstOrDefault(b => b.BankNameEn == name || b.BankNameAr == name || b.Code == name)
                    ?? await db.BankAccounts.FirstOrDefaultAsync(b => b.BankNameEn == name || b.BankNameAr == name || b.Code == name, ct);
            }

            if (bank is null && request.RequireRegisteredActiveBank)
                return Result<FinancialTransaction>.Failure("Financial.BankAccountRequired", "A valid registered bank account must be selected.", ErrorType.Validation);

            if (bank is not null)
            {
                bank.ApplyMovement(signedAmount);
                resolvedBankId = bank.Id;
                accountNameAr = bank.BankNameAr;
                accountNameEn = bank.BankNameEn;
                balanceAfter = bank.CurrentBalance;
            }
            else
            {
                var fallback = string.IsNullOrWhiteSpace(request.BankAccountNameFallback) ? "Bank Account" : request.BankAccountNameFallback.Trim();
                accountNameAr = fallback;
                accountNameEn = fallback;
                balanceAfter = signedAmount;
            }
        }

        var entry = new FinancialTransaction
        {
            TransactionDate = request.TransactionDate,
            TransactionDateUtc = dateTime.UtcNow,
            TransactionType = request.TransactionType,
            Direction = request.Direction,
            AccountType = request.AccountType,
            BankAccountId = resolvedBankId,
            AccountNameAr = accountNameAr,
            AccountNameEn = accountNameEn,
            PaymentMethod = request.PaymentMethod,
            Amount = roundedAmount,
            SignedAmount = signedAmount,
            BalanceAfter = balanceAfter,
            RelatedPartyType = request.RelatedPartyType,
            RelatedPartyId = request.RelatedPartyId,
            RelatedPartyNameAr = request.RelatedPartyNameAr,
            RelatedPartyNameEn = request.RelatedPartyNameEn,
            ReferenceType = request.ReferenceType,
            ReferenceId = request.ReferenceId,
            ReferenceNumber = request.ReferenceNumber,
            AccountLeg = request.AccountLeg,
            IsReversal = request.IsReversal,
            UserId = currentUser.UserId,
            Username = currentUser.Username,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
        };

        db.FinancialTransactions.Add(entry);
        return Result<FinancialTransaction>.Success(entry);
    }

    public async Task<Result<FinancialSummaryDto>> GetSummaryAsync(CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<FinancialSummaryDto>(Permissions.Treasury.View) is { } authError)
            return authError;

        var treasuryDto = await db.CashTreasuries
            .AsNoTracking()
            .Select(t => new CashTreasuryDto(t.Id, t.Code, t.NameAr, t.NameEn, t.CurrentBalance, t.CreatedAtUtc, t.UpdatedAtUtc, t.RowVersion))
            .FirstOrDefaultAsync(ct);

        if (treasuryDto is null)
        {
            var created = await GetOrCreateTreasuryAsync(ct);
            await db.SaveChangesAsync(ct);
            treasuryDto = new CashTreasuryDto(created.Id, created.Code, created.NameAr, created.NameEn, created.CurrentBalance, created.CreatedAtUtc, created.UpdatedAtUtc, created.RowVersion);
        }

        var bankAgg = await db.BankAccounts
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                ActiveCount = g.Count(b => b.IsActive),
                TotalBalance = g.Sum(b => b.CurrentBalance)
            })
            .FirstOrDefaultAsync(ct);

        var custAgg = await db.CustomerBalances
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalReceivable = g.Sum(b => b.ReceivableBalance),
                TotalRefundPayable = g.Sum(b => b.RefundPayableBalance)
            })
            .FirstOrDefaultAsync(ct);

        var suppAgg = await db.SupplierBalances
            .AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalPayable = g.Sum(b => b.PayableBalance),
                TotalRefundReceivable = g.Sum(b => b.RefundReceivableBalance)
            })
            .FirstOrDefaultAsync(ct);

        var totalBankBalance = bankAgg?.TotalBalance ?? 0m;
        var summary = new FinancialSummaryDto(
            treasuryDto,
            bankAgg?.ActiveCount ?? 0,
            totalBankBalance,
            decimal.Round(treasuryDto.CurrentBalance + totalBankBalance, 4, MidpointRounding.AwayFromZero),
            custAgg?.TotalReceivable ?? 0m,
            custAgg?.TotalRefundPayable ?? 0m,
            suppAgg?.TotalPayable ?? 0m,
            suppAgg?.TotalRefundReceivable ?? 0m);

        return Result<FinancialSummaryDto>.Success(summary);
    }

    public Task<Result<PagedResult<FinancialTransactionDto>>> GetTransactionsAsync(FinancialTransactionFilterRequest request, CancellationToken ct = default)
    {
        if (currentUser.CheckPermission<PagedResult<FinancialTransactionDto>>(Permissions.Treasury.View) is { } authError)
            return Task.FromResult(authError);

        return txFilterValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var query = BuildTransactionsQuery(request);
            var page = await ProjectTransactions(query).ToPagedResultAsync(request, ct);
            return Result<PagedResult<FinancialTransactionDto>>.Success(page);
        }, ct);
    }

    public Task<Result<ExportFileResponse>> ExportTransactionsExcelAsync(FinancialTransactionFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportTransactionsAsync(request, isArabic, isPdf: false, ct);

    public Task<Result<ExportFileResponse>> ExportTransactionsPdfAsync(FinancialTransactionFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        ExportTransactionsAsync(request, isArabic, isPdf: true, ct);

    public Task<Result<AccountStatementDto>> GetCustomerStatementAsync(AccountStatementFilterRequest request, CancellationToken ct = default) =>
        accountStatementService.GetCustomerStatementAsync(request, ct);

    public Task<Result<ExportFileResponse>> ExportCustomerStatementExcelAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        accountStatementService.ExportCustomerStatementExcelAsync(request, isArabic, ct);

    public Task<Result<ExportFileResponse>> ExportCustomerStatementPdfAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        accountStatementService.ExportCustomerStatementPdfAsync(request, isArabic, ct);

    public Task<Result<AccountStatementDto>> GetSupplierStatementAsync(AccountStatementFilterRequest request, CancellationToken ct = default) =>
        accountStatementService.GetSupplierStatementAsync(request, ct);

    public Task<Result<ExportFileResponse>> ExportSupplierStatementExcelAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        accountStatementService.ExportSupplierStatementExcelAsync(request, isArabic, ct);

    public Task<Result<ExportFileResponse>> ExportSupplierStatementPdfAsync(AccountStatementFilterRequest request, bool isArabic, CancellationToken ct = default) =>
        accountStatementService.ExportSupplierStatementPdfAsync(request, isArabic, ct);

    private async Task<Result<ExportFileResponse>> ExportTransactionsAsync(FinancialTransactionFilterRequest request, bool isArabic, bool isPdf, CancellationToken ct)
    {
        if (currentUser.CheckPermission<ExportFileResponse>(Permissions.Treasury.Export) is { } authError)
            return authError;

        var rows = await ProjectTransactions(BuildTransactionsQuery(request)).Take(MaxExportRows).ToListAsync(ct);
        var title = isArabic ? "حركة الخزينة والبنوك" : "Treasury & Bank Ledger";
        var columns = isArabic
            ? new[]
            {
                new ExportColumn<FinancialTransactionDto>("التاريخ", x => x.TransactionDate.ToString("yyyy-MM-dd")),
                new ExportColumn<FinancialTransactionDto>("النوع", x => x.TransactionType.ToString()),
                new ExportColumn<FinancialTransactionDto>("الحساب", x => x.AccountNameAr),
                new ExportColumn<FinancialTransactionDto>("طريقة الدفع", x => x.PaymentMethod.ToString()),
                new ExportColumn<FinancialTransactionDto>("المبلغ الموقع", x => x.SignedAmount.ToString("N2")),
                new ExportColumn<FinancialTransactionDto>("الرصيد بعد", x => x.BalanceAfter.ToString("N2")),
                new ExportColumn<FinancialTransactionDto>("المرجع", x => x.ReferenceNumber),
                new ExportColumn<FinancialTransactionDto>("المستخدم", x => x.Username ?? string.Empty)
            }
            : new[]
            {
                new ExportColumn<FinancialTransactionDto>("Date", x => x.TransactionDate.ToString("yyyy-MM-dd")),
                new ExportColumn<FinancialTransactionDto>("Type", x => x.TransactionType.ToString()),
                new ExportColumn<FinancialTransactionDto>("Account", x => x.AccountNameEn),
                new ExportColumn<FinancialTransactionDto>("Method", x => x.PaymentMethod.ToString()),
                new ExportColumn<FinancialTransactionDto>("Signed Amount", x => x.SignedAmount.ToString("N2")),
                new ExportColumn<FinancialTransactionDto>("Balance After", x => x.BalanceAfter.ToString("N2")),
                new ExportColumn<FinancialTransactionDto>("Reference", x => x.ReferenceNumber),
                new ExportColumn<FinancialTransactionDto>("User", x => x.Username ?? string.Empty)
            };

        return isPdf
            ? Result<ExportFileResponse>.Success(pdfExport.ExportTable(title, "FinancialTransactions", isArabic, rows, columns))
            : Result<ExportFileResponse>.Success(excelExport.Export(title, "FinancialTransactions", rows, columns));
    }

    private async Task<CashTreasury> GetOrCreateTreasuryAsync(CancellationToken ct)
    {
        var local = db.CashTreasuries.Local.FirstOrDefault();
        if (local is not null)
            return local;

        var existing = await db.CashTreasuries.FirstOrDefaultAsync(ct);
        if (existing is not null)
            return existing;

        var created = CashTreasury.CreateDefault();
        db.CashTreasuries.Add(created);
        return created;
    }

    private IQueryable<FinancialTransaction> BuildTransactionsQuery(FinancialTransactionFilterRequest request)
    {
        var query = db.FinancialTransactions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(t =>
                t.ReferenceNumber.Contains(term) ||
                t.AccountNameEn.Contains(term) ||
                t.AccountNameAr.Contains(term) ||
                (t.RelatedPartyNameEn != null && t.RelatedPartyNameEn.Contains(term)) ||
                (t.RelatedPartyNameAr != null && t.RelatedPartyNameAr.Contains(term)));
        }

        if (request.AccountType.HasValue)
            query = query.Where(t => t.AccountType == request.AccountType.Value);
        if (request.BankAccountId.HasValue)
            query = query.Where(t => t.BankAccountId == request.BankAccountId.Value);
        if (request.TransactionType.HasValue)
            query = query.Where(t => t.TransactionType == request.TransactionType.Value);
        if (request.Direction.HasValue)
            query = query.Where(t => t.Direction == request.Direction.Value);
        if (request.PaymentMethod.HasValue)
            query = query.Where(t => t.PaymentMethod == request.PaymentMethod.Value);
        if (request.FromDate.HasValue)
            query = query.Where(t => t.TransactionDate >= request.FromDate.Value);
        if (request.ToDate.HasValue)
            query = query.Where(t => t.TransactionDate <= request.ToDate.Value);

        return query.OrderByDescending(t => t.TransactionDateUtc).ThenByDescending(t => t.Id);
    }

    private static IQueryable<FinancialTransactionDto> ProjectTransactions(IQueryable<FinancialTransaction> query) =>
        query.Select(t => new FinancialTransactionDto(
            t.Id,
            t.TransactionDate,
            t.TransactionDateUtc,
            t.TransactionType,
            t.Direction,
            t.AccountType,
            t.BankAccountId,
            t.AccountNameAr,
            t.AccountNameEn,
            t.PaymentMethod,
            t.Amount,
            t.SignedAmount,
            t.BalanceAfter,
            t.RelatedPartyType,
            t.RelatedPartyId,
            t.RelatedPartyNameAr,
            t.RelatedPartyNameEn,
            t.ReferenceType,
            t.ReferenceId,
            t.ReferenceNumber,
            t.IsReversal,
            t.Username,
            t.Notes));
}
