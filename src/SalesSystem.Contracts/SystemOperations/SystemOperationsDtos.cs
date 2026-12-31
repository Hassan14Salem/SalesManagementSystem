using SalesSystem.Contracts.Common;

namespace SalesSystem.Contracts.SystemOperations;

public enum BackupStatusContract
{
    InProgress = 1,
    Success = 2,
    Failed = 3
}

public enum FinancialPeriodStatusContract
{
    Open = 1,
    Closed = 2
}

public enum SystemDocumentTypeContract
{
    SalesInvoice = 1,
    PurchaseInvoice = 2,
    SalesReturn = 3,
    PurchaseReturn = 4,
    GoodsReceipt = 5,
    GoodsIssue = 6,
    WarehouseTransfer = 7,
    StockAdjustment = 8,
    Expense = 9,
    ReceiptVoucher = 10,
    PaymentVoucher = 11,
    InventoryOpening = 12,
    FinancialOpening = 13
}

// 1. Document Numbering Contracts
public sealed record DocumentSequenceDto(
    int Id,
    SystemDocumentTypeContract DocumentType,
    string DocumentTypeNameAr,
    string DocumentTypeNameEn,
    int Year,
    long LastSequence,
    string Prefix,
    int Digits,
    bool IncludeYear,
    string NextNumberPreview,
    DateTimeOffset LastAssignedAtUtc,
    byte[] RowVersion);

public sealed record UpdateDocumentSequenceRequest(
    string Prefix,
    int Digits,
    bool IncludeYear,
    long? NextSequence);

// 2. Audit Log Contracts
public sealed record AuditLogDto(
    long Id,
    int? UserId,
    string? Username,
    string Action,
    string EntityName,
    string EntityId,
    string? OldValuesJson,
    string? NewValuesJson,
    string? CorrelationId,
    DateTimeOffset TimestampUtc);

public sealed class AuditLogFilterRequest : PagedRequest
{
    public string? Action { get; init; }
    public string? EntityName { get; init; }
    public string? EntityId { get; init; }
    public string? Username { get; init; }
    public DateTimeOffset? FromDate { get; init; }
    public DateTimeOffset? ToDate { get; init; }
}

// 3. Backup & Restore Contracts
public sealed record BackupRecordDto(
    int Id,
    string FileName,
    string FilePath,
    long FileSizeBytes,
    string FormattedFileSize,
    BackupStatusContract Status,
    string? ErrorMessage,
    bool IsAutomated,
    string? Notes,
    DateTimeOffset CreatedAtUtc,
    string? CreatedBy,
    DateTimeOffset? CompletedAtUtc);

public sealed record CreateBackupRequest(
    string? CustomDestinationPath,
    string? Notes);

public sealed record RestoreBackupRequest(
    string BackupFilePath,
    string ConfirmationText);

public sealed record BackupSummaryDto(
    int TotalBackups,
    DateTimeOffset? LastBackupDateUtc,
    string? LastBackupFileName,
    BackupStatusContract? LastBackupStatus,
    string ConfiguredBackupPath,
    bool IsAutomatedReminderActive,
    int ReminderDays);

// 4. Financial Year Closing Contracts
public sealed record FinancialPeriodDto(
    int Id,
    int Year,
    string NameAr,
    string NameEn,
    DateOnly StartDate,
    DateOnly EndDate,
    FinancialPeriodStatusContract Status,
    DateTimeOffset? ClosedAtUtc,
    string? ClosedBy,
    string? ClosingNotes,
    decimal TotalSalesRevenue,
    decimal TotalSalesReturns,
    decimal NetSalesRevenue,
    decimal TotalCostOfGoodsSold,
    decimal TotalGrossProfit,
    decimal TotalExpenses,
    decimal NetProfit,
    decimal EndingReceivablesBalance,
    decimal EndingPayablesBalance,
    decimal EndingStockValuation,
    decimal EndingTreasuryBalance,
    decimal EndingBankBalance,
    DateTimeOffset CreatedAtUtc);

public sealed record PendingDocumentDto(
    string DocumentType,
    int DocumentId,
    string DocumentNumber,
    DateOnly DocumentDate,
    string Status,
    string PartyOrWarehouse,
    decimal Amount);

public sealed record ClosingWarningDto(
    string WarningType,
    string ReferenceNumber,
    string MessageAr,
    string MessageEn,
    DateOnly? Date,
    decimal? Amount);

public sealed record PreCloseValidationResultDto(
    int PeriodYear,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsEligibleToClose,
    IReadOnlyList<PendingDocumentDto> PendingDocuments,
    decimal PreviewTotalSales,
    decimal PreviewTotalReturns,
    decimal PreviewNetSales,
    decimal PreviewTotalExpenses,
    decimal PreviewEndingReceivables,
    decimal PreviewEndingPayables,
    decimal PreviewEndingStockValuation,
    decimal PreviewCashLiquidity,
    decimal PreviewBankLiquidity,
    IReadOnlyList<ClosingWarningDto>? Warnings = null);

public sealed record CloseFinancialPeriodRequest(
    int PeriodId,
    string? ClosingNotes,
    string ConfirmationText);

public sealed record CreateFinancialPeriodRequest(
    int Year,
    string? NameAr,
    string? NameEn,
    DateOnly StartDate,
    DateOnly EndDate);
