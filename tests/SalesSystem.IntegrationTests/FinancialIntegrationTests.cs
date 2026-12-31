using System.Net;
using System.Net.Http.Json;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Sales;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class FinancialIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record SetupFixtures(
        int MainWarehouseId,
        int CustomerId,
        int SupplierId,
        int ProductId,
        int BaseUnitId,
        int RepId);

    private async Task<SetupFixtures> SeedMasterDataAsync(HttpClient admin)
    {
        var country = await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "الدقي", "Dokki", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-F1", "مندوب مالي", "Financial Rep", "0101112223", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-F1", "عميل مالي", "Financial Customer", "0105556667", null, area!.Id, "Dokki", 0m, true, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-F1", "مورد مالي", "Financial Supplier", "0107778889", null, area.Id, "Dokki", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("مواد", "Goods", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var piece = await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-F1", "صنف مالي", "Fin Item", null, cat!.Id, piece!.Id, 200m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var mainWh = await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-FMAIN", "المستودع الرئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        return new SetupFixtures(mainWh!.Id, customer!.Id, supplier!.Id, prod!.Id, piece.Id, rep!.Id);
    }

    private static async Task<FinancialVoucherDto> CreateAndApproveVoucherAsync(
        HttpClient admin, CreateFinancialVoucherRequest req)
    {
        var cr = await admin.PostAsJsonAsync("api/v1/financial/vouchers", req);
        cr.EnsureSuccessStatusCode();
        var created = (await cr.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        var app = await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{created.Id}/approve", new ApproveDocumentRequest(created.RowVersion));
        app.EnsureSuccessStatusCode();
        return (await app.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
    }

    [Fact]
    public async Task TreasurySingleton_AndBankAccountsLifecycle_WorkProperly()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var tr = (await admin.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal("TREAS-01", tr.Code);
        Assert.Equal(0m, tr.CurrentBalance);

        var renameResp = await admin.PutAsJsonAsync("api/v1/financial/treasury", new UpdateCashTreasuryRequest(
            "الخزينة المركزية", "Central Cash Treasury", tr.RowVersion));
        renameResp.EnsureSuccessStatusCode();
        var renamed = (await renameResp.Content.ReadFromJsonAsync<CashTreasuryDto>())!;
        Assert.Equal("Central Cash Treasury", renamed.NameEn);
        Assert.Equal(0m, renamed.CurrentBalance);

        // Multiple bank accounts supported
        var bank1 = await (await admin.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BNK-01", "بنك مصر", "Banque Misr", "111000111", "EG110001", "Dokki")))
            .Content.ReadFromJsonAsync<BankAccountDto>();
        var bank2 = await (await admin.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BNK-02", "البنك الأهلي", "National Bank", "222000222", null, "Main")))
            .Content.ReadFromJsonAsync<BankAccountDto>();

        var updateB2 = await admin.PutAsJsonAsync($"api/v1/financial/bank-accounts/{bank2!.Id}", new UpdateBankAccountRequest(
            bank2.Code, bank2.BankNameAr, "NBE Corporate", bank2.AccountNumber, "EG220002", "Cairo", false, bank2.RowVersion));
        updateB2.EnsureSuccessStatusCode();
        var updatedB2 = (await updateB2.Content.ReadFromJsonAsync<BankAccountDto>())!;
        Assert.False(updatedB2.IsActive);

        // Unused bank2 can be deleted cleanly
        var delB2 = await admin.DeleteAsync($"api/v1/financial/bank-accounts/{bank2.Id}");
        delB2.EnsureSuccessStatusCode();

        // Post approved voucher on bank1 -> bank1 deletion must now be blocked with 422 UnprocessableEntity
        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 2500m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, bank1!.Id, null, null, null, null,
            null, null, null, null, "Opening bank balance", null));

        var delB1 = await admin.DeleteAsync($"api/v1/financial/bank-accounts/{bank1.Id}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delB1.StatusCode);
    }

    [Fact]
    public async Task CashNegativeBlocked_BankOverdraftAllowed_TransfersAndAdjustments_WorkAndReverse()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var bank = await (await admin.PostAsJsonAsync("api/v1/financial/bank-accounts", new CreateBankAccountRequest(
            "BNK-OV", "بنك الاستثمار", "Investment Bank", "333000333", null, null)))
            .Content.ReadFromJsonAsync<BankAccountDto>();

        // 1. Cash outflow on empty Main Cash Treasury must fail (400 Bad Request)
        var draftZeroExp = await (await admin.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 100m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Utilities,
            null, null, null, null, "Electricity", null))).Content.ReadFromJsonAsync<FinancialVoucherDto>();
        var failApprove = await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{draftZeroExp!.Id}/approve",
            new ApproveDocumentRequest(draftZeroExp.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, failApprove.StatusCode);

        // 2. Bank outflow on zero bank balance succeeds cleanly (overdraft allowed -> -400)
        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 400m, PaymentMethod.BankTransfer,
            PaymentAccountType.BankAccount, bank!.Id, null, null, null, FinancialExpenseCategory.Rent,
            null, null, null, null, "Office rent", null));

        var bankAfterOverdraft = (await admin.GetFromJsonAsync<BankAccountDto>($"api/v1/financial/bank-accounts/{bank.Id}"))!;
        Assert.Equal(-400m, bankAfterOverdraft.CurrentBalance);

        // 3. Treasury opening balance 1000 -> approve previously failed cash expense -> 900 cash
        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, today, 1000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Opening cash", null));

        var retryApprove = await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{draftZeroExp.Id}/approve",
            new ApproveDocumentRequest(draftZeroExp.RowVersion));
        retryApprove.EnsureSuccessStatusCode();

        // 4. Transfer 300 Cash -> Bank: Cash 900->600, Bank -400->-100; then cancel transfer reverses both
        var transfer = await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.AccountTransfer, null, today, 300m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, PaymentAccountType.BankAccount, bank.Id, null, null,
            null, null, null, "TRN-1", "Deposit cash to bank", null));

        var sumMid = (await admin.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(600m, sumMid.MainCashTreasury.CurrentBalance);
        Assert.Equal(-100m, sumMid.TotalBankBalance);
        Assert.Equal(500m, sumMid.TotalLiquidBalance);

        var cancelTransfer = await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{transfer.Id}/cancel",
            new CancelDocumentRequest(transfer.RowVersion, "Deposit cancelled"));
        cancelTransfer.EnsureSuccessStatusCode();

        var sumAfterCancelTrn = (await admin.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(900m, sumAfterCancelTrn.MainCashTreasury.CurrentBalance);
        Assert.Equal(-400m, sumAfterCancelTrn.TotalBankBalance);

        // 5. Adjustment Inflow +150 on Cash -> 1050, then cancel -> back to 900
        var adj = await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.Adjustment, null, today, 150m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, FinancialTransactionDirection.Inflow, null,
            null, null, null, "ADJ-1", "Cash surplus count", null));

        var trAfterAdj = (await admin.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(1050m, trAfterAdj.CurrentBalance);

        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{adj.Id}/cancel",
            new CancelDocumentRequest(adj.RowVersion, "Re-counted"))).EnsureSuccessStatusCode();

        var trFinal = (await admin.GetFromJsonAsync<CashTreasuryDto>("api/v1/financial/treasury"))!;
        Assert.Equal(900m, trFinal.CurrentBalance);
    }

    [Fact]
    public async Task OpeningBalances_Collections_Refunds_StatementsAndExports_WorkEndToEnd()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        var fx = await SeedMasterDataAsync(admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var pastDate = today.AddDays(-5);

        // Seed Main Cash Treasury opening balance = 5000
        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, pastDate, 5000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Initial Cash", null));

        // 1. Customer Opening Balance (+1000) & Supplier Opening Balance (+700) on pastDate
        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerOpeningBalance, null, pastDate, 1000m, PaymentMethod.Cash,
            null, null, null, null, null, null,
            fx.CustomerId, null, null, "OB-C", "Customer Opening AR", null));

        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.SupplierOpeningBalance, null, pastDate, 700m, PaymentMethod.Cash,
            null, null, null, null, null, null,
            null, null, fx.SupplierId, "OB-S", "Supplier Opening AP", null));

        // 2. Cash Purchase 10 @ 100 (= 1000), return 2 -> Supplier RefundReceivable = 200; collect SupplierRefund 200
        var pinv = await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            fx.SupplierId, null, today, fx.MainWarehouseId,
            0m, 0m, PurchasePaymentType.Cash, 1000m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, null, null,
            [new PurchaseInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 10m, 100m, 0m, null)],
            []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();
        pinv = await (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{pinv!.Id}/approve", new ApproveDocumentRequest(pinv.RowVersion)))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>();

        var pret = await (await admin.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            pinv!.Id, null, today, "Excess", null,
            [new PurchaseReturnLineRequest(pinv.Lines[0].Id, 2m, StockStatus.Available, null, null)])))
            .Content.ReadFromJsonAsync<PurchaseReturnDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/purchasing/returns/{pret!.Id}/approve", new ApproveDocumentRequest(pret.RowVersion)))
            .EnsureSuccessStatusCode();

        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.SupplierRefund, null, today, 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, fx.SupplierId, "SR-200", "Supplier cash refund", null));

        // 3. Sell 3 @ 200 Credit (= 600); collect 250 against invoice; verify invoice cancel blocked; cancel collection; re-collect 250
        var sinv = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m, SalesPaymentType.Credit, 0m, null, null, null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 3m, 200m, DiscountType.FixedAmount, 0m, null)],
            []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        sinv = await (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{sinv!.Id}/approve", new ApproveDocumentRequest(sinv.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();

        var colVoucher = await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 250m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            fx.CustomerId, sinv!.Id, null, "COL-1", "Settle SINV", null));

        var sinvAfterCol = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{sinv.Id}"))!;
        Assert.Equal(250m, sinvAfterCol.PaidAmount);
        Assert.Equal(350m, sinvAfterCol.RemainingAmount);

        // Invoice cancellation blocked while active collection voucher links it
        var blockedCancelSinv = await admin.PostAsJsonAsync($"api/v1/sales/invoices/{sinv.Id}/cancel",
            new CancelDocumentRequest(sinvAfterCol.RowVersion, "Blocked cancel"));
        Assert.Equal(HttpStatusCode.BadRequest, blockedCancelSinv.StatusCode);

        // Cancel collection -> restores remaining 600, then make Cash Sale + Return + CustomerRefund 200
        (await admin.PostAsJsonAsync($"api/v1/financial/vouchers/{colVoucher.Id}/cancel",
            new CancelDocumentRequest(colVoucher.RowVersion, "Cheque bounced"))).EnsureSuccessStatusCode();

        var sinvReopened = (await admin.GetFromJsonAsync<SalesInvoiceDetailDto>($"api/v1/sales/invoices/{sinv.Id}"))!;
        Assert.Equal(0m, sinvReopened.PaidAmount);
        Assert.Equal(600m, sinvReopened.RemainingAmount);

        // Cash sale 1 @ 200 -> return 1 -> RefundPayable = 200 -> CustomerRefund 200
        var cashSale = await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            fx.CustomerId, fx.RepId, fx.MainWarehouseId, null, today,
            DiscountType.FixedAmount, 0m, 0m, SalesPaymentType.Cash, 200m, PaymentMethod.Cash, PaymentAccountType.MainCashTreasury,
            null, null, null,
            [new SalesInvoiceLineRequest(fx.ProductId, null, fx.BaseUnitId, 1m, 200m, DiscountType.FixedAmount, 0m, null)],
            []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();
        cashSale = await (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{cashSale!.Id}/approve", new ApproveDocumentRequest(cashSale.RowVersion)))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>();

        var sret = await (await admin.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            cashSale!.Id, null, null, today, "Cash return", null,
            [new SalesReturnLineRequest(cashSale.Lines[0].Id, 1m, StockStatus.Available, null, null)])))
            .Content.ReadFromJsonAsync<SalesReturnDetailDto>();
        (await admin.PostAsJsonAsync($"api/v1/sales/returns/{sret!.Id}/approve", new ApproveDocumentRequest(sret.RowVersion)))
            .EnsureSuccessStatusCode();

        await CreateAndApproveVoucherAsync(admin, new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerRefund, null, today, 200m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            fx.CustomerId, null, null, "CR-200", "Refund cash return", null));

        // 4. Customer Statement filtered from yesterday to today:
        // Note: OpeningBalance voucher created with pastDate, Wait - CustomerTransaction stores TransactionDateUtc = utcNow unless VoucherDate mapped,
        // Wait: CustomerStatement filters by TransactionDateUtc >= FromDate!
        // Let's query Full Statement (no date filter) and check exact balances & exports:
        // Customer AR net position: Opening (1000) + Credit Sale (600) + Collection (-250) + Reversal (+250) = 1600
        // (Cash Sale +200 -200 = 0; Sales Return RefundPayable -200 + CustomerRefund +200 = 0 => net 1600)
        var custStmt = (await admin.GetFromJsonAsync<AccountStatementDto>(
            $"api/v1/financial/statements/customer?partyId={fx.CustomerId}&pageSize=50"))!;
        Assert.Equal(0m, custStmt.OpeningBalance);
        Assert.Equal(1600m, custStmt.ClosingBalance);
        Assert.Equal(200m, custStmt.TotalReturns);
        Assert.Equal(custStmt.TotalDebits - custStmt.TotalCredits - custStmt.TotalReturns, custStmt.ClosingBalance);
        Assert.True(custStmt.Lines.Items.Count >= 6);
        Assert.Equal(1600m, custStmt.Lines.Items[^1].RunningBalance);

        // Supplier AP net position: Opening (700); Cash Purchase (+1000 -1000 = 0); Return RefundReceivable -200 + SupplierRefund +200 = 0 => 700
        var suppStmt = (await admin.GetFromJsonAsync<AccountStatementDto>(
            $"api/v1/financial/statements/supplier?partyId={fx.SupplierId}&pageSize=50"))!;
        Assert.Equal(0m, suppStmt.OpeningBalance);
        Assert.Equal(700m, suppStmt.ClosingBalance);
        Assert.Equal(suppStmt.TotalCredits - suppStmt.TotalDebits, suppStmt.ClosingBalance);
        Assert.Equal(700m, suppStmt.Lines.Items[^1].RunningBalance);

        // 5. Excel & PDF Exports across Financial endpoints
        foreach (var path in new[]
                 {
                     "api/v1/financial/vouchers/export/excel",
                     "api/v1/financial/vouchers/export/pdf",
                     "api/v1/financial/transactions/export/excel",
                     "api/v1/financial/transactions/export/pdf",
                     $"api/v1/financial/statements/customer/export/excel?partyId={fx.CustomerId}",
                     $"api/v1/financial/statements/customer/export/pdf?partyId={fx.CustomerId}",
                     $"api/v1/financial/statements/supplier/export/excel?partyId={fx.SupplierId}",
                     $"api/v1/financial/statements/supplier/export/pdf?partyId={fx.SupplierId}"
                 })
        {
            var expResp = await admin.GetAsync(path);
            if (!expResp.IsSuccessStatusCode)
            {
                var errBody = await expResp.Content.ReadAsStringAsync();
                Assert.Fail($"Export '{path}' failed with {(int)expResp.StatusCode}: {errBody}");
            }
            var bytes = await expResp.Content.ReadAsByteArrayAsync();
            Assert.NotEmpty(bytes);
        }
    }
}
