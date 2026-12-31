using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Expenses;

// Expense Categories CRUD
public sealed record ExpenseCategoryDto(
    int Id,
    string Code,
    string NameAr,
    string NameEn,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed record CreateExpenseCategoryRequest(
    string Code,
    string NameAr,
    string NameEn,
    bool IsActive = true);

public sealed record UpdateExpenseCategoryRequest(
    string Code,
    string NameAr,
    string NameEn,
    bool IsActive,
    byte[] RowVersion);

public sealed class ExpenseCategoryFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

// Operating Expenses (Draft -> Approve -> Cancel/Reversal)
public sealed record ExpenseDto(
    int Id,
    string ExpenseNumber,
    DateOnly ExpenseDate,
    int ExpenseCategoryId,
    string CategoryCode,
    string CategoryNameAr,
    string CategoryNameEn,
    ExpenseClassification Classification,
    DocumentStatus Status,
    decimal Amount,
    PaymentMethod? PaymentMethod,
    PaymentAccountType? AccountType,
    int? BankAccountId,
    string? BankAccountNameAr,
    string? BankAccountNameEn,
    string Beneficiary,
    string? ReferenceNumber,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? ApprovedAtUtc,
    string? ApprovedBy,
    DateTimeOffset? CancelledAtUtc,
    string? CancelledBy,
    string? CancellationReason,
    byte[] RowVersion,
    OperatingExpenseSourceType SourceType = OperatingExpenseSourceType.Expense,
    string? SourceAccountLabelAr = null,
    string? SourceAccountLabelEn = null,
    int? VehicleId = null,
    string? VehiclePlateNumber = null);

public sealed record CreateExpenseRequest(
    int ExpenseCategoryId,
    string? ExpenseNumber,
    DateOnly ExpenseDate,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentAccountType AccountType,
    int? BankAccountId,
    string Beneficiary,
    string? ReferenceNumber,
    string? Notes);

public sealed record UpdateExpenseRequest(
    int ExpenseCategoryId,
    DateOnly ExpenseDate,
    decimal Amount,
    PaymentMethod PaymentMethod,
    PaymentAccountType AccountType,
    int? BankAccountId,
    string Beneficiary,
    string? ReferenceNumber,
    string? Notes,
    byte[] RowVersion);

public sealed class ExpenseFilterRequest : PagedRequest
{
    public int? ExpenseCategoryId { get; init; }
    public DocumentStatus? Status { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
    public PaymentAccountType? AccountType { get; init; }
    public int? BankAccountId { get; init; }
    public string? Beneficiary { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}

// Expense Reports (Operating Expenses + Purchase Invoice Capitalized Expenses separated cleanly without double counting)
public sealed class ExpenseReportFilterRequest : PagedRequest
{
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? ExpenseCategoryId { get; init; }
    public OperatingExpenseSourceType? SourceType { get; init; }
    public PaymentMethod? PaymentMethod { get; init; }
    public PaymentAccountType? AccountType { get; init; }
    public int? BankAccountId { get; init; }
    public string? Beneficiary { get; init; }
    public bool IncludePurchaseExpenses { get; init; } = true;
}

public sealed record ExpenseCategoryBreakdownDto(
    int? CategoryId,
    string CategoryNameAr,
    string CategoryNameEn,
    ExpenseClassification Classification,
    int Count,
    decimal TotalAmount,
    OperatingExpenseSourceType SourceType = OperatingExpenseSourceType.Expense);

public sealed record PurchaseInvoiceExpenseReportRowDto(
    int Id,
    int PurchaseInvoiceId,
    string PurchaseInvoiceNumber,
    DateOnly InvoiceDate,
    int SupplierId,
    string SupplierNameAr,
    string SupplierNameEn,
    PurchaseExpenseType ExpenseType,
    string Description,
    decimal Amount,
    bool IncludeInInventoryCost);

public sealed record ExpenseReportDto(
    decimal TotalOperatingExpenses,
    decimal TotalPurchaseInventoryCostExpenses,
    decimal TotalPurchaseNonInventoryExpenses,
    IReadOnlyList<ExpenseCategoryBreakdownDto> CategoryBreakdown,
    PagedResult<ExpenseDto> OperatingExpenses,
    IReadOnlyList<PurchaseInvoiceExpenseReportRowDto> PurchaseInvoiceExpenses);
