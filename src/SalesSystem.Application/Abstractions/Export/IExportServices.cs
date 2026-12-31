using SalesSystem.Contracts.Common;

namespace SalesSystem.Application.Abstractions.Export;

public sealed record ExportColumn<T>(
    string Header,
    Func<T, object?> ValueSelector);

public sealed record ReportSummaryCard(
    string Label,
    string Value);

public sealed record ReportExportHeader(
    string Title,
    string? Subtitle = null,
    string? CompanyName = null,
    byte[]? CompanyLogo = null,
    IReadOnlyList<ReportSummaryCard>? SummaryCards = null);

public sealed record DocumentHeaderInfo(
    string DocumentTitle,
    string DocumentNumber,
    DateOnly DocumentDate,
    string StatusText,
    string? WarehouseName = null,
    string? CounterpartyType = null,
    string? CounterpartyName = null,
    string? CounterpartyCode = null,
    string? CounterpartyTaxNumber = null,
    string? CounterpartyPhone = null,
    string? CounterpartyAddress = null,
    string? PaymentType = null,
    string? PaymentReference = null,
    string? Notes = null);

public sealed record DocumentLineItem(
    int LineNumber,
    string ItemCode,
    string ItemName,
    string UnitName,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TotalAmount,
    string? BatchNumber = null);

public sealed record DocumentFinancialSummary(
    decimal Subtotal,
    decimal DiscountTotal,
    decimal NetTotal,
    decimal TaxRate,
    decimal TaxAmount,
    decimal ExpensesTotal,
    decimal GrandTotal,
    decimal? PaidAmount = null,
    decimal? RemainingAmount = null);

public sealed record DocumentPdfModel(
    ReportExportHeader CompanyHeader,
    DocumentHeaderInfo Header,
    IReadOnlyList<DocumentLineItem> Lines,
    DocumentFinancialSummary? Summary = null,
    IReadOnlyList<ReportSummaryCard>? CustomKeyValues = null);

public sealed record CustomerFlatStatementExcelModel(
    string Title,
    string CustomerDisplay,
    string PeriodDisplay,
    decimal OpeningReceivableBalance,
    decimal OpeningRefundPayableBalance,
    decimal ClosingReceivableBalance,
    decimal ClosingRefundPayableBalance,
    IReadOnlyList<StatementFlatRowDto> Rows,
    string FileNamePrefix = "CustomerLedger");

public sealed record SupplierFlatStatementExcelModel(
    string Title,
    string SupplierDisplay,
    string PeriodDisplay,
    decimal OpeningPayableBalance,
    decimal OpeningRefundReceivableBalance,
    decimal ClosingPayableBalance,
    decimal ClosingRefundReceivableBalance,
    IReadOnlyList<StatementFlatRowDto> Rows,
    string FileNamePrefix = "SupplierLedger");

public sealed record CustomerFlatStatementPdfModel(
    string Title,
    string CustomerDisplay,
    string PeriodDisplay,
    decimal OpeningReceivableBalance,
    decimal OpeningRefundPayableBalance,
    decimal ClosingReceivableBalance,
    decimal ClosingRefundPayableBalance,
    IReadOnlyList<StatementFlatRowDto> Rows,
    string FileNamePrefix = "CustomerLedger");

public sealed record SupplierFlatStatementPdfModel(
    string Title,
    string SupplierDisplay,
    string PeriodDisplay,
    decimal OpeningPayableBalance,
    decimal OpeningRefundReceivableBalance,
    decimal ClosingPayableBalance,
    decimal ClosingRefundReceivableBalance,
    IReadOnlyList<StatementFlatRowDto> Rows,
    string FileNamePrefix = "SupplierLedger");

public interface IExcelExportService
{
    ExportFileResponse Export<T>(
        string sheetName,
        string fileNamePrefix,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns);

    ExportFileResponse ExportReport<T>(
        ReportExportHeader header,
        string fileNamePrefix,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns);

    ExportFileResponse ExportDashboardExcel(
        ReportExportHeader header,
        SalesSystem.Contracts.Analytics.DashboardAnalyticsDto analytics);

    ExportFileResponse ExportCustomerFlatStatementExcel(
        CustomerFlatStatementExcelModel model,
        bool isArabic);

    ExportFileResponse ExportSupplierFlatStatementExcel(
        SupplierFlatStatementExcelModel model,
        bool isArabic);
}

public interface IPdfExportService
{
    ExportFileResponse ExportTable<T>(
        string title,
        string fileNamePrefix,
        bool isRtl,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns);

    ExportFileResponse ExportReport<T>(
        ReportExportHeader header,
        string fileNamePrefix,
        bool isRtl,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns);

    ExportFileResponse ExportDashboardPdf(
        ReportExportHeader header,
        SalesSystem.Contracts.Analytics.DashboardAnalyticsDto analytics,
        bool isRtl);

    ExportFileResponse ExportDocumentPdf(
        DocumentPdfModel model,
        bool isRtl);

    ExportFileResponse ExportCustomerFlatStatementPdf(
        CustomerFlatStatementPdfModel model,
        bool isRtl);

    ExportFileResponse ExportSupplierFlatStatementPdf(
        SupplierFlatStatementPdfModel model,
        bool isRtl);
}
