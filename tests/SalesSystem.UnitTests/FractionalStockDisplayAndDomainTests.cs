using ClosedXML.Excel;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Reports;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Infrastructure.Export;
using Xunit;

namespace SalesSystem.UnitTests;

public sealed class FractionalStockDisplayAndDomainTests
{
    [Theory]
    [InlineData(0, "0")]
    [InlineData(12, "12")]
    [InlineData(82.0000, "82")]
    [InlineData(1559.0000, "1,559")]
    [InlineData(12.0001, "12.0001")]
    [InlineData(897.0001, "897.0001")]
    [InlineData(1559.0002, "1,559.0002")]
    [InlineData(0.0001, "0.0001")]
    [InlineData(12.5000, "12.5")]
    public void QuantityFormatting_PreservesUpToFourDecimalsAndOmitsTrailingZeros(decimal input, string expected)
    {
        Assert.Equal(expected, QuantityFormatting.Format(input));
    }

    [Fact]
    public void DeductFractionalRemainder_RemovesOnlyExactExpectedRemainderAndPreservesAverageCost()
    {
        var balance = new StockBalance
        {
            WarehouseId = 2,
            ProductId = 1,
            StockStatus = StockStatus.Available,
            QuantityOnHand = 12.0001m
        };
        var whCost = new WarehouseProductCost
        {
            WarehouseId = 2,
            ProductId = 1,
            TotalQuantityOnHand = 12.0001m,
            AverageCost = 115.2380m
        };
        var prodCost = new ProductCost
        {
            ProductId = 1,
            TotalQuantityOnHand = 94.0001m,
            AverageCost = 115.2380m
        };

        var remainder = balance.DeductFractionalRemainder(12.0001m);
        var whUnitCost = whCost.DeductFractionalRemainder(remainder);
        var prodUnitCost = prodCost.DeductFractionalRemainder(remainder);

        Assert.Equal(0.0001m, remainder);
        Assert.Equal(12.0000m, balance.QuantityOnHand);
        Assert.Equal(12.0000m, whCost.TotalQuantityOnHand);
        Assert.Equal(94.0000m, prodCost.TotalQuantityOnHand);
        Assert.Equal(115.2380m, whUnitCost);
        Assert.Equal(115.2380m, prodUnitCost);
        Assert.Equal(115.2380m, whCost.AverageCost);
        Assert.Equal(115.2380m, prodCost.AverageCost);
    }

    [Fact]
    public void DeductFractionalRemainder_RejectsWholeIntegerOrUnexpectedBalances()
    {
        var wholeBalance = new StockBalance { QuantityOnHand = 12.0000m };
        Assert.Throws<DomainException>(() => wholeBalance.DeductFractionalRemainder(12.0000m));
        Assert.Throws<DomainException>(() => wholeBalance.DeductFractionalRemainder(12.0001m));

        var unexpectedBalance = new StockBalance { QuantityOnHand = 12.0002m };
        Assert.Throws<DomainException>(() => unexpectedBalance.DeductFractionalRemainder(12.0001m));

        var prodCost = new ProductCost { TotalQuantityOnHand = 94.0001m, AverageCost = 115.2380m };
        Assert.Throws<DomainException>(() => prodCost.DeductFractionalRemainder(0m));
        Assert.Throws<DomainException>(() => prodCost.DeductFractionalRemainder(1m));
        Assert.Throws<DomainException>(() => prodCost.DeductFractionalRemainder(0.0002m));
        Assert.Throws<DomainException>(() => prodCost.ApplyOutbound(0.0001m));
        Assert.Throws<DomainException>(() => prodCost.ApplyInbound(0.0001m, 50m));
    }

    [Fact]
    public void InventoryExports_PreserveFractionalPrecisionAndMonetaryTwoDecimalFormat()
    {
        var excelService = new ClosedXmlExcelExportService();
        var pdfService = new QuestPdfExportService();

        var summaryCards = new List<ReportSummaryCard>
        {
            new("Available Stock Value", 418809.18m.ToString("N2")),
            new("Available Quantity", QuantityFormatting.Format(1559.0002m))
        };
        var header = new ReportExportHeader("جرد", "Inventory", "Co.", SummaryCards: summaryCards);

        IReadOnlyList<InventoryReportRowDto> rows =
        [
            new(2, "سيارة رامي", "Ramy's Car", WarehouseType.SubWarehouse, 1, "15987", "منتج 1", "Prod 1",
                "تصنيف", "Cat", "زجاجة", "bottle", 12.0001m, 0m, 0m, 12.0001m, 115.2380m, 1382.8675m, 1382.8675m),
            new(1, "العجيزي", "Main", WarehouseType.Main, 3, "02369", "منتج 3", "Prod 3",
                "تصنيف", "Cat", "زجاجة", "bottle", 497.0000m, 0m, 0m, 497.0000m, 440.4959m, 218926.4623m, 218926.4623m)
        ];

        var xlCols = new List<ExportColumn<InventoryReportRowDto>>
        {
            new("Code", r => r.ProductCode),
            new("Available Qty", r => r.AvailableQuantity),
            new("Stock Value", r => r.StockValue)
        };
        var xl = excelService.ExportReport(header, "Inv", rows, xlCols);
        using (var ms = new MemoryStream(xl.Content))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal("418,809.18", ws.Cell(6, 1).GetFormattedString());
            Assert.Equal("1,559.0002", ws.Cell(6, 2).GetFormattedString());
            var headerRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Code").RowNumber();
            Assert.Equal(12.0001m, (decimal)ws.Cell(headerRow + 1, 2).GetDouble());
            Assert.Equal("497", ws.Cell(headerRow + 2, 2).GetFormattedString());
        }

        var pdfCols = new List<ExportColumn<InventoryReportRowDto>>
        {
            new("Code", r => r.ProductCode),
            new("Available", r => QuantityFormatting.Format(r.AvailableQuantity)),
            new("Stock Value", r => r.StockValue.ToString("N2"))
        };
        var pdf = pdfService.ExportReport(header, "Inv", isRtl: false, rows, pdfCols);
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.True(pdf.Content.Length > 1000);

        var docModel = new DocumentPdfModel(
            CompanyHeader: new ReportExportHeader("Inv", "Inv", "Co."),
            Header: new DocumentHeaderInfo("إذن", "GRN-1", new DateOnly(2026, 11, 15), "Approved", WarehouseName: "Wh"),
            Lines: [new DocumentLineItem(1, "15987", "Prod 1", "bottle", 100.0001m, 50m, 0m, 5000.01m)],
            Summary: new DocumentFinancialSummary(5000.01m, 0m, 5000.01m, 0m, 0m, 0m, 5000.01m));
        var docPdf = pdfService.ExportDocumentPdf(docModel, isRtl: false);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(docPdf.Content, 0, 4));
    }

    [Fact]
    public void ExportDashboardExcel_FormatsRiskQuantitiesWithoutTrailingZerosWhilePreservingMoney()
    {
        var excelService = new ClosedXmlExcelExportService();
        var header = new ReportExportHeader("لوحة التحكم", "Period: 2026", "Co.");

        var analytics = new DashboardAnalyticsDto(
            Filter: new AnalyticsFilterRequest(),
            Kpis: new DashboardKpisDto(
                1000m, 1000m, 0m, 500m, 500m, 50m, 100m, 400m, 40m,
                200m, 100m, 418809.19m, 5000m, 0m, 5000m, 5,
                new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            MonthlyTrends: [],
            TopRepresentatives: [],
            TopCustomers: [],
            TopProducts: [],
            LowPerformingProducts: [],
            CategorySales: [],
            WarehouseSales: [],
            ExpenseBreakdown: [],
            InventoryAnalysis: new InventoryAnalysisDto(
                TotalInventoryValue: 418809.19m,
                TotalItemsCount: 3,
                AvailableQuantity: 1559.0002m,
                DamagedQuantity: 1.0001m,
                DamagedValue: 100.00m,
                ExpiredQuantity: 5.0000m,
                ExpiredValue: 250.00m,
                NearExpiryQuantity: 0m,
                NearExpiryValue: 0m,
                SlowMovingItemsCount: 0,
                SlowMovingStockValue: 0m,
                StockTurnoverRatio: 1.5m,
                DaysSalesOfInventory: 20m,
                SlowMovingProducts: [],
                NearExpiryBatches: []),
            CustomerCreditRisk: new CustomerCreditRiskDto(0m, 0m, 0m, 0m, 0, 0, []));

        var file = excelService.ExportDashboardExcel(header, analytics);
        using var ms = new MemoryStream(file.Content);
        using var wb = new XLWorkbook(ms);
        var wsRisk = wb.Worksheet("Operational Health");

        static string ValueForLabel(IXLWorksheet ws, string label) =>
            ws.RowsUsed().First(r => r.Cell(1).GetString() == label).Cell(2).GetFormattedString();

        Assert.Equal("1559.0002", ValueForLabel(wsRisk, "Available Qty"));
        Assert.Equal("1.0001 (100.00)", ValueForLabel(wsRisk, "Damaged Qty / Value"));
        Assert.Equal("5 (250.00)", ValueForLabel(wsRisk, "Expired Qty / Value"));
        Assert.Equal("0 (0.00)", ValueForLabel(wsRisk, "Near Expiry Qty / Value"));
    }
}
