using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Financial;

// Main Cash Treasury (Singleton)
public sealed record CashTreasuryDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    decimal CurrentBalance,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc,
    byte[] RowVersion);

public sealed record UpdateCashTreasuryRequest(
    string NameAr,
    string NameEn,
    byte[] RowVersion);

// Bank Accounts
public sealed record BankAccountDto(
    int Id,
    string Code,
    string BankNameAr,
    string BankNameEn,
    string AccountNumber,
    string? Iban,
    string? BranchName,
    decimal CurrentBalance,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed record CreateBankAccountRequest(
    string Code,
    string BankNameAr,
    string BankNameEn,
    string AccountNumber,
    string? Iban,
    string? BranchName,
    bool IsActive = true);

public sealed record UpdateBankAccountRequest(
    string Code,
    string BankNameAr,
    string BankNameEn,
    string AccountNumber,
    string? Iban,
    string? BranchName,
    bool IsActive,
    byte[] RowVersion);

public sealed class BankAccountFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

// Financial Vouchers (Draft -> Approve -> Cancel/Reversal)
public sealed record CreateFinancialVoucherRequest(
    FinancialVoucherType VoucherType,
    string? VoucherNumber,
    DateOnly VoucherDate,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentAccountType? AccountType,
    int? BankAccountId,
    PaymentAccountType? DestinationAccountType,
    int? DestinationBankAccountId,
    FinancialTransactionDirection? AdjustmentDirection,
    FinancialExpenseCategory? ExpenseCategory,
    int? CustomerId,
    int? SalesInvoiceId,
    int? SupplierId,
    string? ReferenceNumber,
    string Description,
    string? Notes,
    int? SalesRepresentativeId = null,
    int? EmployeeId = null);

public sealed record FinancialVoucherDto(
    int Id,
    string VoucherNumber,
    DateOnly VoucherDate,
    FinancialVoucherType VoucherType,
    DocumentStatus Status,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentAccountType? AccountType,
    int? BankAccountId,
    string? BankAccountNameAr,
    string? BankAccountNameEn,
    PaymentAccountType? DestinationAccountType,
    int? DestinationBankAccountId,
    string? DestinationBankAccountNameAr,
    string? DestinationBankAccountNameEn,
    FinancialTransactionDirection? AdjustmentDirection,
    FinancialExpenseCategory? ExpenseCategory,
    int? CustomerId,
    string? CustomerNameAr,
    string? CustomerNameEn,
    int? SalesInvoiceId,
    string? SalesInvoiceNumber,
    int? SupplierId,
    string? SupplierNameAr,
    string? SupplierNameEn,
    string? ReferenceNumber,
    string Description,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion,
    string? PaymentSourceType = null,
    string? PaymentSourceTypeAr = null,
    string? PaymentSourceTypeEn = null,
    decimal? TotalInvoiceAmount = null,
    decimal? RemainingInvoiceAmount = null,
    int? SalesRepresentativeId = null,
    string? SalesRepresentativeNameAr = null,
    string? SalesRepresentativeNameEn = null,
    int? EmployeeId = null,
    string? EmployeeNameAr = null,
    string? EmployeeNameEn = null);

public sealed class FinancialVoucherFilterRequest : PagedRequest
{
    public FinancialVoucherType? VoucherType { get; init; }
    public DocumentStatus? Status { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
    public PaymentAccountType? AccountType { get; init; }
    public int? BankAccountId { get; init; }
    public int? CustomerId { get; init; }
    public int? SupplierId { get; init; }
    public int? SalesRepresentativeId { get; init; }
    public int? EmployeeId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public string? ReferenceNumber { get; init; }
    public string? PaymentSourceType { get; init; }
}

public sealed record FinancialVoucherSummaryDto(int TotalCount, decimal TotalAmount);

// Financial Ledger & Summary
public sealed record FinancialTransactionDto(
    int Id,
    DateOnly TransactionDate,
    DateTimeOffset TransactionDateUtc,
    FinancialTransactionType TransactionType,
    FinancialTransactionDirection Direction,
    PaymentAccountType AccountType,
    int? BankAccountId,
    string AccountNameAr,
    string AccountNameEn,
    PaymentMethod PaymentMethod,
    decimal Amount,
    decimal SignedAmount,
    decimal BalanceAfter,
    string? RelatedPartyType,
    int? RelatedPartyId,
    string? RelatedPartyNameAr,
    string? RelatedPartyNameEn,
    string ReferenceType,
    int ReferenceId,
    string ReferenceNumber,
    bool IsReversal,
    string? Username,
    string? Notes);

public sealed class FinancialTransactionFilterRequest : PagedRequest
{
    public PaymentAccountType? AccountType { get; init; }
    public int? BankAccountId { get; init; }
    public FinancialTransactionType? TransactionType { get; init; }
    public FinancialTransactionDirection? Direction { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record FinancialSummaryDto(
    CashTreasuryDto MainCashTreasury,
    int ActiveBankAccountsCount,
    decimal TotalBankBalance,
    decimal TotalLiquidBalance,
    decimal TotalCustomerReceivable,
    decimal TotalCustomerRefundPayable,
    decimal TotalSupplierPayable,
    decimal TotalSupplierRefundReceivable);

// Account Statements (Customer AR & Supplier AP)
public sealed class AccountStatementFilterRequest : PagedRequest
{
    public int PartyId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed class AccountStatementSummaryRequest
{
    public int? PartyId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

public sealed record AccountStatementSummaryDto(
    int? PartyId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal OpeningBalance,
    decimal TotalDebit,
    decimal TotalCredit,
    decimal TotalReturns,
    decimal ClosingBalance,
    string PartyType,
    decimal TotalSales = 0m,
    decimal TotalInvoicePaid = 0m,
    decimal TotalInvoiceDebt = 0m);

public sealed record AccountStatementItemLineDto(
    string ProductCode,
    string ProductNameAr,
    string ProductNameEn,
    string UnitNameAr,
    string UnitNameEn,
    decimal Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record AccountStatementLineDto(
    int Id,
    DateTimeOffset TransactionDateUtc,
    string TransactionTypeLabel,
    string ReferenceNumber,
    bool IsReversal,
    decimal Debit,
    decimal Credit,
    decimal RunningBalance,
    string? Username,
    string? Notes,
    string? InvoiceType = null,
    string? InvoiceTypeAr = null,
    string? InvoiceTypeEn = null,
    decimal? PaidAmount = null,
    decimal? InvoiceDebt = null,
    IReadOnlyList<AccountStatementItemLineDto>? ItemLines = null,
    string? LinkedPaymentNumbers = null);

public sealed record AccountStatementDto(
    int PartyId,
    string PartyCode,
    string PartyNameAr,
    string PartyNameEn,
    DateOnly? FromDate,
    DateOnly? ToDate,
    decimal OpeningBalance,
    decimal TotalDebits,
    decimal TotalCredits,
    decimal TotalReturns,
    decimal ClosingBalance,
    PagedResult<AccountStatementLineDto> Lines);
