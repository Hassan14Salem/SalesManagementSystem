using System.Net;
using System.Net.Http.Json;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Entities.Purchasing;
using SalesSystem.Domain.Entities.Sales;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class InvoiceFinancialIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record TestFixtures(
        int MainWarehouseId,
        int CustomerId,
        int SupplierId,
        int ProductId,
        int UnitId,
        int RepId);

    private async Task<TestFixtures> SeedFixturesAsync(HttpClient client)
    {
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المهندسين", "Mohandessin", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-INT-01", "مندوب الفواتير", "Invoice Rep", "0100000003", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-INT-01", "شركة الأهرام", "Al-Ahram Corp", "0100000001", null, area!.Id, "Mohandessin", 100000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-INT-01", "مؤسسة النيل للتوريدات", "Nile Supplies", "0100000002", null, area.Id, "Mohandessin", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أجهزة", "Electronics", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-INT-01", "شاشة عرض", "Display Screen", null, cat!.Id, unit!.Id, 1000m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var mainWh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-INT-MAIN", "المخزن الرئيسي للاختبار", "Test Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Open Cash Treasury with 50,000 for initial tests
        var openVoucherResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 50000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Initial Treasury Float", null));
        openVoucherResp.EnsureSuccessStatusCode();
        var openVoucher = (await openVoucherResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openVoucher.Id}/approve", new ApproveDocumentRequest(openVoucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // Seed initial inventory stock for sales testing
        var seedPurResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, mainWh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit.Id, 100m, 500m, 0m, null)],
            []));
        seedPurResp.EnsureSuccessStatusCode();
        var seedPur = (await seedPurResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{seedPur.Id}/approve", new ApproveDocumentRequest(seedPur.RowVersion)))
            .EnsureSuccessStatusCode();

        return new TestFixtures(mainWh.Id, customer!.Id, supplier.Id, prod.Id, unit.Id, rep!.Id);
    }

    private static async Task<SupplierBalanceDto> GetSupplierBalanceAsync(HttpClient client, int supplierId)
    {
        var res = await client.GetFromJsonAsync<PagedResult<SupplierBalanceDto>>($"api/v1/purchasing/suppliers/balances?supplierId={supplierId}");
        return res!.Items.First(s => s.SupplierId == supplierId);
    }

    [Fact]
    public async Task SalesInvoice_FullyPaidCash_PostsZeroReceivableDelta_InflowsCash_AndRecordsInvoiceReceipt()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var trBefore = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var creditBefore = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;

        // Create fully paid cash sales invoice: 2 pcs @ 1000 = 2000
        var createResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 2000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "CASH-REF-01", "Fully paid cash sale",
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 2m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var invoice = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        Assert.Equal(2000m, invoice.GrandTotal);
        Assert.Equal(2000m, invoice.PaidAmount);
        Assert.Equal(0m, invoice.RemainingAmount);

        // Approve
        var approveResp = await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        approveResp.EnsureSuccessStatusCode();

        // 1. Customer receivable balance must have ZERO delta (fully paid cash sales do not inflate receivable)
        var creditAfter = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;
        Assert.Equal(creditBefore.ReceivableBalance, creditAfter.ReceivableBalance);

        // 2. Customer ledger has exactly 1 entry for this invoice with remaining (0)
        var ledger = await client.GetFromJsonAsync<PagedResult<CustomerTransactionDto>>($"api/v1/sales/customers/ledger?customerId={fx.CustomerId}&pageSize=100");
        var invoiceLedger = ledger!.Items.Where(x => x.ReferenceNumber == invoice.InvoiceNumber).ToList();
        Assert.Single(invoiceLedger);
        Assert.Equal(0m, invoiceLedger[0].ReceivableDelta);
        Assert.Equal(CustomerTransactionType.SalesInvoice, invoiceLedger[0].TransactionType);

        // 3. Treasury balance increased by 2000
        var trAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBefore.CurrentBalance + 2000m, trAfter.CurrentBalance);

        // 4. Financial transaction links to nameof(SalesInvoice) with invoice ID and reference
        var finMovements = await client.GetFromJsonAsync<PagedResult<FinancialTransactionDto>>($"api/v1/financial/transactions?referenceType=SalesInvoice&pageSize=50");
        var invoiceMovement = finMovements!.Items.FirstOrDefault(m => m.ReferenceId == invoice.Id);
        Assert.NotNull(invoiceMovement);
        Assert.Equal(2000m, invoiceMovement.Amount);
        Assert.Equal(FinancialTransactionDirection.Inflow, invoiceMovement.Direction);
        Assert.Contains(invoice.InvoiceNumber, invoiceMovement.Notes);
    }

    [Fact]
    public async Task SalesInvoice_FullyCredit_PostsReceivable_NoTreasuryMovement()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var trBefore = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var creditBefore = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;

        // Create credit sales invoice: 3 pcs @ 1000 = 3000
        var createResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, "Credit sale",
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 3m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var invoice = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        var approveResp = await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        approveResp.EnsureSuccessStatusCode();

        // 1. Customer receivable increases by full GrandTotal (3000)
        var creditAfter = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;
        Assert.Equal(creditBefore.ReceivableBalance + 3000m, creditAfter.ReceivableBalance);

        // 2. Ledger has single entry with ReceivableDelta = 3000
        var ledger = await client.GetFromJsonAsync<PagedResult<CustomerTransactionDto>>($"api/v1/sales/customers/ledger?customerId={fx.CustomerId}&pageSize=100");
        var invoiceLedger = ledger!.Items.Where(x => x.ReferenceNumber == invoice.InvoiceNumber).ToList();
        Assert.Single(invoiceLedger);
        Assert.Equal(3000m, invoiceLedger[0].ReceivableDelta);

        // 3. Treasury has ZERO delta
        var trAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBefore.CurrentBalance, trAfter.CurrentBalance);

        // 4. No financial movements for this invoice
        var finMovements = await client.GetFromJsonAsync<PagedResult<FinancialTransactionDto>>($"api/v1/financial/transactions?referenceType=SalesInvoice&pageSize=50");
        var invoiceMovement = finMovements!.Items.FirstOrDefault(m => m.ReferenceType == nameof(SalesInvoice) && m.ReferenceId == invoice.Id);
        Assert.Null(invoiceMovement);
    }

    [Fact]
    public async Task SalesInvoice_PartiallyPaid_PostsRemainingReceivable_InflowsPaidAmount()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var trBefore = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var creditBefore = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;

        // Partial sales invoice: GrandTotal 2000, Paid 700, Remaining 1300
        var createResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Partial, 700m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, "Partial sale",
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 2m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var invoice = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        var approveResp = await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        approveResp.EnsureSuccessStatusCode();

        // 1. Customer receivable increases by unpaid remaining amount only (1300)
        var creditAfter = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;
        Assert.Equal(creditBefore.ReceivableBalance + 1300m, creditAfter.ReceivableBalance);

        // 2. Customer ledger single entry with ReceivableDelta = 1300
        var ledger = await client.GetFromJsonAsync<PagedResult<CustomerTransactionDto>>($"api/v1/sales/customers/ledger?customerId={fx.CustomerId}&pageSize=100");
        var invoiceLedger = ledger!.Items.Where(x => x.ReferenceNumber == invoice.InvoiceNumber).ToList();
        Assert.Single(invoiceLedger);
        Assert.Equal(1300m, invoiceLedger[0].ReceivableDelta);

        // 3. Treasury increased by paid amount only (700)
        var trAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBefore.CurrentBalance + 700m, trAfter.CurrentBalance);

        // 4. Financial movement has amount 700
        var finMovements = await client.GetFromJsonAsync<PagedResult<FinancialTransactionDto>>($"api/v1/financial/transactions?referenceType=SalesInvoice&pageSize=50");
        var invoiceMovement = finMovements!.Items.FirstOrDefault(m => m.ReferenceId == invoice.Id);
        Assert.NotNull(invoiceMovement);
        Assert.Equal(700m, invoiceMovement.Amount);
    }

    [Fact]
    public async Task CustomerCollection_LinkedToCreditInvoice_ReducesRemaining_AndSettlesInvoice()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Create and approve credit invoice for 1500
        var createResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Credit, 0m, null, null, null, null, "Credit to collect",
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 1m, 1500m, DiscountType.FixedAmount, 0m, null)],
            []));
        var invoice = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion)))
            .EnsureSuccessStatusCode();

        var trBeforeVoucher = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;

        // 2. Create customer collection voucher linked to invoice for 1500
        var voucherResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 1500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            fx.CustomerId, invoice.Id, null, "COL-REC-01", "Full collection", null));
        voucherResp.EnsureSuccessStatusCode();
        var voucher = (await voucherResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;

        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{voucher.Id}/approve", new ApproveDocumentRequest(voucher.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Invoice remaining amount drops to 0
        var invoiceAfter = (await client.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{invoice.Id}"))!;
        Assert.Equal(0m, invoiceAfter.RemainingAmount);
        Assert.Equal(1500m, invoiceAfter.PaidAmount);

        // 4. Customer balance drops by 1500
        var creditAfter = (await client.GetFromJsonAsync<CustomerCreditStatusDto>($"api/v1/sales/customers/{fx.CustomerId}/credit-status"))!;
        Assert.Equal(0m, creditAfter.ReceivableBalance);

        // 5. Treasury increased by 1500
        var trAfterVoucher = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBeforeVoucher.CurrentBalance + 1500m, trAfterVoucher.CurrentBalance);
    }

    [Fact]
    public async Task SalesInvoice_RepeatedApprovalGuard_BlocksDuplicatePosting()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var createResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m,
            SalesPaymentType.Cash, 1000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 1m, 1000m, DiscountType.FixedAmount, 0m, null)],
            []));
        var invoice = (await createResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;

        // First approval succeeds
        var app1 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        app1.EnsureSuccessStatusCode();

        var approvedInv = (await app1.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        var trBalance = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!.CurrentBalance;

        // Second approval must fail (400 Bad Request)
        var app2 = await client.PostAsJsonAsync($"api/v1/sales/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(approvedInv.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, app2.StatusCode);

        // Treasury balance must NOT be duplicated
        var trBalanceAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!.CurrentBalance;
        Assert.Equal(trBalance, trBalanceAfter);
    }

    [Fact]
    public async Task PurchaseInvoice_FullyPaidCash_PostsZeroPayableDelta_OutflowsCash_AndRecordsInvoicePayment()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var trBefore = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var supBefore = await GetSupplierBalanceAsync(client, fx.SupplierId);

        // Fully paid cash purchase: 2 pcs @ 400 = 800
        var createResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 800m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, "CASH-PUR-01",
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 2m, 400m, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var invoice = (await createResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        Assert.Equal(800m, invoice.GrandTotal);
        Assert.Equal(800m, invoice.PaidAmount);
        Assert.Equal(0m, invoice.RemainingAmount);

        var approveResp = await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        approveResp.EnsureSuccessStatusCode();

        // 1. Supplier payable balance delta is ZERO (fully paid does not inflate debt)
        var supAfter = await GetSupplierBalanceAsync(client, fx.SupplierId);
        Assert.Equal(supBefore.PayableBalance, supAfter.PayableBalance);

        // 2. Supplier ledger has single entry with RemainingAmount (0)
        var ledger = await client.GetFromJsonAsync<PagedResult<SupplierTransactionDto>>($"api/v1/purchasing/suppliers/ledger?supplierId={fx.SupplierId}&pageSize=100");
        var invoiceLedger = ledger!.Items.Where(x => x.ReferenceNumber == invoice.InvoiceNumber).ToList();
        Assert.Single(invoiceLedger);
        Assert.Equal(0m, invoiceLedger[0].PayableDelta);

        // 3. Treasury outflow of 800
        var trAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBefore.CurrentBalance - 800m, trAfter.CurrentBalance);

        // 4. Financial transaction links directly to nameof(PurchaseInvoice)
        var finMovements = await client.GetFromJsonAsync<PagedResult<FinancialTransactionDto>>($"api/v1/financial/transactions?referenceType=PurchaseInvoice&pageSize=50");
        var invoiceMovement = finMovements!.Items.FirstOrDefault(m => m.ReferenceId == invoice.Id);
        Assert.NotNull(invoiceMovement);
        Assert.Equal(800m, invoiceMovement.Amount);
        Assert.Equal(FinancialTransactionDirection.Outflow, invoiceMovement.Direction);
        Assert.Contains(invoice.InvoiceNumber, invoiceMovement.Notes);
    }

    [Fact]
    public async Task PurchaseInvoice_FullyCredit_PostsPayable_NoTreasuryMovement()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var trBefore = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var supBefore = await GetSupplierBalanceAsync(client, fx.SupplierId);

        // Credit purchase: 4 pcs @ 500 = 2000
        var createResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 4m, 500m, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var invoice = (await createResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        var approveResp = await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        approveResp.EnsureSuccessStatusCode();

        // 1. Supplier payable increases by full GrandTotal (2000)
        var supAfter = await GetSupplierBalanceAsync(client, fx.SupplierId);
        Assert.Equal(supBefore.PayableBalance + 2000m, supAfter.PayableBalance);

        // 2. Single ledger entry with PayableDelta = 2000
        var ledger = await client.GetFromJsonAsync<PagedResult<SupplierTransactionDto>>($"api/v1/purchasing/suppliers/ledger?supplierId={fx.SupplierId}&pageSize=100");
        var invoiceLedger = ledger!.Items.Where(x => x.ReferenceNumber == invoice.InvoiceNumber).ToList();
        Assert.Single(invoiceLedger);
        Assert.Equal(2000m, invoiceLedger[0].PayableDelta);

        // 3. Treasury has ZERO delta
        var trAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBefore.CurrentBalance, trAfter.CurrentBalance);

        // 4. No payment movement
        var finMovements = await client.GetFromJsonAsync<PagedResult<FinancialTransactionDto>>($"api/v1/financial/transactions?referenceType=PurchaseInvoice&pageSize=50");
        var invoiceMovement = finMovements!.Items.FirstOrDefault(m => m.ReferenceType == nameof(PurchaseInvoice) && m.ReferenceId == invoice.Id);
        Assert.Null(invoiceMovement);
    }

    [Fact]
    public async Task PurchaseInvoice_PartiallyPaid_PostsRemainingPayable_OutflowsPaidAmount()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var trBefore = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var supBefore = await GetSupplierBalanceAsync(client, fx.SupplierId);

        // Partial purchase: GrandTotal 2000, Paid 600, Remaining 1400
        var createResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Partial, 600m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 4m, 500m, 0m, null)],
            []));
        createResp.EnsureSuccessStatusCode();
        var invoice = (await createResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        var approveResp = await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        approveResp.EnsureSuccessStatusCode();

        // 1. Supplier payable increases by unpaid remaining amount only (1400)
        var supAfter = await GetSupplierBalanceAsync(client, fx.SupplierId);
        Assert.Equal(supBefore.PayableBalance + 1400m, supAfter.PayableBalance);

        // 2. Single ledger entry with PayableDelta = 1400
        var ledger = await client.GetFromJsonAsync<PagedResult<SupplierTransactionDto>>($"api/v1/purchasing/suppliers/ledger?supplierId={fx.SupplierId}&pageSize=100");
        var invoiceLedger = ledger!.Items.Where(x => x.ReferenceNumber == invoice.InvoiceNumber).ToList();
        Assert.Single(invoiceLedger);
        Assert.Equal(1400m, invoiceLedger[0].PayableDelta);

        // 3. Treasury outflow is 600
        var trAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBefore.CurrentBalance - 600m, trAfter.CurrentBalance);

        // 4. Financial movement has amount 600
        var finMovements = await client.GetFromJsonAsync<PagedResult<FinancialTransactionDto>>($"api/v1/financial/transactions?referenceType=PurchaseInvoice&pageSize=50");
        var invoiceMovement = finMovements!.Items.FirstOrDefault(m => m.ReferenceId == invoice.Id);
        Assert.NotNull(invoiceMovement);
        Assert.Equal(600m, invoiceMovement.Amount);
    }

    [Fact]
    public async Task SupplierPayment_LinkedToCreditPurchase_ReducesRemaining_AndSettlesPayable()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Create and approve credit purchase for 1200
        var createResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 3m, 400m, 0m, null)],
            []));
        var invoice = (await createResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion)))
            .EnsureSuccessStatusCode();

        var trBeforePayment = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        var supBeforePayment = await GetSupplierBalanceAsync(client, fx.SupplierId);

        // 2. Create supplier payment linked to invoice for 1200
        var payResp = await client.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            fx.SupplierId, invoice.Id, null, today, 1200m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, "PAY-REF-01", "Full settle", null));
        payResp.EnsureSuccessStatusCode();
        var payment = (await payResp.Content.ReadFromJsonAsync<SupplierPaymentDto>())!;

        (await client.PostAsJsonAsync($"api/v1/purchasing/payments/{payment.Id}/approve", new ApproveDocumentRequest(payment.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Invoice remaining amount drops to 0
        var invoiceAfter = (await client.GetFromJsonAsync<PurchaseInvoiceDetailDto>($"api/v1/purchasing/invoices/{invoice.Id}"))!;
        Assert.Equal(0m, invoiceAfter.RemainingAmount);
        Assert.Equal(1200m, invoiceAfter.PaidAmount);

        // 4. Supplier payable balance drops by 1200
        var supAfterPayment = await GetSupplierBalanceAsync(client, fx.SupplierId);
        Assert.Equal(supBeforePayment.PayableBalance - 1200m, supAfterPayment.PayableBalance);

        // 5. Treasury outflows 1200
        var trAfterPayment = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(trBeforePayment.CurrentBalance - 1200m, trAfterPayment.CurrentBalance);
    }

    [Fact]
    public async Task PurchaseInvoice_RepeatedApprovalGuard_BlocksDuplicatePosting()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedFixturesAsync(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var createResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 500m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.UnitId, 1m, 500m, 0m, null)],
            []));
        var invoice = (await createResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;

        // First approval succeeds
        var app1 = await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(invoice.RowVersion));
        app1.EnsureSuccessStatusCode();

        var approvedInv = (await app1.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        var trBalance = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!.CurrentBalance;

        // Second approval must fail (400 Bad Request)
        var app2 = await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{invoice.Id}/approve", new ApproveDocumentRequest(approvedInv.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, app2.StatusCode);

        // Treasury balance must NOT be reduced again
        var trBalanceAfter = (await client.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!.CurrentBalance;
        Assert.Equal(trBalance, trBalanceAfter);
    }

    [Fact]
    public async Task CalculateSummaryEndpoints_ReturnExactMonetaryCalculations()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Sales calculation endpoint test
        var salesCalcResp = await client.PostAsJsonAsync("api/v1/sales/invoices/calculate", new CalculateSalesInvoiceSummaryRequest(
            DiscountType.Percentage,
            10m, // 10% header discount
            14m, // 14% tax rate
            SalesPaymentType.Partial,
            500m,
            [
                new SalesInvoiceLineSummaryInput(2m, 100m, DiscountType.FixedAmount, 10m), // (200 - 10) = 190
                new SalesInvoiceLineSummaryInput(1m, 300m, DiscountType.Percentage, 10m)    // (300 - 30) = 270
            ],
            [
                new SalesInvoiceExpenseSummaryInput(50m) // 50 expense
            ]));
        salesCalcResp.EnsureSuccessStatusCode();
        var salesSum = (await salesCalcResp.Content.ReadFromJsonAsync<InvoiceFinancialSummaryDto>())!;

        // Line 1 gross 200 - 10 = 190. Line 2 gross 300 - 30 = 270. GoodsSubtotal = 460. Total line discount = 40.
        // Header discount 10% of 460 = 46. Net goods = 460 - 46 = 414.
        // Selling expenses = 50.
        // Tax 14% of 414 = 57.96.
        // GrandTotal = NetGoods (414) + Tax (57.96) = 471.96.
        // Paid = 471.96 capped or 500 -> since paid 500 > 471.96, Paid = 471.96, Remaining = 0.
        Assert.Equal(460m, salesSum.GoodsSubtotal);
        Assert.Equal(86m, salesSum.TotalDiscount); // 40 line + 46 header
        Assert.Equal(414m, salesSum.NetGoodsTotal);
        Assert.Equal(50m, salesSum.TotalSellingExpenses);
        Assert.Equal(57.96m, salesSum.TaxAmount);
        Assert.Equal(471.96m, salesSum.GrandTotal);
        Assert.Equal(471.96m, salesSum.PaidAmount);
        Assert.Equal(0m, salesSum.RemainingAmount);

        // 2. Purchasing calculation endpoint test
        var purCalcResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices/calculate", new CalculatePurchaseInvoiceSummaryRequest(
            20m, // 20 header discount
            14m, // 14% tax
            PurchasePaymentType.Partial,
            200m,
            [
                new PurchaseInvoiceLineSummaryInput(3m, 100m, 15m), // 300 - 15 = 285
                new PurchaseInvoiceLineSummaryInput(2m, 200m, 20m)  // 400 - 20 = 380
            ],
            [
                new PurchaseInvoiceExpenseSummaryInput(60m, true)   // 60 expenses
            ]));
        purCalcResp.EnsureSuccessStatusCode();
        var purSum = (await purCalcResp.Content.ReadFromJsonAsync<PurchaseInvoiceFinancialSummaryDto>())!;

        // GoodsSubtotal = 285 + 380 = 665. Header discount = 20. Total discount = 35 + 20 = 55.
        // NetGoods = 645. Expenses = 60. Tax 14% on 645 = 90.30.
        // GrandTotal = 645 + 90.30 = 735.30.
        // Paid = 200, Remaining = 535.30.
        Assert.Equal(665m, purSum.GoodsSubtotal);
        Assert.Equal(55m, purSum.TotalDiscount);
        Assert.Equal(645m, purSum.NetGoodsTotal);
        Assert.Equal(60m, purSum.TotalExpenses);
        Assert.Equal(90.30m, purSum.TaxAmount);
        Assert.Equal(735.30m, purSum.GrandTotal);
        Assert.Equal(200m, purSum.PaidAmount);
        Assert.Equal(535.30m, purSum.RemainingAmount);
    }
}
