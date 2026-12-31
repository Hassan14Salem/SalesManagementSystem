using ClosedXML.Excel;
using SalesSystem.Contracts.Enums;
using SalesSystem.Infrastructure.Import;
using Xunit;

namespace SalesSystem.UnitTests.Import;

public sealed class ExcelImportServiceTests
{
    private readonly ClosedXmlExcelImportService _service = new();

    [Theory]
    [InlineData(ImportType.Categories)]
    [InlineData(ImportType.Units)]
    [InlineData(ImportType.Warehouses)]
    [InlineData(ImportType.Products)]
    [InlineData(ImportType.Customers)]
    [InlineData(ImportType.Suppliers)]
    [InlineData(ImportType.InventoryOpeningBalance)]
    [InlineData(ImportType.FinancialOpeningBalance)]
    public void GenerateTemplate_ReturnsValidExcelFile_WithExpectedHeadersAndSamples(ImportType type)
    {
        var result = _service.GenerateTemplate(type);

        Assert.NotNull(result);
        Assert.EndsWith(".xlsx", result.FileName);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", result.ContentType);
        Assert.NotEmpty(result.Content);

        using var ms = new MemoryStream(result.Content);
        using var workbook = new XLWorkbook(ms);
        Assert.Single(workbook.Worksheets);

        var sheet = workbook.Worksheets.First();
        var headerRow = sheet.Row(1);
        Assert.False(headerRow.IsEmpty());

        // Should have at least one sample row below header
        var row2 = sheet.Row(2);
        Assert.False(row2.IsEmpty());
    }

    [Fact]
    public void ParseSheet_WithValidExcel_ReturnsStructuredData()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("TestSheet");
        sheet.Cell(1, 1).Value = "Code*";
        sheet.Cell(1, 2).Value = "NameAr*";
        sheet.Cell(1, 3).Value = "NameEn*";

        sheet.Cell(2, 1).Value = "ITEM-01";
        sheet.Cell(2, 2).Value = "صنف 1";
        sheet.Cell(2, 3).Value = "Item 1";

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        ms.Position = 0;

        var parseResult = _service.ParseSheet(ms);

        Assert.True(parseResult.IsSuccess);
        var data = parseResult.Value!;
        Assert.Equal(3, data.Headers.Count);
        Assert.Single(data.Rows);
        Assert.Equal("ITEM-01", data.Rows[0].Cells["code"]);
        Assert.Equal("صنف 1", data.Rows[0].Cells["namear"]);
        Assert.Equal("Item 1", data.Rows[0].Cells["nameen"]);
    }

    [Fact]
    public void ParseSheet_WithEmptyStream_ReturnsFailure()
    {
        using var ms = new MemoryStream();
        var parseResult = _service.ParseSheet(ms);

        Assert.True(parseResult.IsFailure);
        Assert.Equal("Import.InvalidFormat", parseResult.Error!.Code);
    }

    [Fact]
    public void NormalizeHeaderKey_StripsAsterisksAndSpecialCharacters()
    {
        Assert.Equal("productcode", ClosedXmlExcelImportService.NormalizeHeaderKey("Product Code*"));
        Assert.Equal("openingtypecustomerreceivable", ClosedXmlExcelImportService.NormalizeHeaderKey("OpeningType* (CustomerReceivable)"));
        Assert.Equal("unitcost", ClosedXmlExcelImportService.NormalizeHeaderKey("Unit_Cost*"));
    }
}
