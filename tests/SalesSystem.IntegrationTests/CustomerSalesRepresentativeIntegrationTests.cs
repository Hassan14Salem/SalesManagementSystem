using System.Net;
using System.Net.Http.Json;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class CustomerSalesRepresentativeIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<(CountryDto Country, CityDto City, AreaDto Area, SalesRepresentativeDto RepA, SalesRepresentativeDto RepB)> SetupBaseDataAsync(HttpClient client)
    {
        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt"))).Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo"))).Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "مدينة نصر", "Nasr City"))).Content.ReadFromJsonAsync<AreaDto>())!;
        var repA = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-A", "مندوب أ", "Rep A", "0100000001", null))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var repB = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-B", "مندوب ب", "Rep B", "0100000002", null))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        return (country, city, area, repA, repB);
    }

    [Fact]
    public async Task Scenario1_CreateCustomer_WithoutSalesRepresentative_FailsValidation()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, _, _) = await SetupBaseDataAsync(client);

        var request = new CreateCustomerRequest(
            "CUST-NO-REP", "عميل بدون مندوب", "Customer No Rep", "0101111111", null,
            area.Id, "Address 1", 5000m, false, SalesRepresentativeId: 0);

        var response = await client.PostAsJsonAsync("api/v1/customers", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Scenario2_CreateCustomer_WithActiveSalesRepresentative_SucceedsAndCreatesInitialAssignment()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, repA, _) = await SetupBaseDataAsync(client);

        var request = new CreateCustomerRequest(
            "CUST-01", "عميل 1", "Customer 01", "0101111111", null,
            area.Id, "Address 1", 5000m, false, SalesRepresentativeId: repA.Id);

        var response = await client.PostAsJsonAsync("api/v1/customers", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<CustomerDto>())!;

        Assert.Equal(repA.Id, created.SalesRepresentativeId);
        Assert.Equal("REP-A", created.SalesRepresentativeCode);
        Assert.Equal("مندوب أ", created.SalesRepresentativeNameAr);

        // Verify initial assignment history
        var history = await client.GetFromJsonAsync<List<CustomerSalesRepresentativeAssignmentDto>>($"api/v1/customers/{created.Id}/rep-history");
        Assert.NotNull(history);
        var assignment = Assert.Single(history);
        Assert.Equal(created.Id, assignment.CustomerId);
        Assert.Equal(repA.Id, assignment.SalesRepresentativeId);
        Assert.Equal("REP-A", assignment.SalesRepresentativeCode);
        Assert.True(assignment.IsCurrent);
        Assert.Null(assignment.EndedAtUtc);
        Assert.Null(assignment.EndedBy);
        Assert.False(string.IsNullOrWhiteSpace(assignment.AssignedBy));
    }

    [Fact]
    public async Task Scenario3_CreateCustomer_WithInactiveSalesRepresentative_FailsBusinessRule()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, _, _) = await SetupBaseDataAsync(client);

        // Create and then deactivate a sales representative
        var repResp = await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-INACT", "مندوب غير نشط", "Inactive Rep", "0109999999", null));
        Assert.Equal(HttpStatusCode.Created, repResp.StatusCode);
        var inactiveRep = (await repResp.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var updateRepResp = await client.PutAsJsonAsync($"api/v1/sales-representatives/{inactiveRep.Id}",
            new UpdateSalesRepresentativeRequest("REP-INACT", "مندوب غير نشط", "Inactive Rep", "0109999999", null, false, inactiveRep.RowVersion));
        Assert.Equal(HttpStatusCode.OK, updateRepResp.StatusCode);

        // Attempt to create customer with inactive sales rep
        var request = new CreateCustomerRequest(
            "CUST-INACT", "عميل", "Customer Inactive Rep", "0101111111", null,
            area.Id, "Address", 5000m, false, SalesRepresentativeId: inactiveRep.Id);

        var response = await client.PostAsJsonAsync("api/v1/customers", request);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Scenario4_CreateCustomer_WithNonExistentSalesRepresentative_Fails()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, _, _) = await SetupBaseDataAsync(client);

        var request = new CreateCustomerRequest(
            "CUST-NOTFOUND", "عميل", "Customer NonExistent Rep", "0101111111", null,
            area.Id, "Address", 5000m, false, SalesRepresentativeId: 999999);

        var response = await client.PostAsJsonAsync("api/v1/customers", request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Scenario5_UpdateCustomer_WithoutChangingSalesRepresentative_PreservesExistingAssignment()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, repA, _) = await SetupBaseDataAsync(client);

        var createResp = await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-SAME", "عميل أصلي", "Original Customer", "0101111111", null,
            area.Id, "Old Address", 5000m, false, SalesRepresentativeId: repA.Id));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var customer = (await createResp.Content.ReadFromJsonAsync<CustomerDto>())!;

        // Update customer details but keep same SalesRepresentativeId
        var updateResp = await client.PutAsJsonAsync($"api/v1/customers/{customer.Id}", new UpdateCustomerRequest(
            "CUST-SAME", "عميل معدل", "Updated Customer", "0102222222", "test@cust.com",
            area.Id, "New Address", 10000m, false, repA.Id, true, customer.RowVersion));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        // Verify history has only 1 assignment row (no duplicate row created)
        var history = await client.GetFromJsonAsync<List<CustomerSalesRepresentativeAssignmentDto>>($"api/v1/customers/{customer.Id}/rep-history");
        Assert.NotNull(history);
        var assignment = Assert.Single(history);
        Assert.Equal(repA.Id, assignment.SalesRepresentativeId);
        Assert.True(assignment.IsCurrent);
        Assert.Null(assignment.EndedAtUtc);
    }

    [Fact]
    public async Task Scenario6_UpdateCustomer_WithNewSalesRepresentative_ClosesPreviousAndCreatesNewAssignment()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, repA, repB) = await SetupBaseDataAsync(client);

        var createResp = await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-CHANGE-REP", "عميل تغيير المندوب", "Rep Change Customer", "0101111111", null,
            area.Id, "Address", 5000m, false, SalesRepresentativeId: repA.Id));
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var customer = (await createResp.Content.ReadFromJsonAsync<CustomerDto>())!;

        // Update customer with REP-B
        var updateResp = await client.PutAsJsonAsync($"api/v1/customers/{customer.Id}", new UpdateCustomerRequest(
            "CUST-CHANGE-REP", "عميل تغيير المندوب", "Rep Change Customer", "0101111111", null,
            area.Id, "Address", 5000m, false, repB.Id, true, customer.RowVersion));
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updatedCustomer = (await updateResp.Content.ReadFromJsonAsync<CustomerDto>())!;
        Assert.Equal(repB.Id, updatedCustomer.SalesRepresentativeId);
        Assert.Equal("REP-B", updatedCustomer.SalesRepresentativeCode);

        // Verify history has 2 assignment records
        var history = await client.GetFromJsonAsync<List<CustomerSalesRepresentativeAssignmentDto>>($"api/v1/customers/{customer.Id}/rep-history");
        Assert.NotNull(history);
        Assert.Equal(2, history.Count);

        // Previous assignment closed
        var oldAssignment = history.First(h => h.SalesRepresentativeId == repA.Id);
        Assert.False(oldAssignment.IsCurrent);
        Assert.NotNull(oldAssignment.EndedAtUtc);
        Assert.False(string.IsNullOrWhiteSpace(oldAssignment.EndedBy));

        // New assignment active
        var newAssignment = history.First(h => h.SalesRepresentativeId == repB.Id);
        Assert.True(newAssignment.IsCurrent);
        Assert.Null(newAssignment.EndedAtUtc);
        Assert.Null(newAssignment.EndedBy);
    }

    [Fact]
    public async Task Scenario7_Invoices_RetainOriginalSalesRepresentative_WhenCustomerSalesRepresentativeChanges()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, repA, repB) = await SetupBaseDataAsync(client);

        // Warehouse & Product setup
        var whResp = await client.PostAsJsonAsync("api/v1/warehouses",
            new CreateWarehouseRequest("WH-MAIN", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true));
        var warehouse = (await whResp.Content.ReadFromJsonAsync<WarehouseDto>())!;

        var catResp = await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("تصنيف عام", "General Category", true));
        var category = (await catResp.Content.ReadFromJsonAsync<ProductCategoryDto>())!;

        var unitResp = await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true));
        var unit = (await unitResp.Content.ReadFromJsonAsync<UnitDto>())!;

        var prodResp = await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PROD-01", "منتج تجريبي", "Test Product", null, category.Id, unit.Id, 150m, true, []));
        var product = (await prodResp.Content.ReadFromJsonAsync<ProductDetailDto>())!;

        // Add initial stock via purchase invoice
        var supResp = await client.PostAsJsonAsync("api/v1/suppliers",
            new CreateSupplierRequest("SUP-01", "مورد", "Supplier", "0123456789", null, area.Id, "Address", true));
        var supplier = (await supResp.Content.ReadFromJsonAsync<SupplierDto>())!;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var pinvResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, warehouse.Id, 0m, null,
            PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(product.Id, null, unit.Id, 10m, 100m, 0m, null)],
            []));
        Assert.Equal(HttpStatusCode.Created, pinvResp.StatusCode);
        var pinv = (await pinvResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        var appResp = await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pinv.Id}/approve", new ApproveDocumentRequest(pinv.RowVersion));
        appResp.EnsureSuccessStatusCode();

        // Create customer linked to Rep A
        var custResp = await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-INV-REP", "عميل فواتير", "Invoice Customer", "0100000000", null,
            area.Id, "Address", 10000m, false, repA.Id, true));
        var customer = (await custResp.Content.ReadFromJsonAsync<CustomerDto>())!;

        // Create sales invoice for customer using Rep A
        var sinvResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, repA.Id, warehouse.Id, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, "Invoice with Rep A",
            [new SalesInvoiceLineRequest(product.Id, null, unit.Id, 2m, 150m, DiscountType.FixedAmount, 0m, null)],
            []));
        Assert.Equal(HttpStatusCode.Created, sinvResp.StatusCode);
        var invoice = (await sinvResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        Assert.Equal(repA.Id, invoice.SalesRepresentativeId);

        var sinvApproveResp = await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        sinvApproveResp.EnsureSuccessStatusCode();

        // Now change customer's sales representative to Rep B
        var updateCustResp = await client.PutAsJsonAsync($"api/v1/customers/{customer.Id}", new UpdateCustomerRequest(
            "CUST-INV-REP", "عميل فواتير", "Invoice Customer", "0100000000", null,
            area.Id, "Address", 10000m, false, repB.Id, true, customer.RowVersion));
        Assert.Equal(HttpStatusCode.OK, updateCustResp.StatusCode);

        // Verify the existing sales invoice STILL has SalesRepresentativeId == Rep A.Id
        var reloadedInvoice = await client.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{invoice.Id}");
        Assert.NotNull(reloadedInvoice);
        Assert.Equal(repA.Id, reloadedInvoice.SalesRepresentativeId);
        Assert.Equal(repA.NameAr, reloadedInvoice.SalesRepresentativeNameAr);

        // Verify customer credit status reflects the receivable balance without issues
        var creditStatus = await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{customer.Id}/credit-status");
        Assert.NotNull(creditStatus);
        Assert.Equal(300m, creditStatus.ReceivableBalance);
    }

    [Fact]
    public async Task Scenario8_CustomerAssignmentHistoryEndpoint_ReturnsAllAssignmentsInChronologicalOrder()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var (_, _, area, repA, repB) = await SetupBaseDataAsync(client);

        var repC = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-C", "مندوب ج", "Rep C", "0100000003", null))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        // 1. Initial creation with Rep A
        var createResp = await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUST-MULTI-REP", "عميل متعدد المناديب", "Multi Rep Customer", "0100000000", null,
            area.Id, "Address", 10000m, false, repA.Id, true));
        var customer = (await createResp.Content.ReadFromJsonAsync<CustomerDto>())!;

        // 2. Transition to Rep B
        var update1 = await client.PutAsJsonAsync($"api/v1/customers/{customer.Id}", new UpdateCustomerRequest(
            "CUST-MULTI-REP", "عميل متعدد المناديب", "Multi Rep Customer", "0100000000", null,
            area.Id, "Address", 10000m, false, repB.Id, true, customer.RowVersion));
        var customerV2 = (await update1.Content.ReadFromJsonAsync<CustomerDto>())!;

        // 3. Transition to Rep C
        var update2 = await client.PutAsJsonAsync($"api/v1/customers/{customer.Id}", new UpdateCustomerRequest(
            "CUST-MULTI-REP", "عميل متعدد المناديب", "Multi Rep Customer", "0100000000", null,
            area.Id, "Address", 10000m, false, repC.Id, true, customerV2.RowVersion));
        Assert.Equal(HttpStatusCode.OK, update2.StatusCode);

        // Call the rep-history endpoint
        var history = await client.GetFromJsonAsync<List<CustomerSalesRepresentativeAssignmentDto>>($"api/v1/customers/{customer.Id}/rep-history");
        Assert.NotNull(history);
        Assert.Equal(3, history.Count);

        // Chronological order verification (newest first)
        Assert.Equal(repC.Id, history[0].SalesRepresentativeId);
        Assert.True(history[0].IsCurrent);
        Assert.Null(history[0].EndedAtUtc);

        Assert.Equal(repB.Id, history[1].SalesRepresentativeId);
        Assert.False(history[1].IsCurrent);
        Assert.NotNull(history[1].EndedAtUtc);

        Assert.Equal(repA.Id, history[2].SalesRepresentativeId);
        Assert.False(history[2].IsCurrent);
        Assert.NotNull(history[2].EndedAtUtc);
    }
}
