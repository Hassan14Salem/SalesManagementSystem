using ClosedXML.Excel;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Reports;
using SalesSystem.Infrastructure.Export;
using Xunit;

namespace SalesSystem.UnitTests.Reports;

public sealed class ExportServicesTests
{
    private static List<ReportSummaryCard> BuildEighteenCards(bool isRtl) =>
    [
        new(isRtl ? "عدد المناديب" : "Total Representatives", "2"),
        new(isRtl ? "عدد الفواتير" : "Total Invoices", "5"),
        new(isRtl ? "إجمالي المبيعات" : "Gross Sales", "10,000.00"),
        new(isRtl ? "الخصومات" : "Discounts", "500.00"),
        new(isRtl ? "المرتجعات" : "Returns", "500.00"),
        new(isRtl ? "صافي المبيعات" : "Net Sales", "9,000.00"),
        new(isRtl ? "إجمالي التحصيلات" : "Total Collections", "6,000.00"),
        new(isRtl ? "تحصيلات المناديب" : "Assigned Collections", "5,000.00"),
        new(isRtl ? "غير محدد" : "Unassigned Collections", "1,000.00"),
        new(isRtl ? "المديونيات القائمة" : "Outstanding Balances", "3,500.00"),
        new(isRtl ? "العملاء (إجمالي/نشط/خامل)" : "Customers (Total/Active/Inactive)", "8 (5/3)"),
        new(isRtl ? "التارجت" : "Target", "12,000.00"),
        new(isRtl ? "نسبة الإنجاز %" : "Achievement %", "79.17%"),
        new(isRtl ? "المتبقي للتارجت" : "Remaining Target", "2,500.00"),
        new(isRtl ? "مجمل الربح" : "Gross Profit", "3,200.00"),
        new(isRtl ? "مصاريف السيارات" : "Vehicle Expenses", "400.00"),
        new(isRtl ? "تكلفة الرواتب" : "Salary Cost", isRtl ? "البيانات غير متاحة" : "Data Unavailable"),
        new(isRtl ? "الحوافز" : "Incentives", isRtl ? "البيانات غير متاحة" : "Data Unavailable"),
        new(isRtl ? "صافي المساهمة" : "Net Contribution", isRtl ? "البيانات غير متاحة" : "Data Unavailable")
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PdfExportReport_DenseRepPerformanceColumnsAndMultiRowSummaryCards_GeneratesValidPdfWithoutOverflow(bool isRtl)
    {
        var pdfService = new QuestPdfExportService();
        var cards = BuildEighteenCards(isRtl);
        var header = new ReportExportHeader(
            Title: "تقرير أداء المندوبين | Representative Performance Report",
            Subtitle: isRtl
                ? "Period: 2026-01-01 → 2026-01-31 | المندوب: REP-01 - رامي | المستودع: WH-01 - سيارة 1"
                : "Period: 2026-01-01 → 2026-01-31 | Representative: REP-01 - Rami | Warehouse: WH-01 - Van 1",
            CompanyName: "شركة النيل - Nile Co.",
            SummaryCards: cards);

        IReadOnlyList<RepresentativePerformanceRowDto> rows =
        [
            new(1, "REP-01", "رامي", "Rami", "0100000001", 2, "سيارة 1", "Van 1", 4, 8000m, 500m, 7000m, 5000m, 2000m,
                6, 4, 2, 10000m, 70m, 3000m, true, 3000m, true, 500m, true, 400m, 2600m, -1300m,
                "PRD-A", "صنف أ", "Product A", 12m, "PRD-B", "صنف ب", "Product B", 2m, DiscountsAmount: 500m),
            new(0, "UNASSIGNED", "غير محدد", "Unassigned Representative", null, null, null, null, 1, 2000m, 0m, 2000m, 1000m, 1000m,
                2, 1, 1, null, null, null, false, null, false, null, false, 0m, 600m, null,
                null, null, null, 0m, null, null, null, 0m, DiscountsAmount: 0m)
        ];

        var noTarget = isRtl ? "لم يُحدد تارجت" : "No Target Defined";
        var unavailable = isRtl ? "البيانات غير متاحة" : "Data Unavailable";

        var columns = new List<ExportColumn<RepresentativePerformanceRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.RepresentativeCode),
            new(isRtl ? "المندوب" : "Representative", r => isRtl ? r.RepresentativeNameAr : r.RepresentativeNameEn),
            new(isRtl ? "الهاتف" : "Phone", r => r.PhoneNumber ?? "-"),
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? (r.AssignedWarehouseNameAr ?? "-") : (r.AssignedWarehouseNameEn ?? "-")),
            new(isRtl ? "الفواتير" : "Invoices", r => r.InvoicesCount),
            new(isRtl ? "إجمالي البيع" : "Gross Sales", r => r.GrossSales.ToString("N2")),
            new(isRtl ? "الخصومات" : "Discounts", r => r.DiscountsAmount.ToString("N2")),
            new(isRtl ? "المرتجعات" : "Returns", r => r.ReturnsAmount.ToString("N2")),
            new(isRtl ? "صافي البيع" : "Net Sales", r => r.NetSales.ToString("N2")),
            new(isRtl ? "التحصيلات" : "Collections", r => r.CollectionsAmount.ToString("N2")),
            new(isRtl ? "الرصيد القائم" : "Balance", r => r.OutstandingCustomerBalance.ToString("N2")),
            new(isRtl ? "العملاء" : "Customers (T/A/I)", r => $"{r.TotalCustomersCount} ({r.ActiveCustomersCount}/{r.InactiveCustomersCount})"),
            new(isRtl ? "التارجت" : "Target", r => r.IsTargetDefined && r.TargetAmount.HasValue ? r.TargetAmount.Value.ToString("N2") : noTarget),
            new(isRtl ? "الإنجاز %" : "Ach. %", r => r.IsTargetDefined && r.AchievementPercentage.HasValue ? $"{r.AchievementPercentage.Value:N2}%" : "-"),
            new(isRtl ? "متبقي التارجت" : "Rem. Target", r => r.IsTargetDefined && r.RemainingTargetAmount.HasValue ? r.RemainingTargetAmount.Value.ToString("N2") : noTarget),
            new(isRtl ? "مجمل الربح" : "Gross Profit", r => r.GrossProfit.ToString("N2")),
            new(isRtl ? "م. السيارات" : "Veh. Exp.", r => r.ApprovedVehicleExpenses.ToString("N2")),
            new(isRtl ? "الراتب" : "Salary", r => r.IsSalaryDataAvailable && r.SalaryCost.HasValue ? r.SalaryCost.Value.ToString("N2") : unavailable),
            new(isRtl ? "الحوافز" : "Incentives", r => r.IsIncentiveDataAvailable && r.IncentivesAmount.HasValue ? r.IncentivesAmount.Value.ToString("N2") : unavailable),
            new(isRtl ? "صافي المساهمة" : "Net Contrib.", r => r.NetContribution.HasValue ? r.NetContribution.Value.ToString("N2") : unavailable),
            new(isRtl ? "الأكثر مبيعاً" : "Top Product", r => !string.IsNullOrEmpty(r.TopSellingProductCode) ? $"{r.TopSellingProductCode} ({r.TopSellingProductNetQuantity:0.##})" : "-"),
            new(isRtl ? "الأقل مبيعاً" : "Least Product", r => !string.IsNullOrEmpty(r.LeastSellingProductCode) ? $"{r.LeastSellingProductCode} ({r.LeastSellingProductNetQuantity:0.##})" : "-")
        };

        var file = pdfService.ExportReport(header, "Rep_Performance", isRtl, rows, columns);

        Assert.Equal("application/pdf", file.ContentType);
        Assert.True(file.Content.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(file.Content, 0, 4));
    }

    [Fact]
    public void ExcelExportReport_MultiRowSummaryCards_ChunksIntoSixCardsPerRow()
    {
        var excelService = new ClosedXmlExcelExportService();
        var cards = BuildEighteenCards(isRtl: false);
        var header = new ReportExportHeader(
            Title: "Representative Performance Report",
            Subtitle: "Period: All | Representative: All | Warehouse: All",
            CompanyName: "Nile Co.",
            SummaryCards: cards);

        IReadOnlyList<RepresentativePerformanceRowDto> rows =
        [
            new(1, "REP-01", "رامي", "Rami", null, 2, "سيارة 1", "Van 1", 2, 1000m, 0m, 1000m, 500m, 500m)
        ];

        var columns = new List<ExportColumn<RepresentativePerformanceRowDto>>
        {
            new("Code", r => r.RepresentativeCode),
            new("Warehouse (Ar)", r => r.AssignedWarehouseNameAr ?? "-"),
            new("Warehouse (En)", r => r.AssignedWarehouseNameEn ?? "-")
        };

        var file = excelService.ExportReport(header, "Rep_Perf", rows, columns);
        using var ms = new MemoryStream(file.Content);
        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheet(1);

        // 19 cards -> 4 rows (6 + 6 + 6 + 1 cards) rather than 1 row of 19 columns
        Assert.Equal("Total Representatives", ws.Cell(5, 1).GetString());
        Assert.Equal("Total Collections", ws.Cell(7, 1).GetString());
        Assert.Equal("Achievement %", ws.Cell(9, 1).GetString());
        Assert.Equal("Net Contribution", ws.Cell(11, 1).GetString());
        Assert.True(ws.Cell(5, 7).IsEmpty());
        // Table headers follow after summary block
        Assert.Equal("Code", ws.Cell(14, 1).GetString());
        Assert.Equal("سيارة 1", ws.Cell(15, 2).GetString());
        Assert.Equal("Van 1", ws.Cell(15, 3).GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomerPerformanceExport_IncludesDiscountsInExcelAndPdf(bool isRtl)
    {
        var excelService = new ClosedXmlExcelExportService();
        var pdfService = new QuestPdfExportService();

        var header = new ReportExportHeader(
            Title: "تقرير أداء ومبيعات العملاء | Customer Performance Report",
            Subtitle: "Period: All",
            CompanyName: "Nile Co.",
            SummaryCards:
            [
                new(isRtl ? "إجمالي المشتريات" : "Total Purchases", "1,000.00"),
                new(isRtl ? "الخصومات" : "Discounts", "200.00"),
                new(isRtl ? "المرتجع" : "Returns", "100.00"),
                new(isRtl ? "صافي المسحوبات" : "Net Purchases", "700.00")
            ]);

        IReadOnlyList<CustomerPerformanceRowDto> rows =
        [
            new(1, "CUS-01", "عميل 1", "Customer One", "0100000001", "المعادي", "Maadi",
                1, 1000m, 100m, 700m, 500m, 200m, new DateOnly(2026, 5, 1), DiscountsAmount: 200m)
        ];

        var columns = new List<ExportColumn<CustomerPerformanceRowDto>>
        {
            new(isRtl ? "الكود" : "Code", r => r.CustomerCode),
            new(isRtl ? "العميل" : "Customer", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "المسحوبات" : "Total Purchases", r => r.TotalPurchases),
            new(isRtl ? "الخصومات" : "Discounts", r => r.DiscountsAmount),
            new(isRtl ? "المرتجع" : "Returns", r => r.ReturnsAmount),
            new(isRtl ? "الصافي" : "Net Purchases", r => r.NetPurchases)
        };

        var excel = excelService.ExportReport(header, "Cust_Perf", rows, columns);
        using var ms = new MemoryStream(excel.Content);
        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheet(1);
        var headerRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == (isRtl ? "الكود" : "Code"));
        var dataRow = ws.Row(headerRow.RowNumber() + 1);
        Assert.Equal(1000d, dataRow.Cell(3).GetDouble(), 4);
        Assert.Equal(200d, dataRow.Cell(4).GetDouble(), 4);
        Assert.Equal(100d, dataRow.Cell(5).GetDouble(), 4);
        Assert.Equal(700d, dataRow.Cell(6).GetDouble(), 4);

        var pdf = pdfService.ExportReport(header, "Cust_Perf", isRtl, rows, columns);
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf.Content, 0, 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SalesAndPurchasesExports_IncludeIdsWarehouseRepAndPaymentType_WithoutOverflow(bool isRtl)
    {
        var excelService = new ClosedXmlExcelExportService();
        var pdfService = new QuestPdfExportService();

        var salesHeader = new ReportExportHeader(
            Title: "تقرير فواتير المبيعات | Sales Invoices Report",
            Subtitle: isRtl ? "الفترة: الكل | المندوب: الكل" : "Period: All | Representative: All",
            CompanyName: "Nile Co.",
            SummaryCards:
            [
                new(isRtl ? "عدد الفواتير" : "Invoices", "2"),
                new(isRtl ? "إجمالي الفواتير" : "Grand Total", "3,000.00"),
                new(isRtl ? "المسدد" : "Paid", "1,500.00"),
                new(isRtl ? "المتبقي" : "Remaining", "1,500.00"),
                new(isRtl ? "المرتجعات" : "Returns", "0.00"),
                new(isRtl ? "صافي المبيعات" : "Net Sales", "3,000.00")
            ]);

        IReadOnlyList<SalesReportRowDto> salesRows =
        [
            new(1, "SINV-1", new DateOnly(2026, 6, 1), "C-01", "عميل 1", "Cust 1", "رامي", "Rami", "مستودع 1", "Wh 1",
                SalesSystem.Contracts.Enums.SalesPaymentType.Cash, 1000m, 0m, 0m, 1000m, 1000m, 0m, "Paid",
                SalesSystem.Contracts.Enums.DocumentStatus.Approved, RepresentativeId: 1, WarehouseId: 10),
            new(2, "SINV-2", new DateOnly(2026, 6, 2), "C-02", "عميل 2", "Cust 2", null, null, "مستودع 2", "Wh 2",
                SalesSystem.Contracts.Enums.SalesPaymentType.Partial, 2000m, 0m, 0m, 2000m, 500m, 1500m, "PartiallyPaid",
                SalesSystem.Contracts.Enums.DocumentStatus.Approved, RepresentativeId: null, WarehouseId: 20)
        ];

        var salesCols = new List<ExportColumn<SalesReportRowDto>>
        {
            new(isRtl ? "رقم الفاتورة" : "Invoice #", r => r.InvoiceNumber),
            new(isRtl ? "التاريخ" : "Date", r => r.InvoiceDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "العميل" : "Customer", r => isRtl ? r.CustomerNameAr : r.CustomerNameEn),
            new(isRtl ? "رقم المندوب" : "Rep ID", r => r.RepresentativeId?.ToString() ?? "-"),
            new(isRtl ? "المندوب" : "Representative", r => (isRtl ? r.RepresentativeNameAr : r.RepresentativeNameEn) ?? (isRtl ? "غير محدد" : "Unassigned")),
            new(isRtl ? "رقم المستودع" : "Wh ID", r => r.WarehouseId),
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? r.WarehouseNameAr : r.WarehouseNameEn),
            new(isRtl ? "نوع الدفع" : "Payment Type", r => r.PaymentType.ToString()),
            new(isRtl ? "الخصم" : "Discount", r => r.DiscountAmount.ToString("N2")),
            new(isRtl ? "الضريبة" : "Tax", r => r.TaxAmount.ToString("N2")),
            new(isRtl ? "الإجمالي" : "Grand Total", r => r.GrandTotal.ToString("N2")),
            new(isRtl ? "المسدد" : "Paid", r => r.PaidAmount.ToString("N2")),
            new(isRtl ? "المتبقي" : "Remaining", r => r.RemainingAmount.ToString("N2")),
            new(isRtl ? "حالة السداد" : "Payment Status", r => r.PaymentStatus)
        };

        var salesPdf = pdfService.ExportReport(salesHeader, "Sales_Invoices", isRtl, salesRows, salesCols);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(salesPdf.Content, 0, 4));

        var purchasesHeader = salesHeader with { Title = "Purchase Invoices Report" };
        IReadOnlyList<PurchasesReportRowDto> purchRows =
        [
            new(1, "PINV-1", new DateOnly(2026, 6, 1), "S-01", "مورد 1", "Sup 1", "مستودع 1", "Wh 1",
                SalesSystem.Contracts.Enums.PurchasePaymentType.Credit, 2000m, 100m, 0m, 2000m, 0m, 2000m,
                SalesSystem.Contracts.Enums.DocumentStatus.Approved, WarehouseId: 10, PaymentStatus: "Unpaid")
        ];

        var purchCols = new List<ExportColumn<PurchasesReportRowDto>>
        {
            new(isRtl ? "رقم الفاتورة" : "Invoice #", r => r.InvoiceNumber),
            new(isRtl ? "التاريخ" : "Date", r => r.InvoiceDate.ToString("yyyy-MM-dd")),
            new(isRtl ? "المورد" : "Supplier", r => isRtl ? r.SupplierNameAr : r.SupplierNameEn),
            new(isRtl ? "رقم المستودع" : "Warehouse ID", r => r.WarehouseId),
            new(isRtl ? "المستودع" : "Warehouse", r => isRtl ? r.WarehouseNameAr : r.WarehouseNameEn),
            new(isRtl ? "نوع الدفع" : "Payment Type", r => r.PaymentType.ToString()),
            new(isRtl ? "البضاعة" : "Goods Net", r => r.NetGoodsTotal),
            new(isRtl ? "المصاريف" : "Expenses", r => r.TotalExpenses),
            new(isRtl ? "الضريبة" : "Tax", r => r.TaxAmount),
            new(isRtl ? "الإجمالي" : "Grand Total", r => r.GrandTotal),
            new(isRtl ? "المسدد" : "Paid", r => r.PaidAmount),
            new(isRtl ? "المتبقي" : "Remaining", r => r.RemainingAmount),
            new(isRtl ? "حالة السداد" : "Payment Status", r => r.PaymentStatus)
        };

        var purchXl = excelService.ExportReport(purchasesHeader, "Purchase_Invoices", purchRows, purchCols);
        using (var ms = new MemoryStream(purchXl.Content))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var hRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == (isRtl ? "رقم الفاتورة" : "Invoice #"));
            var dRow = ws.Row(hRow.RowNumber() + 1);
            Assert.Equal(10, (int)dRow.Cell(4).GetDouble());
            Assert.Equal("Credit", dRow.Cell(6).GetString());
        }

        var purchPdf = pdfService.ExportReport(purchasesHeader, "Purchase_Invoices", isRtl, purchRows, purchCols);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(purchPdf.Content, 0, 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportCustomerFlatStatementPdf_SingleAndMultiItemDocuments_GeneratesValidPdf(bool isRtl)
    {
        var pdfService = new QuestPdfExportService();
        var rows = new List<StatementFlatRowDto>
        {
            new(StatementRowType.OpeningBalance, null, null, DateTimeOffset.UtcNow.AddDays(-10), "OpeningBalance",
                "الرصيد الافتتاحي", "Opening Balance", false, BalanceAfter: 500m, RefundBalanceAfter: 100m),
            new(StatementRowType.Item, 1, "SI-2026-001", DateTimeOffset.UtcNow.AddDays(-5), "SalesInvoice",
                "فاتورة مبيعات", "Sales Invoice", false,
                ProductCode: "P-01",
                ProductNameAr: "صنف طويل جداً لاختبار التفاف النص على سطرين داخل ملف كشف الحساب PDF بدون تجاوز عرض العمود",
                ProductNameEn: "Very Long Product Name Used To Verify Two Line Wrapping Inside Customer Statement PDF Export",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 2m, UnitPrice: 1000m, LineDiscountAmount: 100m, LineTaxAmount: 0m, LineTotal: 1900m),
            new(StatementRowType.Item, 1, "SI-2026-001", DateTimeOffset.UtcNow.AddDays(-5), "SalesInvoice",
                "فاتورة مبيعات", "Sales Invoice", false,
                ProductCode: "P-02", ProductNameAr: "صنف ب", ProductNameEn: "Product B",
                UnitNameAr: "كرتونة", UnitNameEn: "Box",
                Quantity: 1m, UnitPrice: 1500m, LineDiscountAmount: 0m, LineTaxAmount: 0m, LineTotal: 1500m),
            new(StatementRowType.DocumentTotal, 1, "SI-2026-001", DateTimeOffset.UtcNow.AddDays(-5), "SalesInvoice",
                "إجمالي فاتورة مبيعات", "Sales Invoice Total", false,
                HeaderDiscountAmount: 200m, DocumentTaxAmount: 0m,
                DocumentTotal: 3200m, Debit: 3200m, Credit: 0m, BalanceAfter: 3700m, RefundBalanceAfter: 100m),
            new(StatementRowType.Transaction, 2, "RC-2026-001", DateTimeOffset.UtcNow.AddDays(-3), "CustomerCollection",
                "تحصيل عميل", "Customer Collection", false,
                DocumentTotal: 1000m, Debit: 0m, Credit: 1000m, BalanceAfter: 2700m, RefundBalanceAfter: 100m),
            new(StatementRowType.Item, 3, "SR-2026-001", DateTimeOffset.UtcNow.AddDays(-1), "SalesReturn",
                "مرتجع مبيعات", "Sales Return", false,
                ProductCode: "P-01", ProductNameAr: "صنف أ", ProductNameEn: "Product A",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 1m, UnitPrice: 1000m, LineDiscountAmount: 0m, LineTaxAmount: 140m, LineTotal: 1140m),
            new(StatementRowType.DocumentTotal, 3, "SR-2026-001", DateTimeOffset.UtcNow.AddDays(-1), "SalesReturn",
                "إجمالي مرتجع مبيعات", "Sales Return Total", false,
                DocumentTaxAmount: 140m,
                DocumentTotal: 1000m, Debit: 0m, Credit: 1000m, BalanceAfter: 2700m, RefundBalanceAfter: 1100m),
            new(StatementRowType.ClosingBalance, null, null, DateTimeOffset.UtcNow, "ClosingBalance",
                "الرصيد الختامي", "Closing Balance", false, BalanceAfter: 2700m, RefundBalanceAfter: 1100m)
        };

        var model = new CustomerFlatStatementPdfModel(
            Title: isRtl ? "كشف حساب العميل" : "Customer Statement of Account",
            CustomerDisplay: isRtl ? "C-005 - عميل تجريبي" : "C-005 - Sample Customer",
            PeriodDisplay: "2026-12-01 → 2026-12-31",
            OpeningReceivableBalance: 500m,
            OpeningRefundPayableBalance: 100m,
            ClosingReceivableBalance: 2700m,
            ClosingRefundPayableBalance: 1100m,
            Rows: rows);

        var file = pdfService.ExportCustomerFlatStatementPdf(model, isRtl);

        Assert.Equal("application/pdf", file.ContentType);
        Assert.True(file.Content.Length > 2000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(file.Content, 0, 4));
    }

    [Fact]
    public void ExportCustomerFlatStatementPdf_ManyItems_GeneratesMultiPageValidPdf()
    {
        var pdfService = new QuestPdfExportService();
        var rows = new List<StatementFlatRowDto>
        {
            new(StatementRowType.OpeningBalance, null, null, DateTimeOffset.UtcNow.AddDays(-30), "OpeningBalance",
                "الرصيد الافتتاحي", "Opening Balance", false, BalanceAfter: 0m, RefundBalanceAfter: 0m)
        };
        for (var i = 1; i <= 55; i++)
        {
            rows.Add(new(StatementRowType.Item, 10, "SI-2026-MULTI", DateTimeOffset.UtcNow.AddDays(-1), "SalesInvoice",
                "فاتورة مبيعات", "Sales Invoice", false,
                ProductCode: $"P-{i:000}", ProductNameAr: $"صنف رقم {i}", ProductNameEn: $"Product Item {i}",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 1m, UnitPrice: 100m, LineDiscountAmount: 0m, LineTaxAmount: 0m, LineTotal: 100m));
        }
        rows.Add(new(StatementRowType.DocumentTotal, 10, "SI-2026-MULTI", DateTimeOffset.UtcNow.AddDays(-1), "SalesInvoice",
            "إجمالي فاتورة مبيعات", "Sales Invoice Total", false,
            DocumentTotal: 5500m, Debit: 5500m, Credit: 0m, BalanceAfter: 5500m, RefundBalanceAfter: 0m));
        rows.Add(new(StatementRowType.ClosingBalance, null, null, DateTimeOffset.UtcNow, "ClosingBalance",
            "الرصيد الختامي", "Closing Balance", false, BalanceAfter: 5500m, RefundBalanceAfter: 0m));

        var model = new CustomerFlatStatementPdfModel(
            Title: "كشف حساب العميل",
            CustomerDisplay: "C-009 - متعدد الصفحات",
            PeriodDisplay: "2026-12-01 → 2026-12-31",
            OpeningReceivableBalance: 0m,
            OpeningRefundPayableBalance: 0m,
            ClosingReceivableBalance: 5500m,
            ClosingRefundPayableBalance: 0m,
            Rows: rows);

        var file = pdfService.ExportCustomerFlatStatementPdf(model, isRtl: true);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(file.Content, 0, 4));
        Assert.True(file.Content.Length > 5000);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportCustomerFlatStatementExcel_Structure_NumericCells_Grouping_AndNoDoubleCounting(bool isArabic)
    {
        var excelService = new ClosedXmlExcelExportService();
        var rows = new List<StatementFlatRowDto>
        {
            new(StatementRowType.OpeningBalance, null, null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), "OpeningBalance",
                "الرصيد الافتتاحي", "Opening Balance", false, BalanceAfter: 500m, RefundBalanceAfter: 100m),
            new(StatementRowType.Item, 1, "SI-2026-001", new DateTimeOffset(2026, 12, 10, 10, 30, 0, TimeSpan.Zero), "SalesInvoice",
                "فاتورة مبيعات", "Sales Invoice", false,
                ProductCode: "P-01",
                ProductNameAr: "صنف طويل جداً لاختبار التفاف النص الكامل داخل ملف الإكسل بدون أي اقتطاع",
                ProductNameEn: "Very Long Product Name Used To Verify Full Wrapping Inside Excel Without Truncation",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 2.5m, UnitPrice: 1000m, LineDiscountAmount: 100m, LineTaxAmount: 0m, LineTotal: 2400m),
            new(StatementRowType.Item, 1, "SI-2026-001", new DateTimeOffset(2026, 12, 10, 10, 30, 0, TimeSpan.Zero), "SalesInvoice",
                "فاتورة مبيعات", "Sales Invoice", false,
                ProductCode: "P-02", ProductNameAr: "صنف ب", ProductNameEn: "Product B",
                UnitNameAr: "كرتونة", UnitNameEn: "Box",
                Quantity: 1m, UnitPrice: 1000m, LineDiscountAmount: 0m, LineTaxAmount: 0m, LineTotal: 1000m),
            new(StatementRowType.DocumentTotal, 1, "SI-2026-001", new DateTimeOffset(2026, 12, 10, 10, 30, 0, TimeSpan.Zero), "SalesInvoice",
                "إجمالي فاتورة مبيعات", "Sales Invoice Total", false,
                HeaderDiscountAmount: 200m, DocumentTaxAmount: 0m,
                DocumentTotal: 3200m, Debit: 3200m, Credit: 0m, BalanceAfter: 3700m, RefundBalanceAfter: 100m, Notes: "Credit invoice"),
            new(StatementRowType.Transaction, 2, "RC-2026-001", new DateTimeOffset(2026, 12, 11, 9, 15, 0, TimeSpan.Zero), "CustomerCollection",
                "تحصيل عميل", "Customer Collection", false,
                DocumentTotal: 1000m, Debit: 0m, Credit: 1000m, BalanceAfter: 2700m, RefundBalanceAfter: 100m, Notes: "Cash receipt"),
            new(StatementRowType.Item, 3, "SR-2026-001", new DateTimeOffset(2026, 12, 12, 14, 0, 0, TimeSpan.Zero), "SalesReturn",
                "مرتجع مبيعات", "Sales Return", false,
                ProductCode: "P-01", ProductNameAr: "صنف أ", ProductNameEn: "Product A",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 1m, UnitPrice: 1000m, LineDiscountAmount: 0m, LineTaxAmount: 140m, LineTotal: 1140m),
            new(StatementRowType.DocumentTotal, 3, "SR-2026-001", new DateTimeOffset(2026, 12, 12, 14, 0, 0, TimeSpan.Zero), "SalesReturn",
                "إجمالي مرتجع مبيعات", "Sales Return Total", false,
                DocumentTaxAmount: 140m,
                DocumentTotal: 1000m, Debit: 0m, Credit: 1000m, BalanceAfter: 2700m, RefundBalanceAfter: 1100m),
            new(StatementRowType.ClosingBalance, null, null, new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero), "ClosingBalance",
                "الرصيد الختامي", "Closing Balance", false, BalanceAfter: 2700m, RefundBalanceAfter: 1100m)
        };

        var model = new CustomerFlatStatementExcelModel(
            Title: isArabic ? "كشف حساب العميل" : "Customer Statement of Account",
            CustomerDisplay: isArabic ? "C-005 - حسين غنيم" : "C-005 - Hussein Ghoneim",
            PeriodDisplay: "2026-12-01 → 2026-12-31",
            OpeningReceivableBalance: 500m,
            OpeningRefundPayableBalance: 100m,
            ClosingReceivableBalance: 2700m,
            ClosingRefundPayableBalance: 1100m,
            Rows: rows);

        var file = excelService.ExportCustomerFlatStatementExcel(model, isArabic);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);

        using var ms = new MemoryStream(file.Content);
        using var wb = new XLWorkbook(ms);
        Assert.Single(wb.Worksheets);
        var ws = wb.Worksheet(1);
        Assert.Equal(isArabic, ws.RightToLeft);
        Assert.Equal(15, ws.LastColumnUsed()!.ColumnNumber());

        // 3 merged group headers on row 4
        Assert.Equal(isArabic ? "بيانات المستند" : "Document Information", ws.Cell(4, 1).GetString());
        Assert.Equal(isArabic ? "تفاصيل الصنف" : "Item Details", ws.Cell(4, 5).GetString());
        Assert.Equal(isArabic ? "الملخص المالي" : "Financial Summary", ws.Cell(4, 12).GetString());
        Assert.Equal(isArabic ? "الوحدة" : "Unit", ws.Cell(5, 6).GetString());
        Assert.Equal(isArabic ? "مستحق للعميل" : "Refund Due", ws.Cell(5, 15).GetString());

        // Freeze panes below row 5 header
        Assert.Equal(5, ws.SheetView.SplitRow);

        // Item row 7 has wrapped full product name, numeric Qty/Price/Total, and EMPTY financial cols 12..15
        Assert.True(ws.Cell(7, 5).Style.Alignment.WrapText);
        Assert.Equal(XLDataType.Number, ws.Cell(7, 7).DataType);
        Assert.Equal(2.5, ws.Cell(7, 7).GetDouble());
        Assert.Equal("#,##0.####", ws.Cell(7, 7).Style.NumberFormat.Format);
        Assert.Equal(XLDataType.Number, ws.Cell(7, 8).DataType);
        Assert.Equal("#,##0.00", ws.Cell(7, 8).Style.NumberFormat.Format);
        Assert.True(ws.Cell(7, 12).IsEmpty());
        Assert.True(ws.Cell(7, 13).IsEmpty());
        Assert.True(ws.Cell(7, 14).IsEmpty());
        Assert.True(ws.Cell(7, 15).IsEmpty());

        // DocumentTotal row 9 preserves authoritative 3,200.00 (NOT 3,400.00) and Notes inside Description
        Assert.Equal(3200.0, ws.Cell(9, 11).GetDouble());
        Assert.Contains("Credit invoice", ws.Cell(9, 4).GetString());
        Assert.True(ws.Cell(9, 12).Style.Font.Bold);

        // Zero double counting across entire sheet
        var sumDebit = 0m;
        var sumCredit = 0m;
        for (var r = 6; r <= ws.LastRowUsed()!.RowNumber(); r++)
        {
            if (ws.Cell(r, 12).DataType == XLDataType.Number) sumDebit += (decimal)ws.Cell(r, 12).GetDouble();
            if (ws.Cell(r, 13).DataType == XLDataType.Number) sumCredit += (decimal)ws.Cell(r, 13).GetDouble();
        }
        Assert.Equal(3200m, sumDebit);
        Assert.Equal(2000m, sumCredit);

        // Closing balance row 13 keeps Receivable (2700) and Refund Due (1100) strictly separate
        Assert.Equal(2700.0, ws.Cell(13, 14).GetDouble());
        Assert.Equal(1100.0, ws.Cell(13, 15).GetDouble());
        Assert.True(ws.Cell(13, 14).Style.Font.Bold);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportSupplierFlatStatementPdf_SingleAndMultiItemDocuments_GeneratesValidPdf(bool isRtl)
    {
        var pdfService = new QuestPdfExportService();
        var rows = new List<StatementFlatRowDto>
        {
            new(StatementRowType.OpeningBalance, null, null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), "OpeningBalance",
                "الرصيد الافتتاحي", "Opening Balance", false, BalanceAfter: 800m, RefundBalanceAfter: 0m),
            new(StatementRowType.Item, 1, "PI-2026-001", new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero), "PurchaseInvoice",
                "فاتورة مشتريات", "Purchase Invoice", false,
                ProductCode: "SP-01",
                ProductNameAr: "صنف توريد طويل جداً لاختبار التفاف النص الكامل داخل كشف حساب المورد PDF بدون أي اقتطاع",
                ProductNameEn: "Very Long Supplied Product Name Used To Verify Full Wrapping Inside Supplier Statement PDF Without Truncation",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 2m, UnitPrice: 500m, LineDiscountAmount: 100m, LineTaxAmount: 0m, LineTotal: 900m),
            new(StatementRowType.DocumentTotal, 1, "PI-2026-001", new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero), "PurchaseInvoice",
                "إجمالي فاتورة مشتريات", "Purchase Invoice Total", false,
                HeaderDiscountAmount: 0m, DocumentTaxAmount: 0m,
                DocumentTotal: 1700m, Debit: 0m, Credit: 1700m, BalanceAfter: 2500m, RefundBalanceAfter: 0m),
            new(StatementRowType.Transaction, 2, "SP-2026-001", new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero), "SupplierPayment",
                "دفعة مورد", "Supplier Payment", false,
                DocumentTotal: 500m, Debit: 500m, Credit: 0m, BalanceAfter: 2000m, RefundBalanceAfter: 0m),
            new(StatementRowType.Item, 3, "PR-2026-001", new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero), "PurchaseReturn",
                "مرتجع مشتريات", "Purchase Return", false,
                ProductCode: "SP-01", ProductNameAr: "صنف توريد أ", ProductNameEn: "Supplied Item A",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 1m, UnitPrice: 1000m, LineDiscountAmount: 0m, LineTaxAmount: 0m, LineTotal: 1140m),
            new(StatementRowType.DocumentTotal, 3, "PR-2026-001", new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero), "PurchaseReturn",
                "إجمالي مرتجع مشتريات", "Purchase Return Total", false,
                DocumentTaxAmount: 140m,
                DocumentTotal: 1140m, Debit: 1140m, Credit: 0m, BalanceAfter: 2000m, RefundBalanceAfter: 1140m),
            new(StatementRowType.ClosingBalance, null, null, new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero), "ClosingBalance",
                "الرصيد الختامي", "Closing Balance", false, BalanceAfter: 2000m, RefundBalanceAfter: 1140m)
        };

        var model = new SupplierFlatStatementPdfModel(
            Title: isRtl ? "كشف حساب المورد" : "Supplier Statement of Account",
            SupplierDisplay: isRtl ? "S-001 - مورد تجريبي" : "S-001 - Sample Supplier",
            PeriodDisplay: "2026-12-01 → 2026-12-31",
            OpeningPayableBalance: 800m,
            OpeningRefundReceivableBalance: 0m,
            ClosingPayableBalance: 2000m,
            ClosingRefundReceivableBalance: 1140m,
            Rows: rows);

        var file = pdfService.ExportSupplierFlatStatementPdf(model, isRtl);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.True(file.Content.Length > 2000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(file.Content, 0, 4));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExportSupplierFlatStatementExcel_Structure_NumericCells_TaxRules_AndNoDoubleCounting(bool isArabic)
    {
        var excelService = new ClosedXmlExcelExportService();
        var rows = new List<StatementFlatRowDto>
        {
            new(StatementRowType.OpeningBalance, null, null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), "OpeningBalance",
                "الرصيد الافتتاحي", "Opening Balance", false, BalanceAfter: 800m, RefundBalanceAfter: 0m),
            new(StatementRowType.Item, 1, "PI-2026-001", new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero), "PurchaseInvoice",
                "فاتورة مشتريات", "Purchase Invoice", false,
                ProductCode: "SP-01",
                ProductNameAr: "صنف توريد طويل جداً لاختبار التفاف النص الكامل داخل ملف الإكسل بدون أي اقتطاع",
                ProductNameEn: "Very Long Supplied Product Name Used To Verify Full Wrapping Inside Excel Without Truncation",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 2.25m, UnitPrice: 500m, LineDiscountAmount: 100m, LineTaxAmount: 0m, LineTotal: 1025m),
            new(StatementRowType.DocumentTotal, 1, "PI-2026-001", new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero), "PurchaseInvoice",
                "إجمالي فاتورة مشتريات", "Purchase Invoice Total", false,
                DocumentTotal: 1700m, Debit: 0m, Credit: 1700m, BalanceAfter: 2500m, RefundBalanceAfter: 0m),
            new(StatementRowType.Transaction, 2, "SP-2026-001", new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero), "SupplierPayment",
                "دفعة مورد", "Supplier Payment", false,
                DocumentTotal: 500m, Debit: 500m, Credit: 0m, BalanceAfter: 2000m, RefundBalanceAfter: 0m),
            new(StatementRowType.Item, 3, "PR-2026-001", new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero), "PurchaseReturn",
                "مرتجع مشتريات", "Purchase Return", false,
                ProductCode: "SP-01", ProductNameAr: "صنف توريد أ", ProductNameEn: "Supplied Item A",
                UnitNameAr: "قطعة", UnitNameEn: "Piece",
                Quantity: 1m, UnitPrice: 1000m, LineDiscountAmount: 0m, LineTaxAmount: 0m, LineTotal: 1140m),
            new(StatementRowType.DocumentTotal, 3, "PR-2026-001", new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero), "PurchaseReturn",
                "إجمالي مرتجع مشتريات", "Purchase Return Total", false,
                DocumentTaxAmount: 140m,
                DocumentTotal: 1140m, Debit: 1140m, Credit: 0m, BalanceAfter: 2000m, RefundBalanceAfter: 1140m),
            new(StatementRowType.ClosingBalance, null, null, new DateTimeOffset(2026, 12, 31, 23, 59, 59, TimeSpan.Zero), "ClosingBalance",
                "الرصيد الختامي", "Closing Balance", false, BalanceAfter: 2000m, RefundBalanceAfter: 1140m)
        };

        var model = new SupplierFlatStatementExcelModel(
            Title: isArabic ? "كشف حساب المورد" : "Supplier Statement of Account",
            SupplierDisplay: isArabic ? "S-001 - مورد تجريبي" : "S-001 - Sample Supplier",
            PeriodDisplay: "2026-12-01 → 2026-12-31",
            OpeningPayableBalance: 800m,
            OpeningRefundReceivableBalance: 0m,
            ClosingPayableBalance: 2000m,
            ClosingRefundReceivableBalance: 1140m,
            Rows: rows);

        var file = excelService.ExportSupplierFlatStatementExcel(model, isArabic);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);

        using var ms = new MemoryStream(file.Content);
        using var wb = new XLWorkbook(ms);
        Assert.Single(wb.Worksheets);
        var ws = wb.Worksheet(1);
        Assert.Equal(isArabic, ws.RightToLeft);
        Assert.Equal(15, ws.LastColumnUsed()!.ColumnNumber()); // No Notes column

        // 3 merged group headers on row 4
        Assert.Equal(isArabic ? "بيانات المستند" : "Document Information", ws.Cell(4, 1).GetString());
        Assert.Equal(isArabic ? "تفاصيل الصنف" : "Item Details", ws.Cell(4, 5).GetString());
        Assert.Equal(isArabic ? "الملخص المالي" : "Financial Summary", ws.Cell(4, 12).GetString());
        Assert.Equal(isArabic ? "المستحق للمورد" : "Payable Bal.", ws.Cell(5, 14).GetString());
        Assert.Equal(isArabic ? "مستحق لنا من المورد" : "Refund Rec.", ws.Cell(5, 15).GetString());
        Assert.Equal(5, ws.SheetView.SplitRow);

        // PurchaseInvoice item row 7: wrapped full name, numeric qty/price, blank financial cols 12..15
        Assert.True(ws.Cell(7, 5).Style.Alignment.WrapText);
        Assert.Equal(XLDataType.Number, ws.Cell(7, 7).DataType);
        Assert.Equal(2.25, ws.Cell(7, 7).GetDouble());
        Assert.Equal("#,##0.####", ws.Cell(7, 7).Style.NumberFormat.Format);
        Assert.Equal("#,##0.00", ws.Cell(7, 8).Style.NumberFormat.Format);
        Assert.True(ws.Cell(7, 12).IsEmpty());
        Assert.True(ws.Cell(7, 13).IsEmpty());
        Assert.True(ws.Cell(7, 14).IsEmpty());
        Assert.True(ws.Cell(7, 15).IsEmpty());

        // PurchaseReturn item row 10: tax-inclusive LineTotal 1140, blank item Tax col 10
        Assert.Equal(1140.0, ws.Cell(10, 11).GetDouble());
        Assert.True(ws.Cell(10, 10).IsEmpty());
        Assert.True(ws.Cell(10, 12).IsEmpty());

        // PurchaseReturn DocumentTotal row 11: authoritative Tax 140, Total 1140
        Assert.Equal(140.0, ws.Cell(11, 10).GetDouble());
        Assert.Equal(1140.0, ws.Cell(11, 11).GetDouble());

        // Zero double counting
        var sumDebit = 0m;
        var sumCredit = 0m;
        for (var r = 6; r <= ws.LastRowUsed()!.RowNumber(); r++)
        {
            if (ws.Cell(r, 12).DataType == XLDataType.Number) sumDebit += (decimal)ws.Cell(r, 12).GetDouble();
            if (ws.Cell(r, 13).DataType == XLDataType.Number) sumCredit += (decimal)ws.Cell(r, 13).GetDouble();
        }
        Assert.Equal(1640m, sumDebit);  // 500 + 1140
        Assert.Equal(1700m, sumCredit); // 1700

        // Closing balance row 12 keeps Payable (2000) and Refund Receivable (1140) separate
        Assert.Equal(2000.0, ws.Cell(12, 14).GetDouble());
        Assert.Equal(1140.0, ws.Cell(12, 15).GetDouble());
        Assert.True(ws.Cell(12, 14).Style.Font.Bold);
        Assert.Equal(XLPageOrientation.Landscape, ws.PageSetup.PageOrientation);
    }
}
