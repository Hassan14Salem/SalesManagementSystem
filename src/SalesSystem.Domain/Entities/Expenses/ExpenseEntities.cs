using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Financial;

namespace SalesSystem.Domain.Entities.Expenses;

public class ExpenseCategory : AuditableEntity
{
    public string Code { get; set; } = string.Empty;
    public string NameAr { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public class Expense : AuditableEntity
{
    public string ExpenseNumber { get; set; } = string.Empty;
    public DateOnly ExpenseDate { get; set; }

    public int ExpenseCategoryId { get; set; }
    public ExpenseCategory ExpenseCategory { get; set; } = null!;

    public ExpenseClassification Classification { get; set; } = ExpenseClassification.Operating;
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;

    public decimal Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public PaymentAccountType AccountType { get; set; }

    public int? BankAccountId { get; set; }
    public BankAccount? BankAccount { get; set; }

    public string Beneficiary { get; set; } = string.Empty;
    public string? ReferenceNumber { get; set; }
    public string? Notes { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public void EnsureDraft()
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Expense '{ExpenseNumber}' is {Status} and cannot be modified or deleted.");
    }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Only Draft expenses can be approved. Current status is {Status}.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only Approved expenses can be cancelled via reversal. Current status is {Status}.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required to reverse an approved expense.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}
