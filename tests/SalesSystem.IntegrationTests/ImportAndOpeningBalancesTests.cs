using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Import;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class ImportAndOpeningBalancesTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData(ImportType.Products)]
    [InlineData(ImportType.Categories)]
    [InlineData(ImportType.Units)]
    [InlineData(ImportType.Warehouses)]
    [InlineData(ImportType.Customers)]
    [InlineData(ImportType.Suppliers)]
    [InlineData(ImportType.InventoryOpeningBalance)]
    [InlineData(ImportType.FinancialOpeningBalance)]
    public async Task GetTemplate_ReturnsValidExcelFile(ImportType type)
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var response = await admin.GetAsync($"api/v1/import/template/{(int)type}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", response.Content.Headers.ContentType!.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(bytes);

        using var ms = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(ms);
        Assert.Single(workbook.Worksheets);
    }

    [Fact]
    public async Task MasterData_PreviewAndCommit_WorksCorrectly()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // 1. Create an Excel file in memory for Categories
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Categories");
        sheet.Cell(1, 1).Value = "NameAr*";
        sheet.Cell(1, 2).Value = "NameEn*";
        sheet.Cell(1, 3).Value = "IsActive";

        sheet.Cell(2, 1).Value = "أجهزة كهربائية";
        sheet.Cell(2, 2).Value = "Electronics";
        sheet.Cell(2, 3).Value = "TRUE";

        sheet.Cell(3, 1).Value = "أجهزة منزلية";
        sheet.Cell(3, 2).Value = "Home Appliances";
        sheet.Cell(3, 3).Value = "TRUE";

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        ms.Position = 0;

        // 2. Test Preview endpoint with multipart file
        using var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(ms.ToArray());
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(fileContent, "file", "Categories.xlsx");

        var previewRes = await admin.PostAsync("api/v1/import/preview/Categories", content);
        Assert.Equal(HttpStatusCode.OK, previewRes.StatusCode);

        // 3. Commit Categories
        var commitCategories = new List<CategoryImportRowDto>
        {
            new("أجهزة كهربائية", "Electronics", true),
            new("أجهزة منزلية", "Home Appliances", true)
        };

        var commitRes = await admin.PostAsJsonAsync("api/v1/import/commit", new CommitImportRequest(
            ImportType.Categories,
            "Categories.xlsx",
            JsonSerializer.Serialize(commitCategories)));

        Assert.Equal(HttpStatusCode.OK, commitRes.StatusCode);
        var commitOutcome = await commitRes.Content.ReadFromJsonAsync<CommitImportResultDto>();
        Assert.NotNull(commitOutcome);
        Assert.Equal(2, commitOutcome!.SuccessCount);

        // Verify categories exist
        var catsRes = await admin.GetFromJsonAsync<PagedResult<ProductCategoryDto>>("api/v1/categories");
        Assert.Contains(catsRes!.Items, c => c.NameEn == "Electronics");
        Assert.Contains(catsRes.Items, c => c.NameEn == "Home Appliances");
    }

    [Fact]
    public async Task InventoryOpeningBalance_CanImportAndPost_ForMainAndSubWarehouse()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // 1. Seed base fixtures (Category, Unit, Product, Main Warehouse, Sub-Warehouse)
        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أغذية", "Food", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("علبة", "Can", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var mainWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest("WH-M1", "المستودع الرئيسي", "Main WH", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();
        var subWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest("WH-V1", "سيارة توزيع 1", "Van 01", WarehouseType.SubWarehouse, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest("PRD-JUICE", "عصير تفاح", "Apple Juice", null, cat!.Id, unit!.Id, 10m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        // 2. Commit opening balance for Main Warehouse (100 units @ 5.00) and Sub-Warehouse (20 units @ 5.00)
        var openingRows = new List<InventoryOpeningBalanceRowDto>
        {
            new(mainWh!.Code, prod!.Code, unit.NameEn, 100m, 5.00m, "Available", "BATCH-001", DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), "Main WH opening stock"),
            new(subWh!.Code, prod.Code, unit.NameEn, 20m, 5.00m, "Available", "BATCH-001", DateOnly.FromDateTime(DateTime.UtcNow.AddYears(1)), "Van 01 opening stock")
        };

        var commitRes = await admin.PostAsJsonAsync("api/v1/import/commit", new CommitImportRequest(
            ImportType.InventoryOpeningBalance,
            "InventoryOpening.xlsx",
            JsonSerializer.Serialize(openingRows)));

        Assert.Equal(HttpStatusCode.OK, commitRes.StatusCode);
        var commitOutcome = await commitRes.Content.ReadFromJsonAsync<CommitImportResultDto>();
        Assert.NotNull(commitOutcome);
        Assert.Equal(2, commitOutcome!.SuccessCount);

        // 3. Verify stock balances
        var mainBalances = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={mainWh.Id}");
        Assert.Contains(mainBalances!.Items, b => b.ProductId == prod.Id && b.QuantityOnHand == 100m && b.AverageCost == 5.00m);

        var subBalances = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={subWh.Id}");
        Assert.Contains(subBalances!.Items, b => b.ProductId == prod.Id && b.QuantityOnHand == 20m && b.AverageCost == 5.00m);

        // 4. Verify inventory documents created with OpeningBalance type
        var docs = await admin.GetFromJsonAsync<PagedResult<InventoryDocumentDto>>($"api/v1/inventory/documents?documentType={(int)InventoryDocumentType.OpeningBalance}");
        Assert.Equal(2, docs!.Items.Count);
        Assert.All(docs.Items, d => Assert.Equal(DocumentStatus.Approved, d.Status));

        // 5. Verify stock ledger records direction = Inbound, reference = InventoryOpeningBalance
        var ledger = await admin.GetFromJsonAsync<PagedResult<StockTransactionDto>>($"api/v1/inventory/ledger?referenceType={(int)StockReferenceType.InventoryOpeningBalance}");
        Assert.Equal(2, ledger!.Items.Count);
        Assert.All(ledger.Items, l =>
        {
            Assert.Equal(StockMovementDirection.Inbound, l.Direction);
            Assert.Equal(5.00m, l.UnitCost);
        });
    }

    [Fact]
    public async Task FinancialOpeningBalance_CanImportAndPost_CustomerSupplierTreasuryAndBank()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // 1. Seed Customer, Supplier, and Bank Account
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("السعودية", "Saudi Arabia", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "الرياض", "Riyadh", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "العليا", "Olaya", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-OPEN1", "مندوب رصيد افتتاحي", "Opening Rep", "0501112223", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-OPEN1", "عميل رصيد افتتاحي", "Opening Customer", "0501112233", null, area!.Id, "Olaya St", 0m, true, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUPP-OPEN1", "مورد رصيد افتتاحي", "Opening Supplier", "0504445566", null, area.Id, "Olaya St", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var bank = await (await admin.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BANK-ALRAJHI", "مصرف الراجحي", "Al Rajhi Bank", "SA1234567890123456789012", null, "Olaya Branch", true)))
            .Content.ReadFromJsonAsync<BankAccountDto>();

        // 2. Commit Financial Opening Balances
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var rows = new List<FinancialOpeningBalanceRowDto>
        {
            new("CustomerReceivable", customer!.Code, today, 12500m, "Opening receivable"),
            new("SupplierPayable", supplier!.Code, today, 8000m, "Opening payable"),
            new("CashTreasury", "", today, 25000m, "Opening cash float"),
            new("BankAccount", bank!.Code, today, 75000m, "Opening bank balance")
        };

        var commitRes = await admin.PostAsJsonAsync("api/v1/import/commit", new CommitImportRequest(
            ImportType.FinancialOpeningBalance,
            "FinancialOpening.xlsx",
            JsonSerializer.Serialize(rows)));

        Assert.Equal(HttpStatusCode.OK, commitRes.StatusCode);
        var commitOutcome = await commitRes.Content.ReadFromJsonAsync<CommitImportResultDto>();
        Assert.NotNull(commitOutcome);
        Assert.Equal(4, commitOutcome!.SuccessCount);

        // 3. Verify Customer Balance
        var custCredit = await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{customer.Id}/credit-status");
        Assert.Equal(12500m, custCredit!.ReceivableBalance);

        // 4. Verify Supplier Balance
        var suppBalancesRes = await admin.GetFromJsonAsync<PagedResult<SupplierBalanceDto>>($"api/v1/purchasing/suppliers/balances?supplierId={supplier.Id}");
        var suppBalance = suppBalancesRes!.Items.First(s => s.SupplierId == supplier.Id);
        Assert.Equal(8000m, suppBalance.PayableBalance);

        // 5. Verify Treasury Balance
        var treasury = await admin.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury");
        Assert.Equal(25000m, treasury!.CurrentBalance);

        // 6. Verify Bank Account Balance
        var bankRefreshed = await admin.GetFromJsonAsync<BankAccountDto>($"api/v1/financial/bank-accounts/{bank.Id}");
        Assert.Equal(75000m, bankRefreshed!.CurrentBalance);

        // 7. Verify Opening Balance Summary endpoint
        var summaryRes = await admin.GetFromJsonAsync<OpeningBalanceSummaryDto>("api/v1/opening-balances/summary");
        Assert.NotNull(summaryRes);
        Assert.Equal(12500m, summaryRes!.CustomerReceivableTotal);
        Assert.Equal(8000m, summaryRes.SupplierPayableTotal);
        Assert.Equal(25000m, summaryRes.CashTreasuryTotal);
        Assert.Equal(75000m, summaryRes.BankAccountTotal);
    }

    [Fact]
    public async Task DirectOpeningBalance_Endpoints_CreateApprovedRecords()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // 1. Setup master data
        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أدوات", "Tools", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("حبة", "Item", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var wh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest("WH-DIR", "مستودع مباشر", "Direct WH", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();
        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest("PRD-HAMMER", "شاكوش", "Hammer", null, cat!.Id, unit!.Id, 50m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        // 2. Direct Inventory Opening Balance
        var invRes = await admin.PostAsJsonAsync("api/v1/opening-balances/inventory", new CreateInventoryOpeningBalanceRequest(
            wh!.Id,
            DateOnly.FromDateTime(DateTime.UtcNow),
            "IOB-DIRECT-01",
            "Direct opening balance test",
            [
                new CreateInventoryOpeningBalanceLineRequest(
                    prod!.Id,
                    null,
                    "BATCH-H1",
                    DateOnly.FromDateTime(DateTime.UtcNow.AddYears(2)),
                    unit.Id,
                    30m,
                    25.00m,
                    StockStatus.Available,
                    "Opening stock line")
            ]));

        Assert.Equal(HttpStatusCode.Created, invRes.StatusCode);
        var invDoc = await invRes.Content.ReadFromJsonAsync<InventoryDocumentDetailDto>();
        Assert.NotNull(invDoc);
        Assert.Equal(DocumentStatus.Approved, invDoc!.Status);

        // Verify stock balance exists
        var bal = await admin.GetFromJsonAsync<PagedResult<StockBalanceDto>>($"api/v1/inventory/balances?warehouseId={wh.Id}");
        Assert.Contains(bal!.Items, b => b.ProductId == prod.Id && b.QuantityOnHand == 30m && b.AverageCost == 25.00m);

        // 3. Direct Financial Opening Balance
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("السعودية", "Saudi Arabia", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "جدة", "Jeddah", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الحمراء", "Al-Hamra", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep2 = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-DIR1", "مندوب مباشر", "Direct Rep", "0502223334", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var cust = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-DIR1", "عميل مباشر", "Direct Customer", "0559998877", null, area!.Id, "Corniche", 0m, true, rep2!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var finRes = await admin.PostAsJsonAsync("api/v1/opening-balances/financial", new CreateFinancialOpeningBalanceRequest(
            FinancialOpeningType.CustomerReceivable,
            cust!.Id,
            null,
            null,
            DateOnly.FromDateTime(DateTime.UtcNow),
            4500m,
            "Direct customer opening balance"));

        Assert.Equal(HttpStatusCode.Created, finRes.StatusCode);
        var finVoucher = await finRes.Content.ReadFromJsonAsync<FinancialVoucherDto>();
        Assert.NotNull(finVoucher);
        Assert.Equal(DocumentStatus.Approved, finVoucher!.Status);

        // Verify Customer balance updated
        var custCredit = await admin.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{cust.Id}/credit-status");
        Assert.Equal(4500m, custCredit!.ReceivableBalance);
    }
}
