using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;
using SalesSystem.Domain.Entities.Sales;

namespace SalesSystem.Domain.Entities.Financial;

/// <summary>
/// Singleton Main Cash Treasury. Only one instance may exist in the system.
/// </summary>
public class CashTreasury : AuditableEntity
{
    public const string SingletonKeyValue = "MAIN_TREASURY";

    public string SingletonKey { get; set; } = SingletonKeyValue;
    public string Code { get; set; } = "TREAS-01";
    public string NameAr { get; set; } = "الخزينة النقدية الرئيسية";
    public string NameEn { get; set; } = "Main Cash Treasury";
    public decimal CurrentBalance { get; set; }

    public static CashTreasury CreateDefault() => new()
    {
        SingletonKey = SingletonKeyValue,
        Code = "TREAS-01",
        NameAr = "الخزينة النقدية الرئيسية",
        NameEn = "Main Cash Treasury",
        CurrentBalance = 0m
    };

    public void ApplyMovement(decimal signedDelta)
    {
        var next = decimal.Round(CurrentBalance + signedDelta, 4, MidpointRounding.AwayFromZero);
        if (next < 0m)
        {
            throw new DomainException(
                $"Insufficient balance in '{NameEn}'. Current balance: {CurrentBalance:N4}, requested deduction: {Math.Abs(signedDelta):N4}.");
        }

        CurrentBalance = next;
    }
}

public class BankAccount : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string BankNameAr { get; set; } = string.Empty;
    public string BankNameEn { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string? Iban { get; set; }
    public string? BranchName { get; set; }
    public decimal CurrentBalance { get; set; }
    public bool IsActive { get; set; } = true;

    public void ApplyMovement(decimal signedDelta)
    {
        // Bank accounts allow overdrafts per configured business policy.
        CurrentBalance = decimal.Round(CurrentBalance + signedDelta, 4, MidpointRounding.AwayFromZero);
    }
}

public class FinancialVoucher : AuditableEntity
{
    public string VoucherNumber { get; set; } = string.Empty;
    public DateOnly VoucherDate { get; set; }
    public FinancialVoucherType VoucherType { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }

    public PaymentAccountType? AccountType { get; set; }
    public int? BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }

    public PaymentAccountType? DestinationAccountType { get; set; }
    public int? DestinationBankAccountId { get; set; }
    public BankAccount? DestinationBankAccount { get; set; }

    public FinancialTransactionDirection? AdjustmentDirection { get; set; }
    public FinancialExpenseCategory? ExpenseCategory { get; set; }

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }

    public int? SalesInvoiceId { get; set; }
    public SalesInvoice? SalesInvoice { get; set; }

    public int? SupplierId { get; set; }
    public Supplier? Supplier { get; set; }

    public int? SalesRepresentativeId { get; set; }
    public SalesRepresentative? SalesRepresentative { get; set; }

    public int? EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public string? ReferenceNumber { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? Notes { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Financial voucher '{VoucherNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft financial vouchers can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved financial vouchers can be cancelled via reversal. Current status is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to reverse an approved financial voucher.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}

public class FinancialTransaction : BaseEntity
{
    public DateOnly TransactionDate { get; set; }
    public DateTimeOffset TransactionDateUtc { get; set; }
    public FinancialTransactionType TransactionType { get; set; }
    public FinancialTransactionDirection Direction { get; set; }

    public PaymentAccountType AccountType { get; set; }
    public int? BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }
    public string AccountNameAr { get; set; } = string.Empty;
    public string AccountNameEn { get; set; } = string.Empty;

    public PaymentMethod PaymentMethod { get; set; }
    public decimal Amount { get; set; }
    public decimal SignedAmount { get; set; }
    public decimal BalanceAfter { get; set; }

    public string? RelatedPartyType { get; set; }
    public int? RelatedPartyId { get; set; }
    public string? RelatedPartyNameAr { get; set; }
    public string? RelatedPartyNameEn { get; set; }

    public string ReferenceType { get; set; } = string.Empty;
    public int ReferenceId { get; set; }
    public string ReferenceNumber { get; set; } = string.Empty;
    public int AccountLeg { get; set; } = 1;
    public bool IsReversal { get; set; }

    public int? UserId { get; set; }
    public string? Username { get; set; }
    public string? Notes { get; set; }
}
