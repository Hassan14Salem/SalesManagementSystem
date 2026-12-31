using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;

namespace SalesSystem.Infrastructure.Export;

public sealed class ClosedXmlExcelExportService : IExcelExportService
{
    public ExportFileResponse Export<T>(
        string sheetName,
        string fileNamePrefix,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns)
    {
        using var workbook = new XLWorkbook();
        var safeSheetName = SanitizeWorksheetName(sheetName);
        var worksheet = workbook.Worksheets.Add(safeSheetName);

        for (var col = 0; col < columns.Count; col++)
        {
            var cell = worksheet.Cell(1, col + 1);
            cell.Value = columns[col].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }

        for (var rowIdx = 0; rowIdx < rows.Count; rowIdx++)
        {
            var item = rows[rowIdx];
            for (var col = 0; col < columns.Count; col++)
            {
                var value = columns[col].ValueSelector(item);
                worksheet.Cell(rowIdx + 2, col + 1).Value = value switch
                {
                    null => string.Empty,
                    decimal d => d,
                    int i => i,
                    long l => l,
                    double dbl => dbl,
                    bool b => b,
                    DateTime dt => dt,
                    DateTimeOffset dto => dto.DateTime,
                    _ => value.ToString() ?? string.Empty
                };
            }
        }

        worksheet.Columns().AdjustToContents(1, Math.Min(rows.Count + 1, 200));

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        return new ExportFileResponse(
            $"{fileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ms.ToArray());
    }

    public ExportFileResponse ExportReport<T>(
        ReportExportHeader header,
        string fileNamePrefix,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns)
    {
        using var workbook = new XLWorkbook();
        var safeSheetName = SanitizeWorksheetName(header.Title);
        var worksheet = workbook.Worksheets.Add(safeSheetName);

        var curRow = 1;
        if (!string.IsNullOrWhiteSpace(header.CompanyName))
        {
            worksheet.Cell(curRow, 1).Value = header.CompanyName;
            worksheet.Cell(curRow, 1).Style.Font.Bold = true;
            worksheet.Cell(curRow, 1).Style.Font.FontSize = 14;
            worksheet.Cell(curRow, 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
            curRow++;
        }

        worksheet.Cell(curRow, 1).Value = header.Title;
        worksheet.Cell(curRow, 1).Style.Font.Bold = true;
        worksheet.Cell(curRow, 1).Style.Font.FontSize = 12;
        curRow++;

        if (!string.IsNullOrWhiteSpace(header.Subtitle))
        {
            worksheet.Cell(curRow, 1).Value = header.Subtitle;
            worksheet.Cell(curRow, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");
            worksheet.Cell(curRow, 1).Style.Font.FontSize = 9;
            curRow++;
        }

        curRow++; // blank row

        if (header.SummaryCards != null && header.SummaryCards.Count > 0)
        {
            const int cardsPerRow = 6;
            var chunks = header.SummaryCards.Count > 8
                ? header.SummaryCards.Chunk(cardsPerRow)
                : new[] { header.SummaryCards.ToArray() };

            foreach (var chunk in chunks)
            {
                var cardCol = 1;
                foreach (var card in chunk)
                {
                    worksheet.Cell(curRow, cardCol).Value = card.Label;
                    worksheet.Cell(curRow, cardCol).Style.Font.Bold = true;
                    worksheet.Cell(curRow, cardCol).Style.Font.FontSize = 9;
                    worksheet.Cell(curRow, cardCol).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");

                    worksheet.Cell(curRow + 1, cardCol).Value = card.Value;
                    worksheet.Cell(curRow + 1, cardCol).Style.Font.Bold = true;
                    worksheet.Cell(curRow + 1, cardCol).Style.Font.FontSize = 11;
                    worksheet.Cell(curRow + 1, cardCol).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                    worksheet.Cell(curRow + 1, cardCol).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
                    cardCol++;
                }
                curRow += 2;
            }
            curRow += 1;
        }

        var headerRow = curRow;
        for (var col = 0; col < columns.Count; col++)
        {
            var cell = worksheet.Cell(headerRow, col + 1);
            cell.Value = columns[col].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }

        for (var rowIdx = 0; rowIdx < rows.Count; rowIdx++)
        {
            var item = rows[rowIdx];
            for (var col = 0; col < columns.Count; col++)
            {
                var value = columns[col].ValueSelector(item);
                worksheet.Cell(headerRow + 1 + rowIdx, col + 1).Value = value switch
                {
                    null => string.Empty,
                    decimal d => d,
                    int i => i,
                    long l => l,
                    double dbl => dbl,
                    bool b => b,
                    DateTime dt => dt,
                    DateTimeOffset dto => dto.DateTime,
                    DateOnly doVal => doVal.ToString("yyyy-MM-dd"),
                    _ => value.ToString() ?? string.Empty
                };
            }
        }

        worksheet.Columns().AdjustToContents(1, Math.Min(rows.Count + headerRow, 250));

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        return new ExportFileResponse(
            $"{fileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ms.ToArray());
    }

    public ExportFileResponse ExportDashboardExcel(
        ReportExportHeader header,
        DashboardAnalyticsDto analytics)
    {
        using var workbook = new XLWorkbook();

        // Sheet 1: Executive Summary
        var wsSummary = workbook.Worksheets.Add("Executive Summary");
        var row = 1;
        if (!string.IsNullOrWhiteSpace(header.CompanyName))
        {
            wsSummary.Cell(row, 1).Value = header.CompanyName;
            wsSummary.Cell(row, 1).Style.Font.Bold = true;
            wsSummary.Cell(row, 1).Style.Font.FontSize = 14;
            wsSummary.Cell(row, 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
            row++;
        }
        wsSummary.Cell(row, 1).Value = header.Title;
        wsSummary.Cell(row, 1).Style.Font.Bold = true;
        wsSummary.Cell(row, 1).Style.Font.FontSize = 12;
        row++;
        if (!string.IsNullOrWhiteSpace(header.Subtitle))
        {
            wsSummary.Cell(row, 1).Value = header.Subtitle;
            wsSummary.Cell(row, 1).Style.Font.FontColor = XLColor.FromHtml("#64748B");
            row++;
        }
        row++;

        // KPI Cards Block (2 rows of 4 cards)
        var k = analytics.Kpis;
        var hasWarehouseFilter = analytics.Filter.WarehouseId.HasValue;
        var kpis = new (string Label, decimal Val)[]
        {
            ("Net Sales", k.TotalSales),
            ("Gross Profit", k.GrossProfit),
            (hasWarehouseFilter ? "Operating Expenses (Company-Wide)" : "Operating Expenses", k.OperatingExpenses),
            (hasWarehouseFilter ? "Net Profit (Wh. GP - Company Exp.)" : "Net Profit", k.NetProfit),
            ("Customer Receivables", k.CustomerReceivables),
            ("Supplier Payables", k.SupplierPayables),
            ("Inventory Value", k.InventoryValue),
            ("Total Liquidity", k.TotalLiquidity)
        };

        for (var i = 0; i < 4; i++)
        {
            var c = kpis[i];
            wsSummary.Cell(row, i + 1).Value = c.Label;
            wsSummary.Cell(row, i + 1).Style.Font.Bold = true;
            wsSummary.Cell(row, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            wsSummary.Cell(row + 1, i + 1).Value = c.Val;
            wsSummary.Cell(row + 1, i + 1).Style.Font.Bold = true;
            wsSummary.Cell(row + 1, i + 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
            wsSummary.Cell(row + 1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }
        row += 3;
        for (var i = 0; i < 4; i++)
        {
            var c = kpis[i + 4];
            wsSummary.Cell(row, i + 1).Value = c.Label;
            wsSummary.Cell(row, i + 1).Style.Font.Bold = true;
            wsSummary.Cell(row, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            wsSummary.Cell(row + 1, i + 1).Value = c.Val;
            wsSummary.Cell(row + 1, i + 1).Style.Font.Bold = true;
            wsSummary.Cell(row + 1, i + 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
            wsSummary.Cell(row + 1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }
        row += 3;
        var collectionKpis = new (string Label, decimal Val)[]
        {
            ("Assigned Rep Collections", k.AssignedCollections),
            ("Unassigned Collections", k.UnassignedCollections),
            ("Company-Wide Collections", k.TotalCollections)
        };
        for (var i = 0; i < collectionKpis.Length; i++)
        {
            var c = collectionKpis[i];
            wsSummary.Cell(row, i + 1).Value = c.Label;
            wsSummary.Cell(row, i + 1).Style.Font.Bold = true;
            wsSummary.Cell(row, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            wsSummary.Cell(row + 1, i + 1).Value = c.Val;
            wsSummary.Cell(row + 1, i + 1).Style.Font.Bold = true;
            wsSummary.Cell(row + 1, i + 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
            wsSummary.Cell(row + 1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
        }
        row += 3;

        // Monthly Trends Table
        wsSummary.Cell(row, 1).Value = "Monthly Trends";
        wsSummary.Cell(row, 1).Style.Font.Bold = true;
        wsSummary.Cell(row, 1).Style.Font.FontSize = 11;
        row++;

        var trendHeaders = new[] { "Month", "Sales", "Purchases", "COGS", "Gross Profit", "Expenses", "Net Profit" };
        for (var col = 0; col < trendHeaders.Length; col++)
        {
            var cell = wsSummary.Cell(row, col + 1);
            cell.Value = trendHeaders[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }
        row++;

        foreach (var m in analytics.MonthlyTrends)
        {
            wsSummary.Cell(row, 1).Value = m.MonthKey;
            wsSummary.Cell(row, 2).Value = m.SalesAmount;
            wsSummary.Cell(row, 3).Value = m.PurchasesAmount;
            wsSummary.Cell(row, 4).Value = m.CostOfGoodsSold;
            wsSummary.Cell(row, 5).Value = m.GrossProfit;
            wsSummary.Cell(row, 6).Value = m.OperatingExpenses;
            wsSummary.Cell(row, 7).Value = m.NetProfit;
            row++;
        }
        row++;

        // Category Breakdown
        wsSummary.Cell(row, 1).Value = "Sales by Category";
        wsSummary.Cell(row, 1).Style.Font.Bold = true;
        wsSummary.Cell(row, 1).Style.Font.FontSize = 11;
        row++;

        var catHeaders = new[] { "Category", "Sales", "COGS", "Gross Profit", "Margin %", "Share %" };
        for (var col = 0; col < catHeaders.Length; col++)
        {
            var cell = wsSummary.Cell(row, col + 1);
            cell.Value = catHeaders[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        }
        row++;

        foreach (var cat in analytics.CategorySales)
        {
            wsSummary.Cell(row, 1).Value = cat.CategoryNameEn;
            wsSummary.Cell(row, 2).Value = cat.SalesValue;
            wsSummary.Cell(row, 3).Value = cat.CostOfGoodsSold;
            wsSummary.Cell(row, 4).Value = cat.GrossProfit;
            wsSummary.Cell(row, 5).Value = cat.ProfitMarginPercentage;
            wsSummary.Cell(row, 6).Value = cat.ContributionPercentage;
            row++;
        }
        row++;

        // Expense Breakdown
        wsSummary.Cell(row, 1).Value = "Operating Expenses by Category";
        wsSummary.Cell(row, 1).Style.Font.Bold = true;
        wsSummary.Cell(row, 1).Style.Font.FontSize = 11;
        row++;

        var expHeaders = new[] { "Category", "Total Amount", "Count", "Share %" };
        for (var col = 0; col < expHeaders.Length; col++)
        {
            var cell = wsSummary.Cell(row, col + 1);
            cell.Value = expHeaders[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        }
        row++;

        foreach (var exp in analytics.ExpenseBreakdown)
        {
            wsSummary.Cell(row, 1).Value = exp.CategoryNameEn;
            wsSummary.Cell(row, 2).Value = exp.TotalAmount;
            wsSummary.Cell(row, 3).Value = exp.ExpensesCount;
            wsSummary.Cell(row, 4).Value = exp.ContributionPercentage;
            row++;
        }

        wsSummary.Columns().AdjustToContents(1, 200);

        // Sheet 2: Top Performers
        var wsTop = workbook.Worksheets.Add("Top Performers");
        var topRow = 1;

        // Top Representatives
        wsTop.Cell(topRow, 1).Value = "Top Representatives";
        wsTop.Cell(topRow, 1).Style.Font.Bold = true;
        wsTop.Cell(topRow, 1).Style.Font.FontSize = 12;
        topRow++;

        var repHeaders = new[] { "Code", "Name", "Invoices", "Sales", "Collections", "Returns", "Receivables", "Share %" };
        for (var col = 0; col < repHeaders.Length; col++)
        {
            var cell = wsTop.Cell(topRow, col + 1);
            cell.Value = repHeaders[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        }
        topRow++;

        foreach (var r in analytics.TopRepresentatives)
        {
            wsTop.Cell(topRow, 1).Value = r.RepresentativeCode;
            wsTop.Cell(topRow, 2).Value = r.RepresentativeNameEn;
            wsTop.Cell(topRow, 3).Value = r.InvoicesCount;
            wsTop.Cell(topRow, 4).Value = r.SalesAmount;
            wsTop.Cell(topRow, 5).Value = r.CollectionsAmount;
            wsTop.Cell(topRow, 6).Value = r.ReturnsAmount;
            wsTop.Cell(topRow, 7).Value = r.CustomerReceivables;
            wsTop.Cell(topRow, 8).Value = r.ContributionPercentage;
            topRow++;
        }
        topRow += 2;

        // Top Customers
        wsTop.Cell(topRow, 1).Value = "Top Customers";
        wsTop.Cell(topRow, 1).Style.Font.Bold = true;
        wsTop.Cell(topRow, 1).Style.Font.FontSize = 12;
        topRow++;

        var custHeaders = new[] { "Code", "Name", "Invoices", "Sales", "Avg Order", "Receivable", "Credit Limit", "% Utilized", "Class", "Share %" };
        for (var col = 0; col < custHeaders.Length; col++)
        {
            var cell = wsTop.Cell(topRow, col + 1);
            cell.Value = custHeaders[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        }
        topRow++;

        foreach (var c in analytics.TopCustomers)
        {
            wsTop.Cell(topRow, 1).Value = c.CustomerCode;
            wsTop.Cell(topRow, 2).Value = c.CustomerNameEn;
            wsTop.Cell(topRow, 3).Value = c.InvoicesCount;
            wsTop.Cell(topRow, 4).Value = c.SalesAmount;
            wsTop.Cell(topRow, 5).Value = c.AverageInvoiceValue;
            wsTop.Cell(topRow, 6).Value = c.CurrentReceivable;
            wsTop.Cell(topRow, 7).Value = c.CreditLimit;
            wsTop.Cell(topRow, 8).Value = c.CreditUtilizationPercentage;
            wsTop.Cell(topRow, 9).Value = c.AbcClassification;
            wsTop.Cell(topRow, 10).Value = c.ContributionPercentage;
            topRow++;
        }
        topRow += 2;

        // Top Products
        wsTop.Cell(topRow, 1).Value = "Top Products";
        wsTop.Cell(topRow, 1).Style.Font.Bold = true;
        wsTop.Cell(topRow, 1).Style.Font.FontSize = 12;
        topRow++;

        var prodHeaders = new[] { "Rank", "Code", "Name", "Category", "Qty Sold", "Sales Value", "Cost", "Gross Profit", "Margin %" };
        for (var col = 0; col < prodHeaders.Length; col++)
        {
            var cell = wsTop.Cell(topRow, col + 1);
            cell.Value = prodHeaders[col];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
        }
        topRow++;

        foreach (var p in analytics.TopProducts)
        {
            wsTop.Cell(topRow, 1).Value = p.Ranking;
            wsTop.Cell(topRow, 2).Value = p.ProductCode;
            wsTop.Cell(topRow, 3).Value = p.ProductNameEn;
            wsTop.Cell(topRow, 4).Value = p.CategoryNameEn;
            wsTop.Cell(topRow, 5).Value = p.QuantitySold;
            wsTop.Cell(topRow, 6).Value = p.SalesValue;
            wsTop.Cell(topRow, 7).Value = p.CostOfGoodsSold;
            wsTop.Cell(topRow, 8).Value = p.GrossProfit;
            wsTop.Cell(topRow, 9).Value = p.ProfitMarginPercentage;
            topRow++;
        }

        wsTop.Columns().AdjustToContents(1, 200);

        // Sheet 3: Operational Health
        var wsRisk = workbook.Worksheets.Add("Operational Health");
        var rRow = 1;
        wsRisk.Cell(rRow, 1).Value = "Inventory Health & Turnover";
        wsRisk.Cell(rRow, 1).Style.Font.Bold = true;
        wsRisk.Cell(rRow, 1).Style.Font.FontSize = 12;
        rRow++;

        var inv = analytics.InventoryAnalysis;
        wsRisk.Cell(rRow, 1).Value = "Total Valuation"; wsRisk.Cell(rRow, 2).Value = inv.TotalInventoryValue; rRow++;
        wsRisk.Cell(rRow, 1).Value = "Available Qty"; wsRisk.Cell(rRow, 2).Value = inv.AvailableQuantity; rRow++;
        wsRisk.Cell(rRow, 1).Value = "Damaged Qty / Value"; wsRisk.Cell(rRow, 2).Value = $"{QuantityFormatting.Format(inv.DamagedQuantity)} ({inv.DamagedValue:N2})"; rRow++;
        wsRisk.Cell(rRow, 1).Value = "Expired Qty / Value"; wsRisk.Cell(rRow, 2).Value = $"{QuantityFormatting.Format(inv.ExpiredQuantity)} ({inv.ExpiredValue:N2})"; rRow++;
        wsRisk.Cell(rRow, 1).Value = "Near Expiry Qty / Value"; wsRisk.Cell(rRow, 2).Value = $"{QuantityFormatting.Format(inv.NearExpiryQuantity)} ({inv.NearExpiryValue:N2})"; rRow++;
        wsRisk.Cell(rRow, 1).Value = "Stock Turnover Ratio"; wsRisk.Cell(rRow, 2).Value = inv.StockTurnoverRatio; rRow++;
        wsRisk.Cell(rRow, 1).Value = "Days Sales of Inventory"; wsRisk.Cell(rRow, 2).Value = inv.DaysSalesOfInventory; rRow += 2;

        // Slow Moving Items
        if (inv.SlowMovingProducts.Count > 0)
        {
            wsRisk.Cell(rRow, 1).Value = "Slow Moving Products";
            wsRisk.Cell(rRow, 1).Style.Font.Bold = true;
            rRow++;
            var smHeaders = new[] { "Code", "Name", "Category", "On Hand", "Cost", "Stock Value", "Sold In Period", "Days Without Sale" };
            for (var col = 0; col < smHeaders.Length; col++)
            {
                var cell = wsRisk.Cell(rRow, col + 1);
                cell.Value = smHeaders[col];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            }
            rRow++;
            foreach (var sm in inv.SlowMovingProducts)
            {
                wsRisk.Cell(rRow, 1).Value = sm.ProductCode;
                wsRisk.Cell(rRow, 2).Value = sm.ProductNameEn;
                wsRisk.Cell(rRow, 3).Value = sm.CategoryNameEn;
                wsRisk.Cell(rRow, 4).Value = sm.QuantityOnHand;
                wsRisk.Cell(rRow, 5).Value = sm.AverageCost;
                wsRisk.Cell(rRow, 6).Value = sm.StockValue;
                wsRisk.Cell(rRow, 7).Value = sm.QuantitySoldInPeriod;
                wsRisk.Cell(rRow, 8).Value = sm.DaysWithoutSale;
                rRow++;
            }
            rRow += 2;
        }

        // Near Expiry Batches
        if (inv.NearExpiryBatches.Count > 0)
        {
            wsRisk.Cell(rRow, 1).Value = "Near Expiry Batches";
            wsRisk.Cell(rRow, 1).Style.Font.Bold = true;
            rRow++;
            var neHeaders = new[] { "Product", "Batch #", "Warehouse", "Expiry Date", "Days Remaining", "Quantity", "Value" };
            for (var col = 0; col < neHeaders.Length; col++)
            {
                var cell = wsRisk.Cell(rRow, col + 1);
                cell.Value = neHeaders[col];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            }
            rRow++;
            foreach (var b in inv.NearExpiryBatches)
            {
                wsRisk.Cell(rRow, 1).Value = b.ProductNameEn;
                wsRisk.Cell(rRow, 2).Value = b.BatchNumber;
                wsRisk.Cell(rRow, 3).Value = b.WarehouseNameEn;
                wsRisk.Cell(rRow, 4).Value = b.ExpirationDate?.ToString("yyyy-MM-dd") ?? "-";
                wsRisk.Cell(rRow, 5).Value = b.DaysUntilExpiry;
                wsRisk.Cell(rRow, 6).Value = b.QuantityOnHand;
                wsRisk.Cell(rRow, 7).Value = b.StockValue;
                rRow++;
            }
        }

        wsRisk.Columns().AdjustToContents(1, 200);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        return new ExportFileResponse(
            $"Analytics_Dashboard_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ms.ToArray());
    }

    public ExportFileResponse ExportCustomerFlatStatementExcel(
        CustomerFlatStatementExcelModel model,
        bool isArabic)
    {
        using var workbook = new XLWorkbook();
        var sheetName = SanitizeWorksheetName(isArabic ? "كشف حساب العميل" : "Customer Statement");
        var ws = workbook.Worksheets.Add(sheetName);
        ws.RightToLeft = isArabic;

        string RowTypeLabel(StatementRowType type) => (type, isArabic) switch
        {
            (StatementRowType.OpeningBalance, true) => "افتتاحي",
            (StatementRowType.OpeningBalance, false) => "Opening",
            (StatementRowType.Item, true) => "بند",
            (StatementRowType.Item, false) => "Item",
            (StatementRowType.DocumentTotal, true) => "إجمالي مستند",
            (StatementRowType.DocumentTotal, false) => "Doc Total",
            (StatementRowType.ClosingBalance, true) => "ختامي",
            (StatementRowType.ClosingBalance, false) => "Closing",
            (_, true) => "حركة مالية",
            (_, false) => "Movement"
        };

        // Explicit 15-column widths matching UI / PDF proportions
        double[] colWidths = [12, 18, 18, 24, 38, 11, 11, 14, 13, 13, 16, 15, 15, 17, 16];
        for (var i = 0; i < colWidths.Length; i++)
            ws.Column(i + 1).Width = colWidths[i];

        // Row 1: Title
        ws.Range(1, 1, 1, 15).Merge();
        var titleCell = ws.Cell(1, 1);
        titleCell.Value = model.Title;
        titleCell.Style.Font.Bold = true;
        titleCell.Style.Font.FontSize = 14;
        titleCell.Style.Font.FontColor = XLColor.FromHtml("#0F766E");
        titleCell.Style.Alignment.Horizontal = isArabic ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        ws.Row(1).Height = 24;

        // Row 2: Customer + Period + Generated timestamp
        ws.Range(2, 1, 2, 15).Merge();
        var metaCell = ws.Cell(2, 1);
        var custLabel = isArabic ? "العميل" : "Customer";
        var periodLabel = isArabic ? "الفترة" : "Period";
        metaCell.Value = $"{custLabel}: {model.CustomerDisplay}   |   {periodLabel}: {model.PeriodDisplay}   |   {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
        metaCell.Style.Font.FontSize = 9.5;
        metaCell.Style.Font.FontColor = XLColor.FromHtml("#475569");
        metaCell.Style.Alignment.Horizontal = isArabic ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        ws.Row(2).Height = 18;

        // Row 3: Compact spacer
        ws.Row(3).Height = 6;

        // Row 4: 3 merged group headers
        void StyleGroupHeader(int startCol, int endCol, string text)
        {
            var range = ws.Range(4, startCol, 4, endCol);
            range.Merge();
            var c = ws.Cell(4, startCol);
            c.Value = text;
            c.Style.Font.Bold = true;
            c.Style.Font.FontSize = 10;
            c.Style.Font.FontColor = XLColor.FromHtml("#0F172A");
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
        }

        StyleGroupHeader(1, 4, isArabic ? "بيانات المستند" : "Document Information");
        StyleGroupHeader(5, 11, isArabic ? "تفاصيل الصنف" : "Item Details");
        StyleGroupHeader(12, 15, isArabic ? "الملخص المالي" : "Financial Summary");
        ws.Row(4).Height = 20;

        // Row 5: Exact 15 column headers
        string[] headers = isArabic
            ? ["النوع", "رقم المستند", "التاريخ", "البيان", "الصنف", "الوحدة", "ك (الكمية)", "س (سعر الوحدة)", "خ (الخصم)", "ض (الضريبة)", "إج (إجمالي البند)", "مدين", "دائن", "رصيد المديونية", "مستحق للعميل"]
            : ["Type", "Doc #", "Date", "Description", "Product", "Unit", "Qty", "Price", "Disc.", "Tax", "Total", "Debit", "Credit", "Customer Bal.", "Refund Due"];

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(5, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 9.5;
            cell.Style.Font.FontColor = XLColor.FromHtml("#334155");
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            cell.Style.Alignment.Horizontal = i >= 6 ? XLAlignmentHorizontalValues.Right : (isArabic ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left);
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#94A3B8");
            cell.Style.Border.LeftBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.LeftBorderColor = XLColor.FromHtml("#CBD5E1");
            cell.Style.Border.RightBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.RightBorderColor = XLColor.FromHtml("#CBD5E1");
        }
        ws.Row(5).Height = 22;

        // Freeze title, group headers, and column headers
        ws.SheetView.FreezeRows(5);

        static void SetMoney(IXLCell cell, decimal? val)
        {
            if (!val.HasValue) return;
            cell.Value = val.Value;
            cell.Style.NumberFormat.Format = "#,##0.00";
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        static void SetQty(IXLCell cell, decimal? val)
        {
            if (!val.HasValue) return;
            cell.Value = val.Value;
            cell.Style.NumberFormat.Format = "#,##0.####";
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        var rowIdx = 6;
        foreach (var row in model.Rows)
        {
            var r = ws.Row(rowIdx);
            var desc = isArabic ? row.DescriptionAr : row.DescriptionEn;
            if (row.IsReversal)
                desc = isArabic ? $"{desc} (إلغاء)" : $"{desc} (Rev.)";
            if (!string.IsNullOrWhiteSpace(row.Notes) && row.RowType is StatementRowType.DocumentTotal or StatementRowType.Transaction)
                desc = $"{desc}\n{row.Notes.Trim()}";

            ws.Cell(rowIdx, 1).Value = RowTypeLabel(row.RowType);
            ws.Cell(rowIdx, 2).Value = row.DocumentNumber ?? string.Empty;
            if (row.TransactionDateUtc.HasValue)
            {
                var dateCell = ws.Cell(rowIdx, 3);
                dateCell.Value = row.TransactionDateUtc.Value.DateTime;
                dateCell.Style.NumberFormat.Format = row.RowType is StatementRowType.OpeningBalance or StatementRowType.ClosingBalance or StatementRowType.DocumentTotal
                    ? "yyyy-mm-dd"
                    : "yyyy-mm-dd hh:mm";
            }
            var descCell = ws.Cell(rowIdx, 4);
            descCell.Value = desc;
            descCell.Style.Alignment.WrapText = true;

            var rowRange = ws.Range(rowIdx, 1, rowIdx, 15);
            rowRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            rowRange.Style.Font.FontSize = 9.5;

            if (row.RowType == StatementRowType.OpeningBalance)
            {
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#94A3B8");
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }
            else if (row.RowType == StatementRowType.ClosingBalance)
            {
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#ECFDF5");
                rowRange.Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                rowRange.Style.Border.TopBorder = XLBorderStyleValues.Medium;
                rowRange.Style.Border.TopBorderColor = XLColor.FromHtml("#0F766E");
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }
            else if (row.RowType == StatementRowType.Item)
            {
                var prodName = string.IsNullOrWhiteSpace(row.ProductCode)
                    ? (isArabic ? row.ProductNameAr : row.ProductNameEn) ?? string.Empty
                    : $"{row.ProductCode} - {(isArabic ? (row.ProductNameAr ?? row.ProductNameEn) : (row.ProductNameEn ?? row.ProductNameAr))}";
                var prodCell = ws.Cell(rowIdx, 5);
                prodCell.Value = prodName;
                prodCell.Style.Alignment.WrapText = true;
                ws.Cell(rowIdx, 6).Value = isArabic ? (row.UnitNameAr ?? row.UnitNameEn ?? string.Empty) : (row.UnitNameEn ?? row.UnitNameAr ?? string.Empty);
                SetQty(ws.Cell(rowIdx, 7), row.Quantity);
                SetMoney(ws.Cell(rowIdx, 8), row.UnitPrice);
                if (row.LineDiscountAmount is > 0) SetMoney(ws.Cell(rowIdx, 9), row.LineDiscountAmount);
                if (row.LineTaxAmount is > 0) SetMoney(ws.Cell(rowIdx, 10), row.LineTaxAmount);
                SetMoney(ws.Cell(rowIdx, 11), row.LineTotal);
                ws.Cell(rowIdx, 11).Style.Font.Bold = true;
                // Financial columns 12..15 intentionally empty on Item rows to prevent double-counting
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#E2E8F0");
            }
            else if (row.RowType == StatementRowType.DocumentTotal)
            {
                ws.Cell(rowIdx, 5).Value = isArabic ? "إجمالي المستند" : "Document Total";
                if (row.HeaderDiscountAmount is > 0) SetMoney(ws.Cell(rowIdx, 9), row.HeaderDiscountAmount);
                if (row.DocumentTaxAmount is > 0) SetMoney(ws.Cell(rowIdx, 10), row.DocumentTaxAmount);
                SetMoney(ws.Cell(rowIdx, 11), row.DocumentTotal);
                SetMoney(ws.Cell(rowIdx, 12), row.Debit);
                SetMoney(ws.Cell(rowIdx, 13), row.Credit);
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
                rowRange.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.TopBorderColor = XLColor.FromHtml("#94A3B8");
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#64748B");
                ws.Cell(rowIdx, 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 12).Style.Font.FontColor = XLColor.FromHtml("#92400E");
                ws.Cell(rowIdx, 13).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }
            else
            {
                // Transaction (single-row financial movement)
                SetMoney(ws.Cell(rowIdx, 12), row.Debit);
                SetMoney(ws.Cell(rowIdx, 13), row.Credit);
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#CBD5E1");
                ws.Cell(rowIdx, 12).Style.Font.FontColor = XLColor.FromHtml("#92400E");
                ws.Cell(rowIdx, 13).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 14).Style.Font.Bold = true;
                ws.Cell(rowIdx, 15).Style.Font.Bold = true;
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }

            rowIdx++;
        }

        // Safe AutoFilter strictly on row 5 header + data rows (never interferes with merged row 4 group headers)
        if (rowIdx > 6)
            ws.Range(5, 1, rowIdx - 1, 15).SetAutoFilter();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        return new ExportFileResponse(
            $"{model.FileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ms.ToArray());
    }

    public ExportFileResponse ExportSupplierFlatStatementExcel(
        SupplierFlatStatementExcelModel model,
        bool isArabic)
    {
        using var workbook = new XLWorkbook();
        var sheetName = SanitizeWorksheetName(isArabic ? "كشف حساب المورد" : "Supplier Statement");
        var ws = workbook.Worksheets.Add(sheetName);
        ws.RightToLeft = isArabic;

        string RowTypeLabel(StatementRowType type) => (type, isArabic) switch
        {
            (StatementRowType.OpeningBalance, true) => "افتتاحي",
            (StatementRowType.OpeningBalance, false) => "Opening",
            (StatementRowType.Item, true) => "بند",
            (StatementRowType.Item, false) => "Item",
            (StatementRowType.DocumentTotal, true) => "إجمالي مستند",
            (StatementRowType.DocumentTotal, false) => "Doc Total",
            (StatementRowType.ClosingBalance, true) => "ختامي",
            (StatementRowType.ClosingBalance, false) => "Closing",
            (_, true) => "حركة مالية",
            (_, false) => "Movement"
        };

        // Exact 15-column widths matching Customer Statement Excel & Supplier UI
        double[] colWidths = [12, 18, 18, 24, 38, 11, 11, 14, 13, 13, 16, 15, 15, 17, 16];
        for (var i = 0; i < colWidths.Length; i++)
            ws.Column(i + 1).Width = colWidths[i];

        // Row 1: Title
        ws.Range(1, 1, 1, 15).Merge();
        var titleCell = ws.Cell(1, 1);
        titleCell.Value = model.Title;
        titleCell.Style.Font.Bold = true;
        titleCell.Style.Font.FontSize = 14;
        titleCell.Style.Font.FontColor = XLColor.FromHtml("#0F766E");
        titleCell.Style.Alignment.Horizontal = isArabic ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        ws.Row(1).Height = 24;

        // Row 2: Supplier + Period + Generated UTC timestamp
        ws.Range(2, 1, 2, 15).Merge();
        var metaCell = ws.Cell(2, 1);
        var supLabel = isArabic ? "المورد" : "Supplier";
        var periodLabel = isArabic ? "الفترة" : "Period";
        metaCell.Value = $"{supLabel}: {model.SupplierDisplay}   |   {periodLabel}: {model.PeriodDisplay}   |   {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC";
        metaCell.Style.Font.FontSize = 9.5;
        metaCell.Style.Font.FontColor = XLColor.FromHtml("#475569");
        metaCell.Style.Alignment.Horizontal = isArabic ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        ws.Row(2).Height = 18;

        // Row 3: Compact spacer
        ws.Row(3).Height = 6;

        // Row 4: 3 merged group headers
        void StyleGroupHeader(int startCol, int endCol, string text)
        {
            var range = ws.Range(4, startCol, 4, endCol);
            range.Merge();
            var c = ws.Cell(4, startCol);
            c.Value = text;
            c.Style.Font.Bold = true;
            c.Style.Font.FontSize = 10;
            c.Style.Font.FontColor = XLColor.FromHtml("#0F172A");
            c.Style.Fill.BackgroundColor = XLColor.FromHtml("#E2E8F0");
            c.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            c.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.OutsideBorderColor = XLColor.FromHtml("#CBD5E1");
        }

        StyleGroupHeader(1, 4, isArabic ? "بيانات المستند" : "Document Information");
        StyleGroupHeader(5, 11, isArabic ? "تفاصيل الصنف" : "Item Details");
        StyleGroupHeader(12, 15, isArabic ? "الملخص المالي" : "Financial Summary");
        ws.Row(4).Height = 20;

        // Row 5: Exact 15 column headers (no Notes column)
        string[] headers = isArabic
            ? ["النوع", "رقم المستند", "التاريخ", "البيان", "الصنف", "الوحدة", "ك (الكمية)", "س (سعر الوحدة)", "خ (الخصم)", "ض (الضريبة)", "إج (إجمالي البند)", "مدين", "دائن", "المستحق للمورد", "مستحق لنا من المورد"]
            : ["Type", "Doc #", "Date", "Description", "Product", "Unit", "Qty", "Price", "Disc.", "Tax", "Total", "Debit", "Credit", "Payable Bal.", "Refund Rec."];

        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(5, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontSize = 9.5;
            cell.Style.Font.FontColor = XLColor.FromHtml("#334155");
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
            cell.Style.Alignment.Horizontal = i >= 6 ? XLAlignmentHorizontalValues.Right : (isArabic ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left);
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#94A3B8");
            cell.Style.Border.LeftBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.LeftBorderColor = XLColor.FromHtml("#CBD5E1");
            cell.Style.Border.RightBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.RightBorderColor = XLColor.FromHtml("#CBD5E1");
        }
        ws.Row(5).Height = 22;

        ws.SheetView.FreezeRows(5);

        static void SetMoney(IXLCell cell, decimal? val)
        {
            if (!val.HasValue) return;
            cell.Value = val.Value;
            cell.Style.NumberFormat.Format = "#,##0.00";
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        static void SetQty(IXLCell cell, decimal? val)
        {
            if (!val.HasValue) return;
            cell.Value = val.Value;
            cell.Style.NumberFormat.Format = "#,##0.####";
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        var rowIdx = 6;
        foreach (var row in model.Rows)
        {
            var desc = isArabic ? row.DescriptionAr : row.DescriptionEn;
            if (row.IsReversal)
                desc = isArabic ? $"{desc} (إلغاء)" : $"{desc} (Rev.)";
            if (!string.IsNullOrWhiteSpace(row.Notes) && row.RowType is StatementRowType.DocumentTotal or StatementRowType.Transaction)
                desc = $"{desc}\n{row.Notes.Trim()}";

            ws.Cell(rowIdx, 1).Value = RowTypeLabel(row.RowType);
            ws.Cell(rowIdx, 2).Value = row.DocumentNumber ?? string.Empty;
            if (row.TransactionDateUtc.HasValue)
            {
                var dateCell = ws.Cell(rowIdx, 3);
                dateCell.Value = row.TransactionDateUtc.Value.DateTime;
                dateCell.Style.NumberFormat.Format = row.RowType is StatementRowType.OpeningBalance or StatementRowType.ClosingBalance or StatementRowType.DocumentTotal
                    ? "yyyy-mm-dd"
                    : "yyyy-mm-dd hh:mm";
            }
            var descCell = ws.Cell(rowIdx, 4);
            descCell.Value = desc;
            descCell.Style.Alignment.WrapText = true;

            var rowRange = ws.Range(rowIdx, 1, rowIdx, 15);
            rowRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            rowRange.Style.Font.FontSize = 9.5;

            if (row.RowType == StatementRowType.OpeningBalance)
            {
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#94A3B8");
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }
            else if (row.RowType == StatementRowType.ClosingBalance)
            {
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#ECFDF5");
                rowRange.Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                rowRange.Style.Border.TopBorder = XLBorderStyleValues.Medium;
                rowRange.Style.Border.TopBorderColor = XLColor.FromHtml("#0F766E");
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }
            else if (row.RowType == StatementRowType.Item)
            {
                var prodName = string.IsNullOrWhiteSpace(row.ProductCode)
                    ? (isArabic ? row.ProductNameAr : row.ProductNameEn) ?? string.Empty
                    : $"{row.ProductCode} - {(isArabic ? (row.ProductNameAr ?? row.ProductNameEn) : (row.ProductNameEn ?? row.ProductNameAr))}";
                var prodCell = ws.Cell(rowIdx, 5);
                prodCell.Value = prodName;
                prodCell.Style.Alignment.WrapText = true;
                ws.Cell(rowIdx, 6).Value = isArabic ? (row.UnitNameAr ?? row.UnitNameEn ?? string.Empty) : (row.UnitNameEn ?? row.UnitNameAr ?? string.Empty);
                SetQty(ws.Cell(rowIdx, 7), row.Quantity);
                SetMoney(ws.Cell(rowIdx, 8), row.UnitPrice);
                if (row.LineDiscountAmount is > 0) SetMoney(ws.Cell(rowIdx, 9), row.LineDiscountAmount);
                // Purchase return item LineTaxAmount is 0 -> blank cell (authoritative TaxAmount on DocumentTotal)
                if (row.LineTaxAmount is > 0) SetMoney(ws.Cell(rowIdx, 10), row.LineTaxAmount);
                SetMoney(ws.Cell(rowIdx, 11), row.LineTotal);
                ws.Cell(rowIdx, 11).Style.Font.Bold = true;
                // Financial columns 12..15 intentionally empty on Item rows
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#E2E8F0");
            }
            else if (row.RowType == StatementRowType.DocumentTotal)
            {
                ws.Cell(rowIdx, 5).Value = isArabic ? "إجمالي المستند" : "Document Total";
                if (row.HeaderDiscountAmount is > 0) SetMoney(ws.Cell(rowIdx, 9), row.HeaderDiscountAmount);
                if (row.DocumentTaxAmount is > 0) SetMoney(ws.Cell(rowIdx, 10), row.DocumentTaxAmount);
                SetMoney(ws.Cell(rowIdx, 11), row.DocumentTotal);
                SetMoney(ws.Cell(rowIdx, 12), row.Debit);
                SetMoney(ws.Cell(rowIdx, 13), row.Credit);
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Font.Bold = true;
                rowRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#F8FAFC");
                rowRange.Style.Border.TopBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.TopBorderColor = XLColor.FromHtml("#94A3B8");
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#64748B");
                ws.Cell(rowIdx, 1).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 12).Style.Font.FontColor = XLColor.FromHtml("#92400E");
                ws.Cell(rowIdx, 13).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }
            else
            {
                SetMoney(ws.Cell(rowIdx, 12), row.Debit);
                SetMoney(ws.Cell(rowIdx, 13), row.Credit);
                SetMoney(ws.Cell(rowIdx, 14), row.BalanceAfter);
                SetMoney(ws.Cell(rowIdx, 15), row.RefundBalanceAfter);
                rowRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                rowRange.Style.Border.BottomBorderColor = XLColor.FromHtml("#CBD5E1");
                ws.Cell(rowIdx, 12).Style.Font.FontColor = XLColor.FromHtml("#92400E");
                ws.Cell(rowIdx, 13).Style.Font.FontColor = XLColor.FromHtml("#0F766E");
                ws.Cell(rowIdx, 14).Style.Font.Bold = true;
                ws.Cell(rowIdx, 15).Style.Font.Bold = true;
                ws.Cell(rowIdx, 15).Style.Font.FontColor = XLColor.FromHtml("#92400E");
            }

            rowIdx++;
        }

        if (rowIdx > 6)
            ws.Range(5, 1, rowIdx - 1, 15).SetAutoFilter();

        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.SetRowsToRepeatAtTop(4, 5);

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        return new ExportFileResponse(
            $"{model.FileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ms.ToArray());
    }

    private static string SanitizeWorksheetName(string raw)
    {
        var invalid = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        var cleaned = new string((raw ?? string.Empty).Where(c => !invalid.Contains(c)).ToArray()).Trim();
        if (cleaned.Length == 0)
            return "Sheet1";
        return cleaned.Length <= 31 ? cleaned : cleaned[..31].TrimEnd();
    }
}

public sealed class QuestPdfExportService : IPdfExportService
{
    static QuestPdfExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ExportFileResponse ExportTable<T>(
        string title,
        string fileNamePrefix,
        bool isRtl,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns)
    {
        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#1E293B"));

                if (isRtl)
                    page.ContentFromRightToLeft();

                page.Header()
                    .PaddingBottom(10)
                    .Row(row =>
                    {
                        row.RelativeItem().Text(title).FontSize(15).SemiBold().FontColor("#0F766E");
                        var dateCell = row.ConstantItem(160);
                        (isRtl ? dateCell.AlignLeft() : dateCell.AlignRight())
                            .Text($"{DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor("#64748B");
                    });

                page.Content().Table(table =>
                {
                    table.ColumnsDefinition(def =>
                    {
                        foreach (var _ in columns)
                            def.RelativeColumn();
                    });

                    table.Header(header =>
                    {
                        foreach (var col in columns)
                        {
                            header.Cell()
                                .Background("#F1F5F9")
                                .BorderBottom(1)
                                .BorderColor("#CBD5E1")
                                .Padding(6)
                                .Text(col.Header)
                                .SemiBold();
                        }
                    });

                    foreach (var item in rows)
                    {
                        foreach (var col in columns)
                        {
                            var text = col.ValueSelector(item)?.ToString() ?? "-";
                            table.Cell()
                                .BorderBottom(0.5f)
                                .BorderColor("#E2E8F0")
                                .Padding(5)
                                .Text(text);
                        }
                    }
                });

                page.Footer()
                    .AlignCenter()
                    .Text(txt =>
                    {
                        txt.CurrentPageNumber();
                        txt.Span(" / ");
                        txt.TotalPages();
                    });
            });
        }).GeneratePdf();

        return new ExportFileResponse(
            $"{fileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.pdf",
            "application/pdf",
            bytes);
    }

    public ExportFileResponse ExportReport<T>(
        ReportExportHeader header,
        string fileNamePrefix,
        bool isRtl,
        IReadOnlyList<T> rows,
        IReadOnlyList<ExportColumn<T>> columns)
    {
        var isDenseTable = columns.Count > 12;
        var pageMargin = isDenseTable ? 14f : 24f;
        var headerFontSize = isDenseTable ? 6.5f : 8f;
        var cellFontSize = isDenseTable ? 6.5f : 8f;
        var headerPadding = isDenseTable ? 2.5f : 5f;
        var cellPadding = isDenseTable ? 2.5f : 4f;

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(pageMargin);
                page.DefaultTextStyle(x => x.FontSize(isDenseTable ? 7.5f : 9f).FontColor("#1E293B"));

                if (isRtl)
                    page.ContentFromRightToLeft();

                page.Header()
                    .PaddingBottom(12)
                    .Row(row =>
                    {
                        if (header.CompanyLogo != null && header.CompanyLogo.Length > 0)
                        {
                            try
                            {
                                row.ConstantItem(60).Height(40).Image(header.CompanyLogo);
                            }
                            catch { }
                        }

                        row.RelativeItem().PaddingHorizontal(8).Column(c =>
                        {
                            if (!string.IsNullOrWhiteSpace(header.CompanyName))
                                c.Item().Text(header.CompanyName).FontSize(13).SemiBold().FontColor("#0F766E");

                            c.Item().Text(header.Title).FontSize(11).Bold().FontColor("#1E293B");

                            if (!string.IsNullOrWhiteSpace(header.Subtitle))
                                c.Item().Text(header.Subtitle).FontSize(8).FontColor("#64748B");
                        });

                        var metaCell = row.ConstantItem(140);
                        (isRtl ? metaCell.AlignLeft() : metaCell.AlignRight())
                            .Text($"{DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(8).FontColor("#64748B");
                    });

                page.Content().Column(col =>
                {
                    if (header.SummaryCards != null && header.SummaryCards.Count > 0)
                    {
                        const int cardsPerRow = 6;
                        var useMultiRow = header.SummaryCards.Count > cardsPerRow;
                        var cardRows = useMultiRow
                            ? header.SummaryCards.Chunk(cardsPerRow).ToArray()
                            : [header.SummaryCards.ToArray()];

                        col.Item().PaddingBottom(8).Column(cardsCol =>
                        {
                            foreach (var cardRow in cardRows)
                            {
                                cardsCol.Item().Row(r =>
                                {
                                    foreach (var card in cardRow)
                                    {
                                        r.RelativeItem().Padding(2.5f).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(5).Column(c =>
                                        {
                                            c.Item().Text(card.Label).FontSize(6.5f).FontColor("#64748B");
                                            c.Item().Text(card.Value).FontSize(8.5f).Bold().FontColor("#0F766E");
                                        });
                                    }

                                    if (useMultiRow)
                                    {
                                        for (var pad = cardRow.Length; pad < cardsPerRow; pad++)
                                        {
                                            r.RelativeItem().Padding(2.5f);
                                        }
                                    }
                                });
                            }
                        });
                    }

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(def =>
                        {
                            foreach (var _ in columns)
                                def.RelativeColumn();
                        });

                        table.Header(h =>
                        {
                            foreach (var c in columns)
                            {
                                h.Cell()
                                    .Background("#F1F5F9")
                                    .BorderBottom(1)
                                    .BorderColor("#CBD5E1")
                                    .Padding(headerPadding)
                                    .Text(c.Header)
                                    .SemiBold()
                                    .FontSize(headerFontSize);
                            }
                        });

                        var rowIndex = 0;
                        foreach (var item in rows)
                        {
                            var bg = rowIndex % 2 == 1 ? "#FAFAFA" : "#FFFFFF";
                            foreach (var c in columns)
                            {
                                var text = c.ValueSelector(item)?.ToString() ?? "-";
                                table.Cell()
                                    .Background(bg)
                                    .BorderBottom(0.5f)
                                    .BorderColor("#E2E8F0")
                                    .Padding(cellPadding)
                                    .Text(text)
                                    .FontSize(cellFontSize);
                            }
                            rowIndex++;
                        }
                    });
                });

                page.Footer()
                    .AlignCenter()
                    .Text(txt =>
                    {
                        txt.CurrentPageNumber();
                        txt.Span(" / ");
                        txt.TotalPages();
                    });
            });
        }).GeneratePdf();

        return new ExportFileResponse(
            $"{fileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.pdf",
            "application/pdf",
            bytes);
    }

    public ExportFileResponse ExportDashboardPdf(
        ReportExportHeader header,
        DashboardAnalyticsDto analytics,
        bool isRtl)
    {
        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(8).FontColor("#1E293B"));

                if (isRtl)
                    page.ContentFromRightToLeft();

                page.Header()
                    .PaddingBottom(8)
                    .Row(row =>
                    {
                        if (header.CompanyLogo != null && header.CompanyLogo.Length > 0)
                        {
                            try
                            {
                                row.ConstantItem(55).Height(35).Image(header.CompanyLogo);
                            }
                            catch { }
                        }

                        row.RelativeItem().PaddingHorizontal(8).Column(c =>
                        {
                            if (!string.IsNullOrWhiteSpace(header.CompanyName))
                                c.Item().Text(header.CompanyName).FontSize(12).SemiBold().FontColor("#0F766E");

                            c.Item().Text(header.Title).FontSize(11).Bold().FontColor("#1E293B");

                            if (!string.IsNullOrWhiteSpace(header.Subtitle))
                                c.Item().Text(header.Subtitle).FontSize(8).FontColor("#64748B");
                        });

                        var metaCell = row.ConstantItem(130);
                        (isRtl ? metaCell.AlignLeft() : metaCell.AlignRight())
                            .Text($"{DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC").FontSize(7).FontColor("#64748B");
                    });

                page.Content().Column(col =>
                {
                    // 1. KPI Cards (2 rows of 4)
                    var k = analytics.Kpis;
                    var hasWarehouseFilter = analytics.Filter.WarehouseId.HasValue;
                    var cardsRow1 = new[]
                    {
                        (isRtl ? "صافي المبيعات" : "Net Sales", k.TotalSales.ToString("N2"), "#0F766E"),
                        (isRtl ? "مجمل الربح" : "Gross Profit", $"{k.GrossProfit:N2} ({k.GrossProfitMargin:N1}%)", "#0284C7"),
                        (hasWarehouseFilter ? (isRtl ? "المصروفات التشغيلية (على مستوى الشركة)" : "Operating Expenses (Company-Wide)") : (isRtl ? "المصروفات التشغيلية" : "Operating Expenses"), k.OperatingExpenses.ToString("N2"), "#D97706"),
                        (hasWarehouseFilter ? (isRtl ? "صافي الربح (نطاق مختلط)" : "Net Profit (Mixed Scope)") : (isRtl ? "صافي الربح" : "Net Profit"), $"{k.NetProfit:N2} ({k.NetProfitMargin:N1}%)", k.NetProfit >= 0 ? "#16A34A" : "#DC2626")
                    };

                    var cardsRow2 = new[]
                    {
                        (isRtl ? "مستحقات العملاء" : "Customer Receivables", k.CustomerReceivables.ToString("N2"), "#475569"),
                        (isRtl ? "التزامات الموردين" : "Supplier Payables", k.SupplierPayables.ToString("N2"), "#475569"),
                        (isRtl ? "قيمة المخزون" : "Inventory Valuation", k.InventoryValue.ToString("N2"), "#0D9488"),
                        (isRtl ? "إجمالي السيولة (خزينة وبنوك)" : "Liquid Funds (Cash+Bank)", k.TotalLiquidity.ToString("N2"), "#2563EB")
                    };

                    col.Item().PaddingBottom(4).Row(r =>
                    {
                        foreach (var (lbl, val, clr) in cardsRow1)
                        {
                            r.RelativeItem().Padding(2).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(4).Column(c =>
                            {
                                c.Item().Text(lbl).FontSize(6.5f).FontColor("#64748B");
                                c.Item().Text(val).FontSize(9).Bold().FontColor(clr);
                            });
                        }
                    });

                    col.Item().PaddingBottom(4).Row(r =>
                    {
                        foreach (var (lbl, val, clr) in cardsRow2)
                        {
                            r.RelativeItem().Padding(2).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(4).Column(c =>
                            {
                                c.Item().Text(lbl).FontSize(6.5f).FontColor("#64748B");
                                c.Item().Text(val).FontSize(9).Bold().FontColor(clr);
                            });
                        }
                    });

                    var cardsRow3 = new[]
                    {
                        (isRtl ? "تحصيلات المناديب" : "Assigned Collections", k.AssignedCollections.ToString("N2"), "#0F766E"),
                        (isRtl ? "تحصيلات غير محددة" : "Unassigned Collections", k.UnassignedCollections.ToString("N2"), "#D97706"),
                        (isRtl ? "إجمالي التحصيلات (على مستوى الشركة)" : "Company-Wide Collections", k.TotalCollections.ToString("N2"), "#16A34A")
                    };

                    col.Item().PaddingBottom(8).Row(r =>
                    {
                        foreach (var (lbl, val, clr) in cardsRow3)
                        {
                            r.RelativeItem().Padding(2).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(4).Column(c =>
                            {
                                c.Item().Text(lbl).FontSize(6.5f).FontColor("#64748B");
                                c.Item().Text(val).FontSize(9).Bold().FontColor(clr);
                            });
                        }
                    });

                    // 2. Monthly Financial Trends Table
                    col.Item().PaddingBottom(4).Text(isRtl ? "اتجاهات الأداء الشهري" : "Monthly Performance Trends").Bold().FontSize(9);
                    col.Item().PaddingBottom(8).Table(t =>
                    {
                        t.ColumnsDefinition(cd =>
                        {
                            cd.RelativeColumn(1.2f);
                            cd.RelativeColumn(1f);
                            cd.RelativeColumn(1f);
                            cd.RelativeColumn(1f);
                            cd.RelativeColumn(1.1f);
                            cd.RelativeColumn(1f);
                            cd.RelativeColumn(1.1f);
                        });

                        t.Header(h =>
                        {
                            var headers = isRtl
                                ? new[] { "الشهر", "المبيعات", "المشتريات", "تكلفة البضاعة", "مجمل الربح", "المصروفات", "صافي الربح" }
                                : new[] { "Month", "Sales", "Purchases", "COGS", "Gross Profit", "Expenses", "Net Profit" };

                            foreach (var hd in headers)
                            {
                                h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(3)
                                    .Text(hd).SemiBold().FontSize(7.5f);
                            }
                        });

                        var idx = 0;
                        foreach (var m in analytics.MonthlyTrends)
                        {
                            var bg = idx++ % 2 == 1 ? "#FAFAFA" : "#FFFFFF";
                            var monthLabel = isRtl ? m.MonthNameAr : m.MonthNameEn;

                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3).Text(monthLabel).FontSize(7.5f);
                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3).Text(m.SalesAmount.ToString("N2")).FontSize(7.5f);
                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3).Text(m.PurchasesAmount.ToString("N2")).FontSize(7.5f);
                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3).Text(m.CostOfGoodsSold.ToString("N2")).FontSize(7.5f);
                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3).Text(m.GrossProfit.ToString("N2")).FontSize(7.5f);
                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3).Text(m.OperatingExpenses.ToString("N2")).FontSize(7.5f);
                            t.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(3)
                                .Text(m.NetProfit.ToString("N2")).FontSize(7.5f).Bold().FontColor(m.NetProfit >= 0 ? "#16A34A" : "#DC2626");
                        }
                    });

                    // 3. Top Reps & Top Products Side by Side
                    col.Item().PaddingBottom(8).Row(row =>
                    {
                        // Left/Right: Top Reps
                        row.RelativeItem().PaddingHorizontal(3).Column(repCol =>
                        {
                            repCol.Item().PaddingBottom(3).Text(isRtl ? "أفضل المندوبين مبيعاً" : "Top Representatives").Bold().FontSize(8.5f);
                            repCol.Item().Table(t =>
                            {
                                t.ColumnsDefinition(cd =>
                                {
                                    cd.RelativeColumn(2);
                                    cd.RelativeColumn(1.3f);
                                    cd.RelativeColumn(1.3f);
                                    cd.RelativeColumn(1.3f);
                                });
                                t.Header(h =>
                                {
                                    var ths = isRtl ? new[] { "المندوب", "المبيعات", "التحصيلات", "المتبقي" } : new[] { "Rep", "Sales", "Collections", "Balance" };
                                    foreach (var hd in ths)
                                        h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(2.5f).Text(hd).SemiBold().FontSize(7);
                                });
                                foreach (var r in analytics.TopRepresentatives.Take(5))
                                {
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(isRtl ? r.RepresentativeNameAr : r.RepresentativeNameEn).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(r.SalesAmount.ToString("N2")).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(r.CollectionsAmount.ToString("N2")).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(r.CustomerReceivables.ToString("N2")).FontSize(7);
                                }
                            });
                        });

                        // Top Products
                        row.RelativeItem().PaddingHorizontal(3).Column(prodCol =>
                        {
                            prodCol.Item().PaddingBottom(3).Text(isRtl ? "أفضل المنتجات ربحية" : "Top Profitable Products").Bold().FontSize(8.5f);
                            prodCol.Item().Table(t =>
                            {
                                t.ColumnsDefinition(cd =>
                                {
                                    cd.RelativeColumn(2.2f);
                                    cd.RelativeColumn(1f);
                                    cd.RelativeColumn(1.2f);
                                    cd.RelativeColumn(1.2f);
                                    cd.RelativeColumn(0.9f);
                                });
                                t.Header(h =>
                                {
                                    var ths = isRtl ? new[] { "المنتج", "الكمية", "المبيعات", "مجمل الربح", "الهامش" } : new[] { "Product", "Qty", "Sales", "Profit", "Margin" };
                                    foreach (var hd in ths)
                                        h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(2.5f).Text(hd).SemiBold().FontSize(7);
                                });
                                foreach (var p in analytics.TopProducts.Take(5))
                                {
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(isRtl ? p.ProductNameAr : p.ProductNameEn).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(QuantityFormatting.Format(p.QuantitySold)).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(p.SalesValue.ToString("N2")).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(p.GrossProfit.ToString("N2")).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text($"{p.ProfitMarginPercentage:N0}%").FontSize(7);
                                }
                            });
                        });
                    });

                    // 4. Categories & Operational Health
                    col.Item().Row(row =>
                    {
                        // Categories
                        row.RelativeItem().PaddingHorizontal(3).Column(catCol =>
                        {
                            catCol.Item().PaddingBottom(3).Text(isRtl ? "توزيع المبيعات حسب التصنيف" : "Sales by Category").Bold().FontSize(8.5f);
                            catCol.Item().Table(t =>
                            {
                                t.ColumnsDefinition(cd =>
                                {
                                    cd.RelativeColumn(2);
                                    cd.RelativeColumn(1.2f);
                                    cd.RelativeColumn(1.2f);
                                    cd.RelativeColumn(1f);
                                });
                                t.Header(h =>
                                {
                                    var ths = isRtl ? new[] { "التصنيف", "المبيعات", "الربح", "النسبة" } : new[] { "Category", "Sales", "Profit", "Share" };
                                    foreach (var hd in ths)
                                        h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(2.5f).Text(hd).SemiBold().FontSize(7);
                                });
                                foreach (var cat in analytics.CategorySales.Take(5))
                                {
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(isRtl ? cat.CategoryNameAr : cat.CategoryNameEn).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(cat.SalesValue.ToString("N2")).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text(cat.GrossProfit.ToString("N2")).FontSize(7);
                                    t.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(2.5f).Text($"{cat.ContributionPercentage:N1}%").FontSize(7);
                                }
                            });
                        });

                        // Operational Risk & Inventory Health
                        row.RelativeItem().PaddingHorizontal(3).Column(invCol =>
                        {
                            invCol.Item().PaddingBottom(3).Text(isRtl ? "مؤشرات سلامة المخزون والائتمان" : "Inventory & Credit Health").Bold().FontSize(8.5f);
                            var inv = analytics.InventoryAnalysis;
                            var cr = analytics.CustomerCreditRisk;

                            invCol.Item().Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(6).Column(ic =>
                            {
                                ic.Item().Row(r =>
                                {
                                    r.RelativeItem().Text(isRtl ? "معدل دوران المخزون:" : "Stock Turnover:").FontSize(7).FontColor("#64748B");
                                    r.RelativeItem().Text($"{inv.StockTurnoverRatio:N2}x ({inv.DaysSalesOfInventory:N0} " + (isRtl ? "يوم)" : "days)")).FontSize(7).Bold();
                                });
                                ic.Item().PaddingTop(2).Row(r =>
                                {
                                    r.RelativeItem().Text(isRtl ? "مخزون راكد:" : "Slow-Moving Stock:").FontSize(7).FontColor("#64748B");
                                    r.RelativeItem().Text($"{inv.SlowMovingStockValue:N2} ({inv.SlowMovingItemsCount} " + (isRtl ? "أصناف)" : "items)")).FontSize(7).Bold().FontColor("#D97706");
                                });
                                ic.Item().PaddingTop(2).Row(r =>
                                {
                                    r.RelativeItem().Text(isRtl ? "مخزون تالف / منتهي:" : "Damaged / Expired:").FontSize(7).FontColor("#64748B");
                                    r.RelativeItem().Text($"{(inv.DamagedValue + inv.ExpiredValue):N2}").FontSize(7).Bold().FontColor("#DC2626");
                                });
                                ic.Item().PaddingTop(2).Row(r =>
                                {
                                    r.RelativeItem().Text(isRtl ? "نسبة استغلال الائتمان للعملاء:" : "Customer Credit Utilization:").FontSize(7).FontColor("#64748B");
                                    r.RelativeItem().Text($"{cr.OverallCreditUtilizationPercentage:N1}% ({cr.TotalReceivablesUtilized:N2} / {cr.TotalCreditLimitGranted:N2})").FontSize(7).Bold();
                                });
                                ic.Item().PaddingTop(2).Row(r =>
                                {
                                    r.RelativeItem().Text(isRtl ? "عملاء تجاوزوا الحد الائتماني:" : "Over-Credit Limit Clients:").FontSize(7).FontColor("#64748B");
                                    r.RelativeItem().Text($"{cr.CustomersOverCreditLimitCount}").FontSize(7).Bold().FontColor(cr.CustomersOverCreditLimitCount > 0 ? "#DC2626" : "#16A34A");
                                });
                            });
                        });
                    });
                });

                page.Footer()
                    .AlignCenter()
                    .Text(txt =>
                    {
                        txt.CurrentPageNumber();
                        txt.Span(" / ");
                        txt.TotalPages();
                    });
            });
        }).GeneratePdf();

        return new ExportFileResponse(
            $"Analytics_Dashboard_{DateTime.UtcNow:yyyyMMdd_HHmmss}.pdf",
            "application/pdf",
            bytes);
    }

    public ExportFileResponse ExportDocumentPdf(DocumentPdfModel model, bool isRtl)
    {
        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Portrait());
                page.Margin(24);
                page.DefaultTextStyle(x => x.FontSize(9).FontColor("#1E293B"));

                if (isRtl)
                    page.ContentFromRightToLeft();

                // 1. Header with Company Branding & Document Title
                page.Header().PaddingBottom(12).Column(headCol =>
                {
                    headCol.Item().Row(r =>
                    {
                        if (model.CompanyHeader.CompanyLogo != null && model.CompanyHeader.CompanyLogo.Length > 0)
                        {
                            try
                            {
                                r.ConstantItem(60).Height(40).Image(model.CompanyHeader.CompanyLogo);
                            }
                            catch { }
                        }

                        r.RelativeItem().PaddingHorizontal(8).Column(c =>
                        {
                            if (!string.IsNullOrWhiteSpace(model.CompanyHeader.CompanyName))
                                c.Item().Text(model.CompanyHeader.CompanyName).FontSize(13).SemiBold().FontColor("#0F766E");

                            c.Item().Text(model.Header.DocumentTitle).FontSize(14).Bold().FontColor("#1E293B");

                            if (!string.IsNullOrWhiteSpace(model.CompanyHeader.Subtitle))
                                c.Item().Text(model.CompanyHeader.Subtitle).FontSize(8).FontColor("#64748B");
                        });

                        var metaCol = r.ConstantItem(150);
                        (isRtl ? metaCol.AlignLeft() : metaCol.AlignRight()).Column(mc =>
                        {
                            mc.Item().Text($"# {model.Header.DocumentNumber}").FontSize(11).Bold().FontColor("#0F766E");
                            mc.Item().Text($"{model.Header.DocumentDate:yyyy-MM-dd}").FontSize(8.5f).FontColor("#475569");

                            var status = model.Header.StatusText.ToUpperInvariant();
                            var statusColor = status is "APPROVED" or "PAID" or "SUCCESS"
                                ? "#16A34A"
                                : status is "DRAFT" or "PENDING"
                                ? "#D97706"
                                : "#DC2626";

                            mc.Item().PaddingTop(3).Text(model.Header.StatusText).FontSize(8).Bold().FontColor(statusColor);
                        });
                    });

                    headCol.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor("#0F766E");
                });

                // 2. Metadata Grid (Party & Document Information)
                page.Content().Column(col =>
                {
                    col.Item().PaddingBottom(10).Row(r =>
                    {
                        // Document Meta Box
                        r.RelativeItem().Padding(3).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(6).Column(c =>
                        {
                            c.Item().Text(isRtl ? "بيانات المستند" : "Document Information").Bold().FontSize(8.5f).FontColor("#0F766E");
                            c.Item().PaddingTop(3).Row(rw =>
                            {
                                rw.RelativeItem().Text(isRtl ? "التاريخ:" : "Date:").FontSize(7.5f).FontColor("#64748B");
                                rw.RelativeItem().Text($"{model.Header.DocumentDate:yyyy-MM-dd}").FontSize(7.5f).Bold();
                            });
                            if (!string.IsNullOrWhiteSpace(model.Header.WarehouseName))
                            {
                                c.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "المستودع:" : "Warehouse:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.WarehouseName).FontSize(7.5f).Bold();
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(model.Header.PaymentType))
                            {
                                c.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "طريقة الدفع:" : "Payment:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.PaymentType).FontSize(7.5f).Bold();
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(model.Header.PaymentReference))
                            {
                                c.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "المرجع:" : "Ref:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.PaymentReference).FontSize(7.5f).Bold();
                                });
                            }
                        });

                        // Counterparty Meta Box
                        r.RelativeItem().Padding(3).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(6).Column(c =>
                        {
                            var partyLabel = !string.IsNullOrWhiteSpace(model.Header.CounterpartyType)
                                ? model.Header.CounterpartyType
                                : (isRtl ? "الطرف المعني" : "Party Details");

                            c.Item().Text(partyLabel).Bold().FontSize(8.5f).FontColor("#0F766E");

                            if (!string.IsNullOrWhiteSpace(model.Header.CounterpartyName))
                            {
                                c.Item().PaddingTop(3).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "الاسم:" : "Name:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.CounterpartyName).FontSize(7.5f).Bold();
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(model.Header.CounterpartyCode))
                            {
                                c.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "الكود:" : "Code:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.CounterpartyCode).FontSize(7.5f).Bold();
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(model.Header.CounterpartyTaxNumber))
                            {
                                c.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "الرقم الضريبي:" : "Tax #:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.CounterpartyTaxNumber).FontSize(7.5f).Bold();
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(model.Header.CounterpartyPhone))
                            {
                                c.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "الهاتف:" : "Phone:").FontSize(7.5f).FontColor("#64748B");
                                    rw.RelativeItem().Text(model.Header.CounterpartyPhone).FontSize(7.5f).Bold();
                                });
                            }
                        });
                    });

                    // 3. Line Items Table
                    var hasBatches = model.Lines.Any(l => !string.IsNullOrWhiteSpace(l.BatchNumber));
                    var hasDiscounts = model.Lines.Any(l => l.DiscountAmount > 0m);

                    col.Item().PaddingBottom(10).Table(table =>
                    {
                        table.ColumnsDefinition(cd =>
                        {
                            cd.ConstantColumn(24);
                            cd.RelativeColumn(3);
                            if (hasBatches) cd.RelativeColumn(1.4f);
                            cd.RelativeColumn(1.3f);
                            cd.RelativeColumn(1.5f);
                            if (hasDiscounts) cd.RelativeColumn(1.3f);
                            cd.RelativeColumn(1.6f);
                        });

                        table.Header(h =>
                        {
                            h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text("#").SemiBold().FontSize(7.5f);
                            h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text(isRtl ? "الصنف / البيان" : "Item / Description").SemiBold().FontSize(7.5f);
                            if (hasBatches) h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text(isRtl ? "التشغيلة" : "Batch #").SemiBold().FontSize(7.5f);
                            h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text(isRtl ? "الكمية" : "Qty").SemiBold().FontSize(7.5f);
                            h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text(isRtl ? "السعر" : "Unit Price").SemiBold().FontSize(7.5f);
                            if (hasDiscounts) h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text(isRtl ? "الخصم" : "Discount").SemiBold().FontSize(7.5f);
                            h.Cell().Background("#F1F5F9").BorderBottom(1).BorderColor("#CBD5E1").Padding(4).Text(isRtl ? "الإجمالي" : "Total").SemiBold().FontSize(7.5f);
                        });

                        var rowIndex = 0;
                        foreach (var l in model.Lines)
                        {
                            var bg = rowIndex++ % 2 == 1 ? "#FAFAFA" : "#FFFFFF";

                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text($"{l.LineNumber}").FontSize(7.5f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text($"{l.ItemCode} - {l.ItemName}").FontSize(7.5f).Bold();
                            if (hasBatches) table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(l.BatchNumber ?? "-").FontSize(7.5f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text($"{QuantityFormatting.Format(l.Quantity)} {l.UnitName}").FontSize(7.5f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text($"{l.UnitPrice:N2}").FontSize(7.5f);
                            if (hasDiscounts) table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(l.DiscountAmount > 0 ? $"{l.DiscountAmount:N2}" : "-").FontSize(7.5f);
                            table.Cell().Background(bg).BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text($"{l.TotalAmount:N2}").FontSize(7.5f).Bold();
                        }
                    });

                    // 4. Notes & Financial Summary
                    col.Item().Row(r =>
                    {
                        // Notes on Left/Right
                        r.RelativeItem().PaddingHorizontal(4).Column(nc =>
                        {
                            if (!string.IsNullOrWhiteSpace(model.Header.Notes))
                            {
                                nc.Item().Border(1).BorderColor("#E2E8F0").Background("#F8FAFC").Padding(8).Column(ic =>
                                {
                                    ic.Item().Text(isRtl ? "ملاحظات:" : "Notes:").Bold().FontSize(7.5f).FontColor("#64748B");
                                    ic.Item().PaddingTop(2).Text(model.Header.Notes).FontSize(7.5f).FontColor("#334155");
                                });
                            }
                        });

                        // Financial Summary Box on Right/Left
                        if (model.Summary != null)
                        {
                            var s = model.Summary;
                            r.ConstantItem(200).Border(1).BorderColor("#CBD5E1").Background("#F8FAFC").Padding(6).Column(sc =>
                            {
                                sc.Item().Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "المجموع الفرعي:" : "Subtotal:").FontSize(7.5f);
                                    rw.RelativeItem().Text($"{s.Subtotal:N2}").FontSize(7.5f).Bold();
                                });
                                if (s.DiscountTotal > 0)
                                {
                                    sc.Item().PaddingTop(2).Row(rw =>
                                    {
                                        rw.RelativeItem().Text(isRtl ? "إجمالي الخصم:" : "Total Discount:").FontSize(7.5f).FontColor("#D97706");
                                        rw.RelativeItem().Text($"-{s.DiscountTotal:N2}").FontSize(7.5f).Bold().FontColor("#D97706");
                                    });
                                }
                                sc.Item().PaddingTop(2).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "الصافي قبل الضريبة:" : "Net Total:").FontSize(7.5f);
                                    rw.RelativeItem().Text($"{s.NetTotal:N2}").FontSize(7.5f).Bold();
                                });
                                if (s.ExpensesTotal > 0)
                                {
                                    sc.Item().PaddingTop(2).Row(rw =>
                                    {
                                        rw.RelativeItem().Text(isRtl ? "المصروفات:" : "Expenses:").FontSize(7.5f);
                                        rw.RelativeItem().Text($"{s.ExpensesTotal:N2}").FontSize(7.5f).Bold();
                                    });
                                }
                                if (s.TaxAmount > 0)
                                {
                                    sc.Item().PaddingTop(2).Row(rw =>
                                    {
                                        rw.RelativeItem().Text($"{ (isRtl ? "ضريبة القيمة المضافة" : "VAT") } ({s.TaxRate:N0}%):").FontSize(7.5f);
                                        rw.RelativeItem().Text($"{s.TaxAmount:N2}").FontSize(7.5f).Bold();
                                    });
                                }
                                sc.Item().PaddingTop(4).LineHorizontal(1).LineColor("#0F766E");
                                sc.Item().PaddingTop(4).Row(rw =>
                                {
                                    rw.RelativeItem().Text(isRtl ? "الإجمالي النهائي:" : "Grand Total:").FontSize(8.5f).Bold().FontColor("#0F766E");
                                    rw.RelativeItem().Text($"{s.GrandTotal:N2}").FontSize(8.5f).Bold().FontColor("#0F766E");
                                });
                                if (s.PaidAmount.HasValue)
                                {
                                    sc.Item().PaddingTop(2).Row(rw =>
                                    {
                                        rw.RelativeItem().Text(isRtl ? "المدفوع:" : "Paid:").FontSize(7.5f).FontColor("#16A34A");
                                        rw.RelativeItem().Text($"{s.PaidAmount.Value:N2}").FontSize(7.5f).Bold().FontColor("#16A34A");
                                    });
                                }
                                if (s.RemainingAmount.HasValue)
                                {
                                    sc.Item().PaddingTop(2).Row(rw =>
                                    {
                                        rw.RelativeItem().Text(isRtl ? "المتبقي:" : "Balance Due:").FontSize(7.5f).FontColor("#D97706");
                                        rw.RelativeItem().Text($"{s.RemainingAmount.Value:N2}").FontSize(7.5f).Bold().FontColor("#D97706");
                                    });
                                }
                            });
                        }
                    });

                    // 5. Signatures Block
                    col.Item().PaddingTop(24).Row(r =>
                    {
                        r.RelativeItem().PaddingHorizontal(8).Column(sig =>
                        {
                            sig.Item().Text(isRtl ? "المُعد" : "Prepared By").FontSize(7.5f).SemiBold().AlignCenter();
                            sig.Item().PaddingTop(22).LineHorizontal(0.5f).LineColor("#94A3B8");
                        });
                        r.RelativeItem().PaddingHorizontal(8).Column(sig =>
                        {
                            sig.Item().Text(isRtl ? "المعتمد / المحاسب" : "Approved / Accountant").FontSize(7.5f).SemiBold().AlignCenter();
                            sig.Item().PaddingTop(22).LineHorizontal(0.5f).LineColor("#94A3B8");
                        });
                        r.RelativeItem().PaddingHorizontal(8).Column(sig =>
                        {
                            sig.Item().Text(isRtl ? "المستلم" : "Received By").FontSize(7.5f).SemiBold().AlignCenter();
                            sig.Item().PaddingTop(22).LineHorizontal(0.5f).LineColor("#94A3B8");
                        });
                    });
                });

                // Footer with Page Numbers
                page.Footer().AlignCenter().Text(txt =>
                {
                    txt.CurrentPageNumber();
                    txt.Span(" / ");
                    txt.TotalPages();
                });
            });
        }).GeneratePdf();

        return new ExportFileResponse(
            $"{model.Header.DocumentNumber}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.pdf",
            "application/pdf",
            bytes);
    }

    public ExportFileResponse ExportCustomerFlatStatementPdf(
        CustomerFlatStatementPdfModel model,
        bool isRtl)
    {
        var legend = isRtl
            ? "ك = الكمية | س = سعر الوحدة | خ = الخصم | ض = الضريبة | إج = إجمالي البند"
            : "Qty = Quantity | Price = Unit Price | Disc. = Discount | Tax = Tax | Total = Item Total";

        string RowTypeLabel(StatementRowType type) => (type, isRtl) switch
        {
            (StatementRowType.OpeningBalance, true) => "افتتاحي",
            (StatementRowType.OpeningBalance, false) => "Opening",
            (StatementRowType.Item, true) => "بند",
            (StatementRowType.Item, false) => "Item",
            (StatementRowType.DocumentTotal, true) => "إجمالي مستند",
            (StatementRowType.DocumentTotal, false) => "Doc Total",
            (StatementRowType.ClosingBalance, true) => "ختامي",
            (StatementRowType.ClosingBalance, false) => "Closing",
            (_, true) => "حركة مالية",
            (_, false) => "Movement"
        };

        static string FmtMoney(decimal? value) => value.HasValue ? value.Value.ToString("N2") : string.Empty;
        static string FmtQty(decimal? value) => value.HasValue ? value.Value.ToString("0.####") : string.Empty;
        static string FmtDate(DateTimeOffset? value) => value.HasValue ? value.Value.ToString("yyyy-MM-dd") : string.Empty;
        static string FmtTime(DateTimeOffset? value) => value.HasValue ? value.Value.ToString("HH:mm") : string.Empty;

        static void DefineColumns(TableColumnsDefinitionDescriptor def)
        {
            // Exact 15 columns matching redesigned Customer Statement UI (total ratio = 1214)
            def.RelativeColumn(68);   // 1. Row Type
            def.RelativeColumn(96);   // 2. Document Number
            def.RelativeColumn(80);   // 3. Date
            def.RelativeColumn(112);  // 4. Description
            def.RelativeColumn(180);  // 5. Product
            def.RelativeColumn(56);   // 6. Unit
            def.RelativeColumn(44);   // 7. Qty (ك / Qty)
            def.RelativeColumn(68);   // 8. Price (س / Price)
            def.RelativeColumn(62);   // 9. Disc. (خ / Disc.)
            def.RelativeColumn(58);   // 10. Tax (ض / Tax)
            def.RelativeColumn(78);   // 11. Item Total (إج / Total)
            def.RelativeColumn(74);   // 12. Debit
            def.RelativeColumn(74);   // 13. Credit
            def.RelativeColumn(84);   // 14. Customer Balance
            def.RelativeColumn(80);   // 15. Refund Due (مستحق للعميل)
        }

        // Group contiguous Item rows with their trailing DocumentTotal so small documents never split across pages
        var groupedBlocks = new List<List<StatementFlatRowDto>>();
        var pendingItems = new List<StatementFlatRowDto>();
        foreach (var r in model.Rows)
        {
            if (r.RowType == StatementRowType.Item)
            {
                pendingItems.Add(r);
            }
            else if (r.RowType == StatementRowType.DocumentTotal && pendingItems.Count > 0)
            {
                pendingItems.Add(r);
                groupedBlocks.Add(pendingItems);
                pendingItems = [];
            }
            else
            {
                if (pendingItems.Count > 0)
                {
                    groupedBlocks.Add(pendingItems);
                    pendingItems = [];
                }
                groupedBlocks.Add([r]);
            }
        }
        if (pendingItems.Count > 0)
            groupedBlocks.Add(pendingItems);

        void RenderSingleRowTable(IContainer container, StatementFlatRowDto row)
        {
            var desc = isRtl ? row.DescriptionAr : row.DescriptionEn;
            if (row.IsReversal)
                desc = isRtl ? $"{desc} (إلغاء)" : $"{desc} (Rev.)";

            container.ShowEntire().Table(table =>
            {
                table.ColumnsDefinition(DefineColumns);

                if (row.RowType == StatementRowType.OpeningBalance)
                {
                    static IContainer OpenCell(IContainer c) => c
                        .Background("#F1F5F9").BorderBottom(1f).BorderColor("#94A3B8")
                        .PaddingVertical(3.5f).PaddingHorizontal(2.5f).AlignMiddle();

                    table.Cell().Element(OpenCell).Text(RowTypeLabel(row.RowType)).SemiBold();
                    table.Cell().Element(OpenCell).Text(string.Empty);
                    table.Cell().Element(OpenCell).ContentFromLeftToRight().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    table.Cell().Element(OpenCell).Text(desc).SemiBold();
                    table.Cell().ColumnSpan(7).Element(OpenCell).Text(string.Empty);
                    table.Cell().Element(OpenCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(OpenCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(OpenCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold();
                    table.Cell().Element(OpenCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
                    return;
                }

                if (row.RowType == StatementRowType.ClosingBalance)
                {
                    static IContainer CloseCell(IContainer c) => c
                        .Background("#ECFDF5").BorderTop(1.5f).BorderColor("#0F766E")
                        .BorderBottom(1f).BorderColor("#0F766E")
                        .PaddingVertical(4f).PaddingHorizontal(2.5f).AlignMiddle();

                    table.Cell().Element(CloseCell).Text(RowTypeLabel(row.RowType)).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(CloseCell).Text(string.Empty);
                    table.Cell().Element(CloseCell).ContentFromLeftToRight().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    table.Cell().Element(CloseCell).Text(desc).SemiBold().FontColor("#0F766E");
                    table.Cell().ColumnSpan(7).Element(CloseCell).Text(string.Empty);
                    table.Cell().Element(CloseCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(CloseCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(CloseCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(CloseCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
                    return;
                }

                if (row.RowType == StatementRowType.Item)
                {
                    static IContainer ItemCell(IContainer c) => c
                        .Background("#FFFFFF").BorderBottom(0.4f).BorderColor("#E2E8F0")
                        .PaddingVertical(2.5f).PaddingHorizontal(2.5f).AlignMiddle();

                    var prodName = string.IsNullOrWhiteSpace(row.ProductCode)
                        ? (isRtl ? row.ProductNameAr : row.ProductNameEn) ?? string.Empty
                        : $"{row.ProductCode} - {(isRtl ? (row.ProductNameAr ?? row.ProductNameEn) : (row.ProductNameEn ?? row.ProductNameAr))}";
                    var unitName = isRtl ? (row.UnitNameAr ?? row.UnitNameEn ?? string.Empty) : (row.UnitNameEn ?? row.UnitNameAr ?? string.Empty);

                    table.Cell().Element(ItemCell).Text(RowTypeLabel(row.RowType)).FontSize(7f).FontColor("#64748B");
                    table.Cell().Element(ItemCell).ContentFromLeftToRight().Text(row.DocumentNumber ?? string.Empty).FontSize(7f);
                    table.Cell().Element(ItemCell).ContentFromLeftToRight().Column(dt =>
                    {
                        dt.Item().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                        dt.Item().Text(FmtTime(row.TransactionDateUtc)).FontSize(6.8f).FontColor("#64748B");
                    });
                    table.Cell().Element(ItemCell).Text(desc).FontSize(7f).FontColor("#475569");
                    // Full product name wrapping — NO ClampLines truncation
                    table.Cell().Element(ItemCell).Text(prodName).FontSize(7.2f);
                    table.Cell().Element(ItemCell).Text(unitName).FontSize(7f).FontColor("#475569");
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(FmtQty(row.Quantity));
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.UnitPrice));
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(row.LineDiscountAmount is > 0 ? FmtMoney(row.LineDiscountAmount) : string.Empty);
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(row.LineTaxAmount is > 0 ? FmtMoney(row.LineTaxAmount) : string.Empty);
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.LineTotal)).SemiBold();
                    // Financial movement cells intentionally empty on Item rows
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    return;
                }

                if (row.RowType == StatementRowType.DocumentTotal)
                {
                    static IContainer TotalCell(IContainer c) => c
                        .Background("#F8FAFC").BorderTop(0.75f).BorderColor("#94A3B8")
                        .BorderBottom(1.25f).BorderColor("#64748B")
                        .PaddingVertical(3f).PaddingHorizontal(2.5f).AlignMiddle();

                    table.Cell().Element(TotalCell).Text(RowTypeLabel(row.RowType)).FontSize(7f).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(TotalCell).ContentFromLeftToRight().Text(row.DocumentNumber ?? string.Empty).FontSize(7f).SemiBold();
                    table.Cell().Element(TotalCell).ContentFromLeftToRight().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    table.Cell().Element(TotalCell).Text(desc).FontSize(7f).SemiBold();
                    table.Cell().ColumnSpan(4).Element(TotalCell).Text(isRtl ? "إجمالي المستند" : "Document Total").FontSize(7f).FontColor("#475569").SemiBold();
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(row.HeaderDiscountAmount is > 0 ? FmtMoney(row.HeaderDiscountAmount) : string.Empty).FontSize(7f);
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(row.DocumentTaxAmount is > 0 ? FmtMoney(row.DocumentTaxAmount) : string.Empty).FontSize(7f);
                    // Authoritative DocumentTotal aligned directly under Item Total (إج / Total) column
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.DocumentTotal)).SemiBold().FontColor("#0F172A");
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Debit)).SemiBold().FontColor("#92400E");
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Credit)).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold();
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
                    return;
                }

                // Transaction (single-row financial movement)
                static IContainer TxCell(IContainer c) => c
                    .Background("#FFFFFF").BorderBottom(0.6f).BorderColor("#CBD5E1")
                    .PaddingVertical(3f).PaddingHorizontal(2.5f).AlignMiddle();

                table.Cell().Element(TxCell).Text(RowTypeLabel(row.RowType)).FontSize(7f).FontColor("#475569");
                table.Cell().Element(TxCell).ContentFromLeftToRight().Text(row.DocumentNumber ?? string.Empty).FontSize(7f);
                table.Cell().Element(TxCell).ContentFromLeftToRight().Column(dt =>
                {
                    dt.Item().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    dt.Item().Text(FmtTime(row.TransactionDateUtc)).FontSize(6.8f).FontColor("#64748B");
                });
                table.Cell().Element(TxCell).Text(desc).FontSize(7f).SemiBold();
                table.Cell().ColumnSpan(7).Element(TxCell).Text(string.Empty);
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Debit)).FontColor("#92400E");
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Credit)).FontColor("#0F766E");
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold();
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
            });
        }

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.MarginHorizontal(16);
                page.MarginVertical(14);
                page.DefaultTextStyle(x => x.FontSize(7.5f).FontColor("#1E293B"));

                if (isRtl)
                    page.ContentFromRightToLeft();

                page.Header().PaddingBottom(6).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(info =>
                        {
                            info.Item().Text(model.Title).FontSize(13).SemiBold().FontColor("#0F766E");
                            info.Item().PaddingTop(2).Row(meta =>
                            {
                                meta.AutoItem().Text(isRtl ? "العميل: " : "Customer: ").SemiBold().FontSize(7.5f);
                                meta.AutoItem().Text(model.CustomerDisplay).FontSize(7.5f);
                                meta.AutoItem().PaddingHorizontal(8).Text("|").FontColor("#94A3B8").FontSize(7.5f);
                                meta.AutoItem().Text(isRtl ? "الفترة: " : "Period: ").SemiBold().FontSize(7.5f);
                                meta.AutoItem().ContentFromLeftToRight().Text(model.PeriodDisplay).FontSize(7.5f);
                            });
                        });
                        row.ConstantItem(140).AlignRight().ContentFromLeftToRight()
                            .Text($"{DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC")
                            .FontSize(7f).FontColor("#64748B");
                    });

                    col.Item().PaddingTop(5).Row(cards =>
                    {
                        void SummaryCard(string label, decimal amount, string bg, string border, string textColor)
                        {
                            cards.RelativeItem().PaddingHorizontal(2)
                                .Background(bg).Border(0.75f).BorderColor(border).PaddingVertical(3).PaddingHorizontal(6)
                                .Column(c =>
                                {
                                    c.Item().Text(label).FontSize(7f).FontColor("#475569");
                                    c.Item().ContentFromLeftToRight().Text(amount.ToString("N2")).FontSize(8.5f).SemiBold().FontColor(textColor);
                                });
                        }

                        SummaryCard(isRtl ? "رصيد افتتاحي (المديونية)" : "Opening Receivable", model.OpeningReceivableBalance, "#F8FAFC", "#CBD5E1", "#0F172A");
                        SummaryCard(isRtl ? "رصيد افتتاحي (مستحق للعميل)" : "Opening Refund Due", model.OpeningRefundPayableBalance, "#FFFBEB", "#FCD34D", "#92400E");
                        SummaryCard(isRtl ? "رصيد ختامي (المديونية)" : "Closing Receivable", model.ClosingReceivableBalance, "#ECFDF5", "#0F766E", "#0F766E");
                        SummaryCard(isRtl ? "رصيد ختامي (مستحق للعميل)" : "Closing Refund Due", model.ClosingRefundPayableBalance, "#FFFBEB", "#F59E0B", "#92400E");
                    });

                    col.Item().PaddingTop(3).Text(legend).FontSize(7f).FontColor("#475569");
                });

                page.Content().Table(outer =>
                {
                    outer.ColumnsDefinition(def => def.RelativeColumn());

                    outer.Header(header =>
                    {
                        header.Cell().Table(hdrTable =>
                        {
                            hdrTable.ColumnsDefinition(DefineColumns);

                            static IContainer GroupCell(IContainer c) => c
                                .Background("#E2E8F0").Border(0.5f).BorderColor("#CBD5E1")
                                .PaddingVertical(3).PaddingHorizontal(3).AlignCenter().AlignMiddle();

                            hdrTable.Cell().ColumnSpan(4).Element(GroupCell)
                                .Text(isRtl ? "بيانات المستند" : "Document Information").FontSize(7.2f).SemiBold();
                            hdrTable.Cell().ColumnSpan(7).Element(GroupCell)
                                .Text(isRtl ? "تفاصيل الصنف" : "Item Details").FontSize(7.2f).SemiBold();
                            hdrTable.Cell().ColumnSpan(4).Element(GroupCell)
                                .Text(isRtl ? "الملخص المالي" : "Financial Summary").FontSize(7.2f).SemiBold();

                            static IContainer ColHeaderCell(IContainer c) => c
                                .Background("#F1F5F9").BorderBottom(1f).BorderColor("#94A3B8")
                                .PaddingVertical(3).PaddingHorizontal(2.5f).AlignMiddle();

                            string[] colHeaders = isRtl
                                ? ["النوع", "رقم المستند", "التاريخ", "البيان", "الصنف", "الوحدة", "ك", "س", "خ", "ض", "إج", "مدين", "دائن", "رصيد المديونية", "مستحق للعميل"]
                                : ["Type", "Doc #", "Date", "Description", "Product", "Unit", "Qty", "Price", "Disc.", "Tax", "Total", "Debit", "Credit", "Customer Bal.", "Refund Due"];

                            for (var i = 0; i < colHeaders.Length; i++)
                            {
                                var isNumeric = i >= 6;
                                var cell = hdrTable.Cell().Element(ColHeaderCell);
                                (isNumeric ? cell.AlignRight() : cell.AlignLeft())
                                    .Text(colHeaders[i]).FontSize(7f).SemiBold().FontColor("#334155");
                            }
                        });
                    });

                    // Small documents (<= 8 rows) stay together so DocumentTotal is never orphaned;
                    // larger documents split cleanly between complete non-splitting rows.
                    foreach (var block in groupedBlocks)
                    {
                        if (block.Count > 1 && block.Count <= 8)
                        {
                            outer.Cell().ShowEntire().Column(grp =>
                            {
                                foreach (var r in block)
                                    RenderSingleRowTable(grp.Item(), r);
                            });
                        }
                        else
                        {
                            foreach (var r in block)
                                RenderSingleRowTable(outer.Cell(), r);
                        }
                    }
                });

                page.Footer().PaddingTop(4).Row(footer =>
                {
                    footer.RelativeItem().Text(legend).FontSize(7f).FontColor("#475569");
                    footer.ConstantItem(80).AlignRight().ContentFromLeftToRight().Text(txt =>
                    {
                        txt.Span("Page ").FontSize(7f).FontColor("#475569");
                        txt.CurrentPageNumber().FontSize(7f).SemiBold();
                        txt.Span(" / ").FontSize(7f).FontColor("#475569");
                        txt.TotalPages().FontSize(7f).SemiBold();
                    });
                });
            });
        }).GeneratePdf();

        return new ExportFileResponse(
            $"{model.FileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.pdf",
            "application/pdf",
            bytes);
    }

    public ExportFileResponse ExportSupplierFlatStatementPdf(
        SupplierFlatStatementPdfModel model,
        bool isRtl)
    {
        var legend = isRtl
            ? "ك = الكمية | س = سعر الوحدة | خ = الخصم | ض = الضريبة | إج = إجمالي البند"
            : "Qty = Quantity | Price = Unit Price | Disc. = Discount | Tax = Tax | Total = Item Total";

        string RowTypeLabel(StatementRowType type) => (type, isRtl) switch
        {
            (StatementRowType.OpeningBalance, true) => "افتتاحي",
            (StatementRowType.OpeningBalance, false) => "Opening",
            (StatementRowType.Item, true) => "بند",
            (StatementRowType.Item, false) => "Item",
            (StatementRowType.DocumentTotal, true) => "إجمالي مستند",
            (StatementRowType.DocumentTotal, false) => "Doc Total",
            (StatementRowType.ClosingBalance, true) => "ختامي",
            (StatementRowType.ClosingBalance, false) => "Closing",
            (_, true) => "حركة مالية",
            (_, false) => "Movement"
        };

        static string FmtMoney(decimal? value) => value.HasValue ? value.Value.ToString("N2") : string.Empty;
        static string FmtQty(decimal? value) => value.HasValue ? value.Value.ToString("0.####") : string.Empty;
        static string FmtDate(DateTimeOffset? value) => value.HasValue ? value.Value.ToString("yyyy-MM-dd") : string.Empty;
        static string FmtTime(DateTimeOffset? value) => value.HasValue ? value.Value.ToString("HH:mm") : string.Empty;

        static void DefineColumns(TableColumnsDefinitionDescriptor def)
        {
            // Exact 15 columns matching Supplier UI & Customer PDF (total ratio = 1214)
            def.RelativeColumn(68);   // 1. Row Type
            def.RelativeColumn(96);   // 2. Document Number
            def.RelativeColumn(80);   // 3. Date
            def.RelativeColumn(112);  // 4. Description
            def.RelativeColumn(180);  // 5. Product
            def.RelativeColumn(56);   // 6. Unit
            def.RelativeColumn(44);   // 7. Qty (ك / Qty)
            def.RelativeColumn(68);   // 8. Price (س / Price)
            def.RelativeColumn(62);   // 9. Disc. (خ / Disc.)
            def.RelativeColumn(58);   // 10. Tax (ض / Tax)
            def.RelativeColumn(78);   // 11. Item Total (إج / Total)
            def.RelativeColumn(74);   // 12. Debit
            def.RelativeColumn(74);   // 13. Credit
            def.RelativeColumn(84);   // 14. Payable Balance (المستحق للمورد)
            def.RelativeColumn(80);   // 15. Refund Receivable (مستحق لنا من المورد)
        }

        // Keep small document groups (<= 8 rows) together; large groups split only between complete rows
        var groupedBlocks = new List<List<StatementFlatRowDto>>();
        var pendingItems = new List<StatementFlatRowDto>();
        foreach (var r in model.Rows)
        {
            if (r.RowType == StatementRowType.Item)
            {
                pendingItems.Add(r);
            }
            else if (r.RowType == StatementRowType.DocumentTotal && pendingItems.Count > 0)
            {
                pendingItems.Add(r);
                groupedBlocks.Add(pendingItems);
                pendingItems = [];
            }
            else
            {
                if (pendingItems.Count > 0)
                {
                    groupedBlocks.Add(pendingItems);
                    pendingItems = [];
                }
                groupedBlocks.Add([r]);
            }
        }
        if (pendingItems.Count > 0)
            groupedBlocks.Add(pendingItems);

        void RenderSingleRowTable(IContainer container, StatementFlatRowDto row)
        {
            var desc = isRtl ? row.DescriptionAr : row.DescriptionEn;
            if (row.IsReversal)
                desc = isRtl ? $"{desc} (إلغاء)" : $"{desc} (Rev.)";

            container.ShowEntire().Table(table =>
            {
                table.ColumnsDefinition(DefineColumns);

                if (row.RowType == StatementRowType.OpeningBalance)
                {
                    static IContainer OpenCell(IContainer c) => c
                        .Background("#F1F5F9").BorderBottom(1f).BorderColor("#94A3B8")
                        .PaddingVertical(3.5f).PaddingHorizontal(2.5f).AlignMiddle();

                    table.Cell().Element(OpenCell).Text(RowTypeLabel(row.RowType)).SemiBold();
                    table.Cell().Element(OpenCell).Text(string.Empty);
                    table.Cell().Element(OpenCell).ContentFromLeftToRight().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    table.Cell().Element(OpenCell).Text(desc).SemiBold();
                    table.Cell().ColumnSpan(7).Element(OpenCell).Text(string.Empty);
                    table.Cell().Element(OpenCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(OpenCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(OpenCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold();
                    table.Cell().Element(OpenCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
                    return;
                }

                if (row.RowType == StatementRowType.ClosingBalance)
                {
                    static IContainer CloseCell(IContainer c) => c
                        .Background("#ECFDF5").BorderTop(1.5f).BorderColor("#0F766E")
                        .BorderBottom(1f).BorderColor("#0F766E")
                        .PaddingVertical(4f).PaddingHorizontal(2.5f).AlignMiddle();

                    table.Cell().Element(CloseCell).Text(RowTypeLabel(row.RowType)).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(CloseCell).Text(string.Empty);
                    table.Cell().Element(CloseCell).ContentFromLeftToRight().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    table.Cell().Element(CloseCell).Text(desc).SemiBold().FontColor("#0F766E");
                    table.Cell().ColumnSpan(7).Element(CloseCell).Text(string.Empty);
                    table.Cell().Element(CloseCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(CloseCell).AlignRight().Text(string.Empty);
                    table.Cell().Element(CloseCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(CloseCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
                    return;
                }

                if (row.RowType == StatementRowType.Item)
                {
                    static IContainer ItemCell(IContainer c) => c
                        .Background("#FFFFFF").BorderBottom(0.4f).BorderColor("#E2E8F0")
                        .PaddingVertical(2.5f).PaddingHorizontal(2.5f).AlignMiddle();

                    var prodName = string.IsNullOrWhiteSpace(row.ProductCode)
                        ? (isRtl ? row.ProductNameAr : row.ProductNameEn) ?? string.Empty
                        : $"{row.ProductCode} - {(isRtl ? (row.ProductNameAr ?? row.ProductNameEn) : (row.ProductNameEn ?? row.ProductNameAr))}";
                    var unitName = isRtl ? (row.UnitNameAr ?? row.UnitNameEn ?? string.Empty) : (row.UnitNameEn ?? row.UnitNameAr ?? string.Empty);

                    table.Cell().Element(ItemCell).Text(RowTypeLabel(row.RowType)).FontSize(7f).FontColor("#64748B");
                    table.Cell().Element(ItemCell).ContentFromLeftToRight().Text(row.DocumentNumber ?? string.Empty).FontSize(7f);
                    table.Cell().Element(ItemCell).ContentFromLeftToRight().Column(dt =>
                    {
                        dt.Item().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                        dt.Item().Text(FmtTime(row.TransactionDateUtc)).FontSize(6.8f).FontColor("#64748B");
                    });
                    table.Cell().Element(ItemCell).Text(desc).FontSize(7f).FontColor("#475569");
                    // Full product name wrapping — never silently truncate
                    table.Cell().Element(ItemCell).Text(prodName).FontSize(7.2f);
                    table.Cell().Element(ItemCell).Text(unitName).FontSize(7f).FontColor("#475569");
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(FmtQty(row.Quantity));
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.UnitPrice));
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(row.LineDiscountAmount is > 0 ? FmtMoney(row.LineDiscountAmount) : string.Empty);
                    // Purchase return item LineTaxAmount is 0 -> blank cell (authoritative TaxAmount on DocumentTotal)
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(row.LineTaxAmount is > 0 ? FmtMoney(row.LineTaxAmount) : string.Empty);
                    table.Cell().Element(ItemCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.LineTotal)).SemiBold();
                    // Financial movement columns intentionally empty on Item rows
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    table.Cell().Element(ItemCell).Text(string.Empty);
                    return;
                }

                if (row.RowType == StatementRowType.DocumentTotal)
                {
                    static IContainer TotalCell(IContainer c) => c
                        .Background("#F8FAFC").BorderTop(0.75f).BorderColor("#94A3B8")
                        .BorderBottom(1.25f).BorderColor("#64748B")
                        .PaddingVertical(3f).PaddingHorizontal(2.5f).AlignMiddle();

                    table.Cell().Element(TotalCell).Text(RowTypeLabel(row.RowType)).FontSize(7f).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(TotalCell).ContentFromLeftToRight().Text(row.DocumentNumber ?? string.Empty).FontSize(7f).SemiBold();
                    table.Cell().Element(TotalCell).ContentFromLeftToRight().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    table.Cell().Element(TotalCell).Text(desc).FontSize(7f).SemiBold();
                    table.Cell().ColumnSpan(4).Element(TotalCell).Text(isRtl ? "إجمالي المستند" : "Document Total").FontSize(7f).FontColor("#475569").SemiBold();
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(row.HeaderDiscountAmount is > 0 ? FmtMoney(row.HeaderDiscountAmount) : string.Empty).FontSize(7f);
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(row.DocumentTaxAmount is > 0 ? FmtMoney(row.DocumentTaxAmount) : string.Empty).FontSize(7f);
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.DocumentTotal)).SemiBold().FontColor("#0F172A");
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Debit)).SemiBold().FontColor("#92400E");
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Credit)).SemiBold().FontColor("#0F766E");
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold();
                    table.Cell().Element(TotalCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
                    return;
                }

                // Transaction (single-row financial movement)
                static IContainer TxCell(IContainer c) => c
                    .Background("#FFFFFF").BorderBottom(0.6f).BorderColor("#CBD5E1")
                    .PaddingVertical(3f).PaddingHorizontal(2.5f).AlignMiddle();

                table.Cell().Element(TxCell).Text(RowTypeLabel(row.RowType)).FontSize(7f).FontColor("#475569");
                table.Cell().Element(TxCell).ContentFromLeftToRight().Text(row.DocumentNumber ?? string.Empty).FontSize(7f);
                table.Cell().Element(TxCell).ContentFromLeftToRight().Column(dt =>
                {
                    dt.Item().Text(FmtDate(row.TransactionDateUtc)).FontSize(7f);
                    dt.Item().Text(FmtTime(row.TransactionDateUtc)).FontSize(6.8f).FontColor("#64748B");
                });
                table.Cell().Element(TxCell).Text(desc).FontSize(7f).SemiBold();
                table.Cell().ColumnSpan(7).Element(TxCell).Text(string.Empty);
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Debit)).FontColor("#92400E");
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.Credit)).FontColor("#0F766E");
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.BalanceAfter)).SemiBold();
                table.Cell().Element(TxCell).AlignRight().ContentFromLeftToRight().Text(FmtMoney(row.RefundBalanceAfter)).SemiBold().FontColor("#92400E");
            });
        }

        var bytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.MarginHorizontal(16);
                page.MarginVertical(14);
                page.DefaultTextStyle(x => x.FontSize(7.5f).FontColor("#1E293B"));

                if (isRtl)
                    page.ContentFromRightToLeft();

                page.Header().PaddingBottom(6).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(info =>
                        {
                            info.Item().Text(model.Title).FontSize(13).SemiBold().FontColor("#0F766E");
                            info.Item().PaddingTop(2).Row(meta =>
                            {
                                meta.AutoItem().Text(isRtl ? "المورد: " : "Supplier: ").SemiBold().FontSize(7.5f);
                                meta.AutoItem().Text(model.SupplierDisplay).FontSize(7.5f);
                                meta.AutoItem().PaddingHorizontal(8).Text("|").FontColor("#94A3B8").FontSize(7.5f);
                                meta.AutoItem().PaddingRight(isRtl ? 0 : 4).PaddingLeft(isRtl ? 4 : 0).Text(isRtl ? "الفترة: " : "Period: ").SemiBold().FontSize(7.5f);
                                meta.AutoItem().ContentFromLeftToRight().Text(model.PeriodDisplay).FontSize(7.5f);
                            });
                        });
                        row.ConstantItem(140).AlignRight().ContentFromLeftToRight()
                            .Text($"{DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC")
                            .FontSize(7f).FontColor("#64748B");
                    });

                    col.Item().PaddingTop(5).Row(cards =>
                    {
                        void SummaryCard(string label, decimal amount, string bg, string border, string textColor)
                        {
                            cards.RelativeItem().PaddingHorizontal(2)
                                .Background(bg).Border(0.75f).BorderColor(border).PaddingVertical(3).PaddingHorizontal(6)
                                .Column(c =>
                                {
                                    c.Item().Text(label).FontSize(7f).FontColor("#475569");
                                    c.Item().ContentFromLeftToRight().Text(amount.ToString("N2")).FontSize(8.5f).SemiBold().FontColor(textColor);
                                });
                        }

                        SummaryCard(isRtl ? "رصيد افتتاحي (المستحق للمورد)" : "Opening Payable", model.OpeningPayableBalance, "#F8FAFC", "#CBD5E1", "#0F172A");
                        SummaryCard(isRtl ? "رصيد افتتاحي (مستحق لنا من المورد)" : "Opening Refund Rec.", model.OpeningRefundReceivableBalance, "#FFFBEB", "#FCD34D", "#92400E");
                        SummaryCard(isRtl ? "رصيد ختامي (المستحق للمورد)" : "Closing Payable", model.ClosingPayableBalance, "#ECFDF5", "#0F766E", "#0F766E");
                        SummaryCard(isRtl ? "رصيد ختامي (مستحق لنا من المورد)" : "Closing Refund Rec.", model.ClosingRefundReceivableBalance, "#FFFBEB", "#F59E0B", "#92400E");
                    });

                    col.Item().PaddingTop(3).Text(legend).FontSize(7f).FontColor("#475569");
                });

                page.Content().Table(outer =>
                {
                    outer.ColumnsDefinition(def => def.RelativeColumn());

                    outer.Header(header =>
                    {
                        header.Cell().Table(hdrTable =>
                        {
                            hdrTable.ColumnsDefinition(DefineColumns);

                            static IContainer GroupCell(IContainer c) => c
                                .Background("#E2E8F0").Border(0.5f).BorderColor("#CBD5E1")
                                .PaddingVertical(3).PaddingHorizontal(3).AlignCenter().AlignMiddle();

                            hdrTable.Cell().ColumnSpan(4).Element(GroupCell)
                                .Text(isRtl ? "بيانات المستند" : "Document Information").FontSize(7.2f).SemiBold();
                            hdrTable.Cell().ColumnSpan(7).Element(GroupCell)
                                .Text(isRtl ? "تفاصيل الصنف" : "Item Details").FontSize(7.2f).SemiBold();
                            hdrTable.Cell().ColumnSpan(4).Element(GroupCell)
                                .Text(isRtl ? "الملخص المالي" : "Financial Summary").FontSize(7.2f).SemiBold();

                            static IContainer ColHeaderCell(IContainer c) => c
                                .Background("#F1F5F9").BorderBottom(1f).BorderColor("#94A3B8")
                                .PaddingVertical(3).PaddingHorizontal(2.5f).AlignMiddle();

                            string[] colHeaders = isRtl
                                ? ["النوع", "رقم المستند", "التاريخ", "البيان", "الصنف", "الوحدة", "ك", "س", "خ", "ض", "إج", "مدين", "دائن", "المستحق للمورد", "مستحق لنا من المورد"]
                                : ["Type", "Doc #", "Date", "Description", "Product", "Unit", "Qty", "Price", "Disc.", "Tax", "Total", "Debit", "Credit", "Payable Bal.", "Refund Rec."];

                            for (var i = 0; i < colHeaders.Length; i++)
                            {
                                var isNumeric = i >= 6;
                                var cell = hdrTable.Cell().Element(ColHeaderCell);
                                (isNumeric ? cell.AlignRight() : cell.AlignLeft())
                                    .Text(colHeaders[i]).FontSize(7f).SemiBold().FontColor("#334155");
                            }
                        });
                    });

                    foreach (var block in groupedBlocks)
                    {
                        if (block.Count > 1 && block.Count <= 8)
                        {
                            outer.Cell().ShowEntire().Column(grp =>
                            {
                                foreach (var r in block)
                                    RenderSingleRowTable(grp.Item(), r);
                            });
                        }
                        else
                        {
                            foreach (var r in block)
                                RenderSingleRowTable(outer.Cell(), r);
                        }
                    }
                });

                page.Footer().PaddingTop(4).Row(footer =>
                {
                    footer.RelativeItem().Text(legend).FontSize(7f).FontColor("#475569");
                    footer.ConstantItem(80).AlignRight().ContentFromLeftToRight().Text(txt =>
                    {
                        txt.Span("Page ").FontSize(7f).FontColor("#475569");
                        txt.CurrentPageNumber().FontSize(7f).SemiBold();
                        txt.Span(" / ").FontSize(7f).FontColor("#475569");
                        txt.TotalPages().FontSize(7f).SemiBold();
                    });
                });
            });
        }).GeneratePdf();

        return new ExportFileResponse(
            $"{model.FileNamePrefix}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.pdf",
            "application/pdf",
            bytes);
    }
}
