using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Entities.Purchasing;

namespace SalesSystem.Application.Modules.Purchasing;

public interface ISupplierLedgerService
{
    Task<SupplierBalance> GetOrCreateBalanceAsync(int supplierId, CancellationToken ct = default);

    Task<Result<SupplierBalance>> PostLedgerEntryAsync(
        int supplierId,
        SupplierTransactionType transactionType,
        decimal amount,
        decimal payableDelta,
        decimal refundReceivableDelta,
        int referenceId,
        string referenceNumber,
        bool isReversal,
        string? notes,
        CancellationToken ct = default);
}

public sealed class SupplierLedgerService(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime) : ISupplierLedgerService
{
    public async Task<SupplierBalance> GetOrCreateBalanceAsync(int supplierId, CancellationToken ct = default)
    {
        var local = db.SupplierBalances.Local.FirstOrDefault(b => b.SupplierId == supplierId);
        if (local is not null)
            return local;

        var balance = await db.SupplierBalances.FirstOrDefaultAsync(b => b.SupplierId == supplierId, ct);
        if (balance is not null)
            return balance;

        balance = new SupplierBalance
        {
            SupplierId = supplierId,
            PayableBalance = 0m,
            RefundReceivableBalance = 0m
        };
        db.SupplierBalances.Add(balance);
        return balance;
    }

    public async Task<Result<SupplierBalance>> PostLedgerEntryAsync(
        int supplierId,
        SupplierTransactionType transactionType,
        decimal amount,
        decimal payableDelta,
        decimal refundReceivableDelta,
        int referenceId,
        string referenceNumber,
        bool isReversal,
        string? notes,
        CancellationToken ct = default)
    {
        var duplicateExists = await db.SupplierTransactions.AnyAsync(t =>
            t.TransactionType == transactionType &&
            t.ReferenceId == referenceId &&
            t.IsReversal == isReversal, ct);

        if (duplicateExists)
        {
            return Result<SupplierBalance>.Failure(
                "Purchasing.DuplicateSupplierLedgerPosting",
                $"Duplicate supplier ledger posting detected for {referenceNumber} ({transactionType}).",
                ErrorType.Conflict);
        }

        var balance = await GetOrCreateBalanceAsync(supplierId, ct);

        var nextPayable = decimal.Round(balance.PayableBalance + payableDelta, 4, MidpointRounding.AwayFromZero);
        var nextRefund = decimal.Round(balance.RefundReceivableBalance + refundReceivableDelta, 4, MidpointRounding.AwayFromZero);

        if (nextPayable < 0m)
        {
            return Result<SupplierBalance>.Failure(
                "Purchasing.NegativePayableNotAllowed",
                $"Operation would reduce supplier payable below zero (current: {balance.PayableBalance:N4}, delta: {payableDelta:N4}).",
                ErrorType.Validation);
        }

        if (nextRefund < 0m)
        {
            return Result<SupplierBalance>.Failure(
                "Purchasing.NegativeRefundReceivableNotAllowed",
                $"Operation would reduce supplier refund receivable below zero (current: {balance.RefundReceivableBalance:N4}, delta: {refundReceivableDelta:N4}).",
                ErrorType.Validation);
        }

        balance.PayableBalance = nextPayable;
        balance.RefundReceivableBalance = nextRefund;

        db.SupplierTransactions.Add(new SupplierTransaction
        {
            SupplierId = supplierId,
            TransactionType = transactionType,
            Amount = decimal.Round(amount, 4, MidpointRounding.AwayFromZero),
            PayableDelta = decimal.Round(payableDelta, 4, MidpointRounding.AwayFromZero),
            PayableBalanceAfter = nextPayable,
            RefundReceivableDelta = decimal.Round(refundReceivableDelta, 4, MidpointRounding.AwayFromZero),
            RefundReceivableBalanceAfter = nextRefund,
            ReferenceId = referenceId,
            ReferenceNumber = referenceNumber,
            IsReversal = isReversal,
            TransactionDateUtc = dateTime.UtcNow,
            UserId = currentUser.UserId,
            Username = currentUser.Username,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()
        });

        return Result<SupplierBalance>.Success(balance);
    }
}
