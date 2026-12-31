using System.Net;
using System.Net.Http.Json;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.MasterData;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class MasterDataIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Security_UnauthenticatedGets401_UserWithoutPermissionGets403()
    {
        var anon = factory.CreateClient();
        var unauthResp = await anon.GetAsync("api/v1/countries");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        var viewer = await factory.CreateUserClientAsync(
            "viewer1", "Pass@1234",
            [Permissions.MasterData.GeographyView],
            []);

        var okResp = await viewer.GetAsync("api/v1/countries");
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        var forbiddenResp = await viewer.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt"));
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);
    }

    [Fact]
    public async Task Geography_HierarchyAndDeletionProtection_Works()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var cResp = await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("السعودية", "Saudi Arabia"));
        Assert.Equal(HttpStatusCode.Created, cResp.StatusCode);
        var country = (await cResp.Content.ReadFromJsonAsync<CountryDto>())!;

        var cityResp = await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "الرياض", "Riyadh"));
        Assert.Equal(HttpStatusCode.Created, cityResp.StatusCode);
        var city = (await cityResp.Content.ReadFromJsonAsync<CityDto>())!;

        // Cannot delete country with city
        var delCountry = await client.DeleteAsync($"api/v1/countries/{country.Id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delCountry.StatusCode);

        var areaResp = await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "العليا", "Olaya"));
        Assert.Equal(HttpStatusCode.Created, areaResp.StatusCode);
        var area = (await areaResp.Content.ReadFromJsonAsync<AreaDto>())!;

        // Cannot delete city with area
        var delCity = await client.DeleteAsync($"api/v1/cities/{city.Id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delCity.StatusCode);

        // Delete bottom-up succeeds
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"api/v1/areas/{area.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"api/v1/cities/{city.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"api/v1/countries/{country.Id}")).StatusCode);
    }

    [Fact]
    public async Task Warehouses_PreventsSecondMainWarehouse_AndEnforcesWarehouseAccess()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        var mainResp = await admin.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-MAIN", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null));
        Assert.Equal(HttpStatusCode.Created, mainResp.StatusCode);
        var mainWh = (await mainResp.Content.ReadFromJsonAsync<WarehouseDto>())!;

        // Attempt 2nd Main Warehouse -> blocked
        var secondMainResp = await admin.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-MAIN2", "رئيسي ثاني", "Second Main", WarehouseType.Main, null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, secondMainResp.StatusCode);

        // Create Sales Rep & dedicated Sub-Warehouse
        var repResp = await admin.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-01", "أحمد علي", "Ahmed Ali", "0500000000", null));
        Assert.Equal(HttpStatusCode.Created, repResp.StatusCode);
        var rep = (await repResp.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var subResp = await admin.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-CAR1", "سيارة أحمد", "Ahmed Van", WarehouseType.SubWarehouse, rep.Id));
        Assert.Equal(HttpStatusCode.Created, subResp.StatusCode);
        var subWh = (await subResp.Content.ReadFromJsonAsync<WarehouseDto>())!;

        // User scoped only to subWh cannot view mainWh
        var repUser = await factory.CreateUserClientAsync(
            "repuser", "Pass@1234",
            [Permissions.MasterData.WarehousesView],
            [subWh.Id]);

        var list = await repUser.GetFromJsonAsync<PagedResult<WarehouseDto>>("api/v1/warehouses");
        Assert.NotNull(list);
        Assert.Single(list.Items);
        Assert.Equal(subWh.Id, list.Items[0].Id);

        var forbiddenWh = await repUser.GetAsync($"api/v1/warehouses/{mainWh.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenWh.StatusCode);
    }

    [Fact]
    public async Task Catalog_ProductsUnitsBatches_AndConcurrencyAndGuards_Work()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        var cat = (await (await admin.PostAsJsonAsync("api/v1/categories",
            new CreateProductCategoryRequest("مشروبات", "Beverages"))).Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var piece = (await (await admin.PostAsJsonAsync("api/v1/units",
            new CreateUnitRequest("حبة", "Piece"))).Content.ReadFromJsonAsync<UnitDto>())!;
        var box = (await (await admin.PostAsJsonAsync("api/v1/units",
            new CreateUnitRequest("كرتون", "Box"))).Content.ReadFromJsonAsync<UnitDto>())!;

        var createProd = new CreateProductRequest(
            "PRD-100", "مياه معدنية", "Mineral Water", "500ml",
            cat.Id, piece.Id, 1.50m, true,
            [new SaveProductUnitRequest(box.Id, 24m, true, true)]);

        var prodResp = await admin.PostAsJsonAsync("api/v1/products", createProd);
        Assert.Equal(HttpStatusCode.Created, prodResp.StatusCode);
        var product = (await prodResp.Content.ReadFromJsonAsync<ProductDetailDto>())!;
        Assert.Single(product.AdditionalUnits);
        Assert.Equal(24m, product.AdditionalUnits[0].ConversionFactor);

        // Cannot delete linked Category or Unit
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/categories/{cat.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/units/{piece.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/units/{box.Id}")).StatusCode);

        // Update succeeds & changes RowVersion; stale RowVersion returns 409 Conflict
        var staleRowVersion = product.RowVersion;
        var updateResp = await admin.PutAsJsonAsync($"api/v1/products/{product.Id}", new UpdateProductRequest(
            product.Code, product.NameAr, product.NameEn, product.Description,
            cat.Id, piece.Id, 2.00m, true, staleRowVersion,
            [new SaveProductUnitRequest(box.Id, 24m, true, true)]));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var staleUpdateResp = await admin.PutAsJsonAsync($"api/v1/products/{product.Id}", new UpdateProductRequest(
            product.Code, product.NameAr, product.NameEn, product.Description,
            cat.Id, piece.Id, 3.00m, true, staleRowVersion,
            [new SaveProductUnitRequest(box.Id, 24m, true, true)]));
        Assert.Equal(HttpStatusCode.Conflict, staleUpdateResp.StatusCode);

        // Product Batch
        var batchResp = await admin.PostAsJsonAsync("api/v1/product-batches",
            new CreateProductBatchRequest(product.Id, "BATCH-01", new DateOnly(2026, 1, 1), new DateOnly(2027, 1, 1)));
        Assert.Equal(HttpStatusCode.Created, batchResp.StatusCode);
    }

    [Fact]
    public async Task Partners_PaginationSearchSorting_AndExcelPdfExport_Work()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        var country = (await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt"))).Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo"))).Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "مدينة نصر", "Nasr City"))).Content.ReadFromJsonAsync<AreaDto>())!;
        var rep = (await (await admin.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-01", "مندوب 1", "Rep 1", "01011111111", null))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        for (var i = 1; i <= 5; i++)
        {
            var resp = await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
                $"CUST-0{i}", $"عميل {i}", $"Customer {i}", $"010000000{i}", null,
                area.Id, "Street 1", i * 1000m, HasUnlimitedCredit: i == 5, SalesRepresentativeId: rep.Id));
            Assert.Equal(HttpStatusCode.Created, resp.StatusCode);
        }

        // Server-side pagination + sorting
        var page2 = await admin.GetFromJsonAsync<PagedResult<CustomerDto>>(
            "api/v1/customers?pageNumber=2&pageSize=2&sortBy=code&sortDescending=true");
        Assert.NotNull(page2);
        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(2, page2.Items.Count);
        Assert.Equal("CUST-03", page2.Items[0].Code);
        Assert.Equal("CUST-02", page2.Items[1].Code);

        // Search by code
        var searchRes = await admin.GetFromJsonAsync<PagedResult<CustomerDto>>("api/v1/customers?search=CUST-05");
        Assert.NotNull(searchRes);
        Assert.Single(searchRes.Items);
        Assert.True(searchRes.Items[0].HasUnlimitedCredit);

        // Cannot delete Area linked to Customers
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.DeleteAsync($"api/v1/areas/{area.Id}")).StatusCode);

        // Excel & PDF Exports
        var excelResp = await admin.GetAsync("api/v1/customers/export/excel");
        Assert.Equal(HttpStatusCode.OK, excelResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excelResp.Content.Headers.ContentType?.MediaType);
        Assert.True((await excelResp.Content.ReadAsByteArrayAsync()).Length > 100);

        var pdfResp = await admin.GetAsync("api/v1/customers/export/pdf?isRtl=true");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        Assert.True((await pdfResp.Content.ReadAsByteArrayAsync()).Length > 100);

        // Supplier CRUD
        var supResp = await admin.PostAsJsonAsync("api/v1/suppliers",
            new CreateSupplierRequest("SUP-01", "مورد التوريدات", "Supply Co", "0111111111", "sup@example.com", area.Id, "Industrial Zone"));
        Assert.Equal(HttpStatusCode.Created, supResp.StatusCode);
    }
}
