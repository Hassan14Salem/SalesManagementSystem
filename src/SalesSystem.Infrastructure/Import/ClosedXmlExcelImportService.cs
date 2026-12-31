using System.Text.RegularExpressions;
using ClosedXML.Excel;
using SalesSystem.Application.Abstractions.Import;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Infrastructure.Import;

public sealed partial class ClosedXmlExcelImportService : IExcelImportService
{
    public ExportFileResponse GenerateTemplate(ImportType importType)
    {
        using var workbook = new XLWorkbook();
        var (sheetName, fileNamePrefix, columns, sampleRows) = GetTemplateDefinition(importType);
        var worksheet = workbook.Worksheets.Add(sheetName);

        // Header style
        for (var i = 0; i < columns.Count; i++)
        {
            var cell = worksheet.Cell(1, i + 1);
            cell.Value = columns[i].Header;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E293B");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            cell.Style.Border.BottomBorderColor = XLColor.FromHtml("#0F172A");

            if (!string.IsNullOrWhiteSpace(columns[i].Description))
            {
                cell.GetComment().AddText(columns[i].Description);
            }
        }

        // Sample rows
        for (var r = 0; r < sampleRows.Count; r++)
        {
            var rowData = sampleRows[r];
            for (var c = 0; c < rowData.Count; c++)
            {
                var cell = worksheet.Cell(r + 2, c + 1);
                cell.Value = rowData[c];
                cell.Style.Font.FontColor = XLColor.FromHtml("#334155");
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#E2E8F0");
            }
        }

        worksheet.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        return new ExportFileResponse(
            $"{fileNamePrefix}_Template.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ms.ToArray());
    }

    public Result<RawExcelData> ParseSheet(Stream excelStream)
    {
        try
        {
            using var workbook = new XLWorkbook(excelStream);
            var worksheet = workbook.Worksheets.FirstOrDefault();
            if (worksheet is null)
            {
                return Result<RawExcelData>.Failure("Import.EmptyFile", "The provided Excel file has no worksheets.", ErrorType.Validation);
            }

            var firstRow = worksheet.FirstRowUsed();
            if (firstRow is null)
            {
                return Result<RawExcelData>.Failure("Import.EmptySheet", "The worksheet contains no data.", ErrorType.Validation);
            }

            var lastCol = firstRow.LastCellUsed()?.Address.ColumnNumber ?? 0;
            if (lastCol == 0)
            {
                return Result<RawExcelData>.Failure("Import.NoColumns", "No column headers found in row 1.", ErrorType.Validation);
            }

            var headers = new List<string>();
            var headerKeyToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (var c = 1; c <= lastCol; c++)
            {
                var val = firstRow.Cell(c).GetString().Trim();
                if (string.IsNullOrWhiteSpace(val))
                    continue;

                headers.Add(val);
                var normalized = NormalizeHeaderKey(val);
                if (!headerKeyToIndex.ContainsKey(normalized))
                {
                    headerKeyToIndex[normalized] = c;
                }
            }

            if (headers.Count == 0)
            {
                return Result<RawExcelData>.Failure("Import.NoHeaders", "No column headers detected in the first row.", ErrorType.Validation);
            }

            var rows = new List<RawExcelRow>();
            var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 1;

            for (var r = firstRow.RowNumber() + 1; r <= lastRow; r++)
            {
                var row = worksheet.Row(r);
                if (row.IsEmpty())
                    continue;

                var cells = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                var hasAnyValue = false;

                foreach (var (key, colIdx) in headerKeyToIndex)
                {
                    var cell = row.Cell(colIdx);
                    var text = cell.GetString().Trim();
                    if (!string.IsNullOrEmpty(text))
                        hasAnyValue = true;

                    cells[key] = text;
                }

                if (hasAnyValue)
                {
                    rows.Add(new RawExcelRow(r, cells));
                }
            }

            return Result<RawExcelData>.Success(new RawExcelData(headers, rows));
        }
        catch (Exception ex)
        {
            return Result<RawExcelData>.Failure("Import.InvalidFormat", $"Could not read Excel file: {ex.Message}", ErrorType.Validation);
        }
    }

    public static string NormalizeHeaderKey(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var cleaned = CleanHeaderRegex().Replace(raw, string.Empty).Trim().ToLowerInvariant();
        return cleaned;
    }

    private static (string SheetName, string FileNamePrefix, IReadOnlyList<TemplateColumn> Columns, IReadOnlyList<IReadOnlyList<string>> SampleRows)
        GetTemplateDefinition(ImportType importType) => importType switch
    {
        ImportType.Categories => (
            "Categories",
            "Categories",
            [
                new("NameAr*", "Arabic Name (e.g. مشروبات)"),
                new("NameEn*", "English Name (e.g. Beverages)"),
                new("IsActive", "TRUE or FALSE (default TRUE)")
            ],
            [
                ["مشروبات", "Beverages", "TRUE"],
                ["سناكس ومسليات", "Snacks", "TRUE"]
            ]
        ),
        ImportType.Units => (
            "Units",
            "Units",
            [
                new("NameAr*", "Arabic Name (e.g. قطعة)"),
                new("NameEn*", "English Name (e.g. Piece)"),
                new("IsActive", "TRUE or FALSE (default TRUE)")
            ],
            [
                ["قطعة", "Piece", "TRUE"],
                ["صندوق", "Box", "TRUE"],
                ["كيلوغرام", "Kilogram", "TRUE"]
            ]
        ),
        ImportType.Warehouses => (
            "Warehouses",
            "Warehouses",
            [
                new("Code*", "Unique Warehouse Code (e.g. WH-MAIN)"),
                new("NameAr*", "Arabic Name"),
                new("NameEn*", "English Name"),
                new("Type*", "Main or SubWarehouse"),
                new("Description", "Optional description"),
                new("IsActive", "TRUE or FALSE (default TRUE)")
            ],
            [
                ["WH-MAIN", "المستودع الرئيسي", "Main Warehouse", "Main", "Central distribution warehouse", "TRUE"],
                ["WH-VAN01", "سيارة توزيع 1", "Van 01", "SubWarehouse", "Sales and distribution van 01", "TRUE"]
            ]
        ),
        ImportType.Products => (
            "Products",
            "Products",
            [
                new("Code*", "Unique Product Code (e.g. PRD-COLA)"),
                new("NameAr*", "Arabic Name"),
                new("NameEn*", "English Name"),
                new("CategoryName*", "Category Name in Arabic or English"),
                new("BaseUnitName*", "Base Unit Name in Arabic or English"),
                new("DefaultSellingPrice", "Standard selling price (e.g. 5.00)"),
                new("Description", "Optional product description"),
                new("IsActive", "TRUE or FALSE (default TRUE)")
            ],
            [
                ["PRD-COLA", "كوكاكولا 330 مل", "Coca-Cola 330ml", "Beverages", "Piece", "3.50", "Can 330ml", "TRUE"],
                ["PRD-CHIP", "بطاطس شيبسي 50 جم", "Potato Chips 50g", "Snacks", "Piece", "2.00", "Bag 50g", "TRUE"]
            ]
        ),
        ImportType.Customers => (
            "Customers",
            "Customers",
            [
                new("Code*", "Unique Customer Code (e.g. CUST-001)"),
                new("NameAr*", "Arabic Name"),
                new("NameEn*", "English Name"),
                new("Phone", "Primary Phone"),
                new("Email", "Email address"),
                new("AreaName", "Optional Area Name (defaults to system area)"),
                new("DetailedAddress", "Physical street/store address"),
                new("CreditLimit", "Credit limit amount (default 0)"),
                new("IsActive", "TRUE or FALSE (default TRUE)")
            ],
            [
                ["CUST-001", "سوبر ماركت الأمل", "Al-Amal Supermarket", "+966501234567", "alamal@example.com", "Al-Olaya", "King Fahd Road, Riyadh", "50000", "TRUE"],
                ["CUST-002", "بقالة النور", "Al-Noor Grocery", "+966509876543", "alnoor@example.com", "Al-Malaz", "Salahuddin St, Riyadh", "10000", "TRUE"]
            ]
        ),
        ImportType.Suppliers => (
            "Suppliers",
            "Suppliers",
            [
                new("Code*", "Unique Supplier Code (e.g. SUPP-001)"),
                new("NameAr*", "Arabic Name"),
                new("NameEn*", "English Name"),
                new("Phone", "Primary Phone"),
                new("Email", "Email address"),
                new("AreaName", "Optional Area Name (defaults to system area)"),
                new("DetailedAddress", "Physical warehouse/office address"),
                new("IsActive", "TRUE or FALSE (default TRUE)")
            ],
            [
                ["SUPP-001", "شركة التوزيع الوطنية", "National Distribution Co", "+966112345678", "national@example.com", "Industrial City", "2nd Industrial City, Riyadh", "TRUE"],
                ["SUPP-002", "مؤسسة الأغذية المتحدة", "United Food Est", "+966123456789", "sales@unitedfood.example.com", "Al-Sulay", "Eastern Ring, Riyadh", "TRUE"]
            ]
        ),
        ImportType.InventoryOpeningBalance => (
            "InventoryOpening",
            "InventoryOpeningBalances",
            [
                new("WarehouseCode*", "Warehouse Code (Main or Sub-warehouse)"),
                new("ProductCode*", "Existing Product Code"),
                new("UnitName*", "Unit Name (Base Unit or valid unit)"),
                new("Quantity*", "Opening quantity (> 0)"),
                new("UnitCost*", "Opening unit cost (>= 0)"),
                new("StockStatus*", "Available, Damaged, or Expired"),
                new("BatchNumber", "Optional batch number"),
                new("ExpiryDate", "Optional expiry date (YYYY-MM-DD)"),
                new("Notes", "Optional line notes")
            ],
            [
                ["WH-MAIN", "PRD-COLA", "Piece", "500", "2.50", "Available", "B-202611", "2027-11-30", "Main warehouse initial stock"],
                ["WH-VAN01", "PRD-COLA", "Piece", "50", "2.50", "Available", "B-202611", "2027-11-30", "Van 01 opening stock"]
            ]
        ),
        ImportType.FinancialOpeningBalance => (
            "FinancialOpening",
            "FinancialOpeningBalances",
            [
                new("OpeningType*", "CustomerReceivable, SupplierPayable, CashTreasury, or BankAccount"),
                new("Code*", "Customer Code, Supplier Code, or Bank Account Code (blank for CashTreasury)"),
                new("DocumentDate*", "Opening Date (YYYY-MM-DD)"),
                new("Amount*", "Opening balance amount (> 0)"),
                new("Notes", "Optional notes")
            ],
            [
                ["CustomerReceivable", "CUST-001", "2026-01-01", "15000", "Customer initial receivable balance"],
                ["SupplierPayable", "SUPP-001", "2026-01-01", "25000", "Supplier initial payable balance"],
                ["CashTreasury", "", "2026-01-01", "50000", "Main cash treasury opening float"],
                ["BankAccount", "BANK-01", "2026-01-01", "100000", "Bank account initial balance"]
            ]
        ),
        _ => throw new ArgumentOutOfRangeException(nameof(importType), importType, null)
    };

    [GeneratedRegex(@"[\*\(\)\s\-_]+")]
    private static partial Regex CleanHeaderRegex();

    private sealed record TemplateColumn(string Header, string Description);
}
