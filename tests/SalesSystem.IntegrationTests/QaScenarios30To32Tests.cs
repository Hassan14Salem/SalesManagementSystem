using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Reports;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Entities.Purchasing;
using SalesSystem.Domain.Entities.Sales;
using SalesSystem.Infrastructure.Export;
using SalesSystem.Infrastructure.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace SalesSystem.IntegrationTests;

public sealed class QaScenarios30To32Tests(SalesWebApplicationFactory factory, ITestOutputHelper output)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    private const string Scenario32OutputDir =
        @"C:\Users\user\.gemini\antigravity\brain\f625d424-f8f5-426c-a580-6e910eebc483\scratch";

    public async Task InitializeAsync()
    {
        output.WriteLine($"[ISOLATED DB CONNECTION] {factory.ConnectionString}");
        Assert.DoesNotContain("SalesManagementSystemDb", factory.ConnectionString, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SalesSystem_Test_", factory.ConnectionString, StringComparison.OrdinalIgnoreCase);
        await factory.ResetDatabaseAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Scenario30_BalanceReconciliation_CustomerAndSupplier_ExactMatch()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Master data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "مدينة نصر", "Nasr City", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "QA30-REP", "مندوب اختبار 30", "QA30 Rep", "01000000030", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "QA30-CUS", "عميل مطابقة الأرصدة", "QA30 Reconciliation Customer", "01100000030", null, area!.Id, "Nasr City", 200000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "QA30-SUP", "مورد مطابقة الأرصدة", "QA30 Reconciliation Supplier", "01200000030", null, area.Id, "Nasr City", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("تصنيف 30", "QA30 Cat", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();
        var prod = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "QA30-PRD", "صنف اختبار 30", "QA30 Product", null, cat!.Id, unit!.Id, 300m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "QA30-WH", "مخزن اختبار 30", "QA30 Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // 2. Seed Opening Balances directly into the isolated test DB (Customer +1,000, Supplier +2,000)
        //    Dated one day earlier so opening balance appears in OpeningBalance when querying from today.
        var openingDate = today.AddDays(-1);
        var openingUtc = new DateTimeOffset(openingDate.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var custBal = await db.CustomerBalances.FirstOrDefaultAsync(b => b.CustomerId == customer!.Id);
            if (custBal is null)
            {
                custBal = new CustomerBalance { CustomerId = customer!.Id, ReceivableBalance = 1000m };
                db.CustomerBalances.Add(custBal);
            }
            else
            {
                custBal.ReceivableBalance = 1000m;
            }

            db.CustomerTransactions.Add(new CustomerTransaction
            {
                CustomerId = customer!.Id,
                TransactionType = CustomerTransactionType.SalesInvoice,
                Amount = 1000m,
                ReceivableDelta = 1000m,
                ReceivableBalanceAfter = 1000m,
                ReferenceId = 0,
                ReferenceNumber = "QA30-CUST-OPEN",
                TransactionDateUtc = openingUtc,
                Username = "admin"
            });

            var suppBal = await db.SupplierBalances.FirstOrDefaultAsync(b => b.SupplierId == supplier!.Id);
            if (suppBal is null)
            {
                suppBal = new SupplierBalance { SupplierId = supplier!.Id, PayableBalance = 2000m };
                db.SupplierBalances.Add(suppBal);
            }
            else
            {
                suppBal.PayableBalance = 2000m;
            }

            db.SupplierTransactions.Add(new SupplierTransaction
            {
                SupplierId = supplier!.Id,
                TransactionType = SupplierTransactionType.PurchaseInvoice,
                Amount = 2000m,
                PayableDelta = 2000m,
                PayableBalanceAfter = 2000m,
                ReferenceId = 0,
                ReferenceNumber = "QA30-SUPP-OPEN",
                TransactionDateUtc = openingUtc,
                Username = "admin"
            });

            await db.SaveChangesAsync();
        }

        // 3. Draft Purchase Invoice (5,000) — must have ZERO effect!
        var draftPurResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, today, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, "QA30 draft purchase",
            [new PurchaseInvoiceLineRequest(prod!.Id, null, unit.Id, 50m, 100m, 0m, null)],
            []));
        draftPurResp.EnsureSuccessStatusCode();

        // 4. Approved Purchase Invoice (100 @ 100 = 10,000 Credit)
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, today, wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, "QA30 approved purchase",
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 100m, 100m, 0m, null)],
            []));
        purResp.EnsureSuccessStatusCode();
        var pur = (await purResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. Approved Purchase Return (20 @ 100 = 2,000)
        var purRetResp = await client.PostAsJsonAsync("api/v1/purchasing/returns", new CreatePurchaseReturnRequest(
            pur.Id, null, today, "QA30 return", null,
            [new PurchaseReturnLineRequest(pur.Lines[0].Id, 20m, StockStatus.Available, "Damaged", null)]));
        purRetResp.EnsureSuccessStatusCode();
        var purRet = (await purRetResp.Content.ReadFromJsonAsync<PurchaseReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/returns/{purRet.Id}/approve", new ApproveDocumentRequest(purRet.RowVersion)))
            .EnsureSuccessStatusCode();

        // 6. Seed treasury opening balance (10,000) so supplier cash payment can succeed,
        //    then create & approve Partial Supplier Payment (3,000 Cash)
        var openTreasuryResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, openingDate, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "QA30 treasury opening balance", null));
        openTreasuryResp.EnsureSuccessStatusCode();
        var openTreasury = (await openTreasuryResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openTreasury.Id}/approve", new ApproveDocumentRequest(openTreasury.RowVersion)))
            .EnsureSuccessStatusCode();

        var suppPayResp = await client.PostAsJsonAsync("api/v1/purchasing/payments", new CreateSupplierPaymentRequest(
            supplier.Id, pur.Id, null, today, 3000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, "QA30 partial supplier payment"));
        suppPayResp.EnsureSuccessStatusCode();
        var suppPay = (await suppPayResp.Content.ReadFromJsonAsync<SupplierPaymentDto>())!;
        var suppPayApproveResp = await client.PostAsJsonAsync($"api/v1/purchasing/payments/{suppPay.Id}/approve", new ApproveDocumentRequest(suppPay.RowVersion));
        var suppPayApproveBody = await suppPayApproveResp.Content.ReadAsStringAsync();
        Assert.True(suppPayApproveResp.IsSuccessStatusCode, $"SupplierPayment approve failed: {(int)suppPayApproveResp.StatusCode} {suppPayApproveBody}");

        // 7. Draft Sales Invoice (5 @ 300 = 1,500) — must have ZERO effect!
        var draftSaleResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer!.Id, rep!.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, "QA30 draft sale",
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 5m, 300m, DiscountType.Percentage, 0m, null)],
            []));
        draftSaleResp.EnsureSuccessStatusCode();

        // 8. Approved Sales Invoice (20 @ 300 = 6,000 Credit)
        var saleResp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            customer.Id, rep.Id, wh.Id, null, today, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, "QA30 approved sale",
            [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, 20m, 300m, DiscountType.Percentage, 0m, null)],
            []));
        saleResp.EnsureSuccessStatusCode();
        var sale = (await saleResp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{sale.Id}/approve", new ApproveDocumentRequest(sale.RowVersion)))
            .EnsureSuccessStatusCode();

        // 9. Approved Sales Return (4 @ 300 = 1,200)
        var saleRetResp = await client.PostAsJsonAsync("api/v1/sales/returns", new CreateSalesReturnRequest(
            sale.Id, wh.Id, null, today, "QA30 sales return", null,
            [new SalesReturnLineRequest(sale.Lines[0].Id, 4m, StockStatus.Available, "Excess", null)]));
        saleRetResp.EnsureSuccessStatusCode();
        var saleRet = (await saleRetResp.Content.ReadFromJsonAsync<SalesReturnDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/returns/{saleRet.Id}/approve", new ApproveDocumentRequest(saleRet.RowVersion)))
            .EnsureSuccessStatusCode();

        // 10. Partial Customer Collection (2,500 Cash)
        var custColResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 2500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            customer.Id, sale.Id, null, null, "QA30 partial customer collection", null));
        custColResp.EnsureSuccessStatusCode();
        var custCol = (await custColResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{custCol.Id}/approve", new ApproveDocumentRequest(custCol.RowVersion)))
            .EnsureSuccessStatusCode();

        // 11. Verify Customer Balances Report (today..today)
        var custRepResp = await client.GetAsync($"api/v1/reports/party-balances?partyType=Customer&partyId={customer.Id}&fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, custRepResp.StatusCode);
        var custRep = (await custRepResp.Content.ReadFromJsonAsync<PartyBalanceReportDto>())!;
        var custRow = Assert.Single(custRep.PagedRows.Items);

        // Expected Customer: Opening 1,000 + Debit 6,000 - Credits (1,200 + 2,500 = 3,700) = Net +2,300 => Closing 3,300
        output.WriteLine($"[S30 Customer] Open={custRow.OpeningBalance}, Deb={custRow.PeriodDebits}, Cred={custRow.PeriodCredits}, Net={custRow.PeriodNetChange}, Close={custRow.ClosingBalance}");
        Assert.Equal(1000m, custRow.OpeningBalance);
        Assert.Equal(6000m, custRow.PeriodDebits);
        Assert.Equal(3700m, custRow.PeriodCredits);
        Assert.Equal(2300m, custRow.PeriodNetChange);
        Assert.Equal(3300m, custRow.ClosingBalance);

        // 12. Verify Supplier Balances Report (today..today)
        var suppRepResp = await client.GetAsync($"api/v1/reports/party-balances?partyType=Supplier&partyId={supplier.Id}&fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, suppRepResp.StatusCode);
        var suppRep = (await suppRepResp.Content.ReadFromJsonAsync<PartyBalanceReportDto>())!;
        var suppRow = Assert.Single(suppRep.PagedRows.Items);

        // Expected Supplier: Opening 2,000 + Credit 10,000 - Debits (2,000 + 3,000 = 5,000) = Net +5,000 => Closing 7,000
        output.WriteLine($"[S30 Supplier] Open={suppRow.OpeningBalance}, Deb={suppRow.PeriodDebits}, Cred={suppRow.PeriodCredits}, Net={suppRow.PeriodNetChange}, Close={suppRow.ClosingBalance}");
        Assert.Equal(2000m, suppRow.OpeningBalance);
        Assert.Equal(5000m, suppRow.PeriodDebits);
        Assert.Equal(10000m, suppRow.PeriodCredits);
        Assert.Equal(5000m, suppRow.PeriodNetChange);
        Assert.Equal(7000m, suppRow.ClosingBalance);

        // 13. Verify Cash & Bank Report (today..today)
        var cashRepResp = await client.GetAsync($"api/v1/reports/cash-bank?fromDate={today:yyyy-MM-dd}&toDate={today:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, cashRepResp.StatusCode);
        var cashRep = (await cashRepResp.Content.ReadFromJsonAsync<CashAndBankReportDto>())!;

        output.WriteLine($"[S30 CashBank] In={cashRep.Summary.TotalInflows}, Out={cashRep.Summary.TotalOutflows}, Net={cashRep.Summary.NetMovement}, Close={cashRep.Summary.TotalClosingBalance}");
        Assert.Equal(2500m, cashRep.Summary.TotalInflows);
        Assert.Equal(3000m, cashRep.Summary.TotalOutflows);
        Assert.Equal(-500m, cashRep.Summary.NetMovement);
        Assert.Equal(cashRep.Summary.TotalOpeningBalance - 500m, cashRep.Summary.TotalClosingBalance);

        // 14. Verify Customer & Supplier Statement endpoints match
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var custStatementFinal = await db.CustomerTransactions
                .Where(t => t.CustomerId == customer.Id)
                .SumAsync(t => t.ReceivableDelta);
            var suppStatementFinal = await db.SupplierTransactions
                .Where(t => t.SupplierId == supplier.Id)
                .SumAsync(t => t.PayableDelta);

            Assert.Equal(3300m, custStatementFinal);
            Assert.Equal(7000m, suppStatementFinal);
        }
    }

    [Fact]
    public async Task Scenario31_BugTz01_DateBoundaries_FollowBusinessTimeZone_NotServerLocal()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // Set BusinessTimeZoneId to "Arab Standard Time" (UTC+3), which differs from
        // this Windows host's local timezone ("Egypt Standard Time", UTC+2 in December).
        const string businessTzId = "Arab Standard Time";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var settings = await db.SystemSettings.FirstAsync();
            settings.BusinessTimeZoneId = businessTzId;
            await db.SaveChangesAsync();
            scope.ServiceProvider.GetRequiredService<ISystemSettingsCache>().Invalidate();
        }

        output.WriteLine($"[S31] Server Local TimeZone = {TimeZoneInfo.Local.Id}, BusinessTimeZoneId = {businessTzId}");

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المهندسين", "Mohandessin", true)))
            .Content.ReadFromJsonAsync<AreaDto>();
        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "QA31-REP", "مندوب 31", "QA31 Rep", "01000000031", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();
        var customer = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "QA31-CUS", "عميل حدود التاريخ", "QA31 Date Boundary Customer", "01100000031", null, area!.Id, "Mohandessin", 100000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // In Arab Standard Time (UTC+3):
        //   2026-12-01T20:59:59Z => 2026-12-01 23:59:59 (+03:00)  -> business date 2026-12-01
        //   2026-12-01T21:00:00Z => 2026-12-02 00:00:00 (+03:00)  -> business date 2026-12-02
        // Note: on Egypt Standard Time (UTC+2), 2026-12-01T21:00:00Z is 2026-12-01 23:00:00 (+02:00)!
        // So .LocalDateTime puts BOTH transactions on 2026-12-01 (BUG-TZ-01)!
        var txBeforeMidnightUtc = new DateTimeOffset(2026, 12, 1, 20, 59, 59, TimeSpan.Zero);
        var txAtMidnightUtc = new DateTimeOffset(2026, 12, 1, 21, 0, 0, TimeSpan.Zero);

        output.WriteLine($"[S31] txAtMidnightUtc = {txAtMidnightUtc:O}");
        output.WriteLine($"[S31]   .LocalDateTime => {DateOnly.FromDateTime(txAtMidnightUtc.LocalDateTime):yyyy-MM-dd} (server TZ: {TimeZoneInfo.Local.Id})");
        output.WriteLine($"[S31]   BusinessTimeZoneResolver.ToBusinessDate => {BusinessTimeZoneResolver.ToBusinessDate(txAtMidnightUtc, businessTzId):yyyy-MM-dd} (business TZ: {businessTzId})");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var bal = await db.CustomerBalances.FirstOrDefaultAsync(b => b.CustomerId == customer!.Id);
            if (bal is null)
            {
                bal = new CustomerBalance { CustomerId = customer!.Id, ReceivableBalance = 333m };
                db.CustomerBalances.Add(bal);
            }
            else
            {
                bal.ReceivableBalance = 333m;
            }

            db.CustomerTransactions.Add(new CustomerTransaction
            {
                CustomerId = customer!.Id,
                TransactionType = CustomerTransactionType.SalesInvoice,
                Amount = 111m,
                ReceivableDelta = 111m,
                ReceivableBalanceAfter = 111m,
                ReferenceId = 1,
                ReferenceNumber = "QA31-235959",
                TransactionDateUtc = txBeforeMidnightUtc,
                Username = "admin"
            });
            db.CustomerTransactions.Add(new CustomerTransaction
            {
                CustomerId = customer!.Id,
                TransactionType = CustomerTransactionType.SalesInvoice,
                Amount = 222m,
                ReceivableDelta = 222m,
                ReceivableBalanceAfter = 333m,
                ReferenceId = 2,
                ReferenceNumber = "QA31-000000",
                TransactionDateUtc = txAtMidnightUtc,
                Username = "admin"
            });
            await db.SaveChangesAsync();
        }

        // Day 1 only: 2026-12-01 => ONLY 111
        var day1 = await (await client.GetAsync($"api/v1/reports/party-balances?partyType=Customer&partyId={customer!.Id}&fromDate=2026-12-01&toDate=2026-12-01"))
            .Content.ReadFromJsonAsync<PartyBalanceReportDto>();
        var d1Row = Assert.Single(day1!.PagedRows.Items);
        output.WriteLine($"[S31 Day1 2026-12-01] Open={d1Row.OpeningBalance}, Deb={d1Row.PeriodDebits}, Close={d1Row.ClosingBalance}");

        // Day 2 only: 2026-12-02 => Opening 111, ONLY 222 debit, Closing 333
        var day2 = await (await client.GetAsync($"api/v1/reports/party-balances?partyType=Customer&partyId={customer.Id}&fromDate=2026-12-02&toDate=2026-12-02"))
            .Content.ReadFromJsonAsync<PartyBalanceReportDto>();
        var d2Row = Assert.Single(day2!.PagedRows.Items);
        output.WriteLine($"[S31 Day2 2026-12-02] Open={d2Row.OpeningBalance}, Deb={d2Row.PeriodDebits}, Close={d2Row.ClosingBalance}");

        // Range: 2026-12-01..2026-12-02 => Opening 0, Debit 333, Closing 333 (each counted once)
        var range = await (await client.GetAsync($"api/v1/reports/party-balances?partyType=Customer&partyId={customer.Id}&fromDate=2026-12-01&toDate=2026-12-02"))
            .Content.ReadFromJsonAsync<PartyBalanceReportDto>();
        var rRow = Assert.Single(range!.PagedRows.Items);
        output.WriteLine($"[S31 Range] Open={rRow.OpeningBalance}, Deb={rRow.PeriodDebits}, Close={rRow.ClosingBalance}");

        Assert.Equal(0m, d1Row.OpeningBalance);
        Assert.Equal(111m, d1Row.PeriodDebits);
        Assert.Equal(111m, d1Row.ClosingBalance);

        Assert.Equal(111m, d2Row.OpeningBalance);
        Assert.Equal(222m, d2Row.PeriodDebits);
        Assert.Equal(333m, d2Row.ClosingBalance);

        Assert.Equal(0m, rRow.OpeningBalance);
        Assert.Equal(333m, rRow.PeriodDebits);
        Assert.Equal(333m, rRow.ClosingBalance);
    }

    [Fact]
    public void Scenario31_LocalMidnight_UtcVsBusinessDate_Check()
    {
        // At 2026-12-01T22:30:00Z:
        //   UTC date (DateOnly.FromDateTime(utcNow.UtcDateTime)) = 2026-12-01
        //   Egypt Standard Time (UTC+2) local date              = 2026-12-02 00:30:00
        var justAfterCairoMidnightUtc = new DateTimeOffset(2026, 12, 1, 22, 30, 0, TimeSpan.Zero);

        var utcDate = DateOnly.FromDateTime(justAfterCairoMidnightUtc.UtcDateTime);
        var businessDate = BusinessTimeZoneResolver.ToBusinessDate(justAfterCairoMidnightUtc, "Egypt Standard Time");

        output.WriteLine($"[S31 Midnight] UTC instant = {justAfterCairoMidnightUtc:O}");
        output.WriteLine($"[S31 Midnight] DateOnly.FromDateTime(UtcNow) => {utcDate:yyyy-MM-dd}");
        output.WriteLine($"[S31 Midnight] BusinessTimeZoneResolver.ToBusinessDate('Egypt Standard Time') => {businessDate:yyyy-MM-dd}");

        Assert.Equal(new DateOnly(2026, 12, 1), utcDate);
        Assert.Equal(new DateOnly(2026, 12, 2), businessDate);
    }

    [Fact]
    public void Scenario32_GenerateArabicMultiPagePdfAndExcel_WithoutChangingFonts()
    {
        Directory.CreateDirectory(Scenario32OutputDir);

        var rows = Enumerable.Range(1, 85).Select(i => new PartyBalanceReportRowDto(
            PartyId: i,
            PartyCode: $"CUS-{i:D4}",
            PartyNameAr: $"شركة النور للتجارة والتوزيع فرع رقم {i} - منطقة القاهرة الكبرى",
            PartyNameEn: $"Al-Noor Trading Co #{i}",
            Phone: $"0100{i:D7}",
            AreaNameAr: i % 3 == 0 ? "مدينة نصر - الحي السابع" : i % 3 == 1 ? "المعادي الجديدة" : "المهندسين",
            AreaNameEn: "Cairo",
            OpeningBalance: i * 150.25m,
            PeriodDebits: i * 420.50m,
            PeriodCredits: i * 210.75m,
            PeriodNetChange: i * 209.75m,
            ClosingBalance: i * 360.00m)).ToList();

        var header = new ReportExportHeader(
            Title: "كشف أرصدة العملاء وحركاتهم (اختبار العربية والصفحات المتعددة)",
            Subtitle: "بيانات اختبارية طويلة - أرقام وعناوين عربية مختلطة | من 2026-12-01 إلى 2026-12-31",
            CompanyName: "شركة النخبة للتوريدات والتجارة العامة",
            CompanyLogo: null,
            SummaryCards:
            [
                new("إجمالي الرصيد الافتتاحي", rows.Sum(r => r.OpeningBalance).ToString("N2")),
                new("إجمالي حركات المدين", rows.Sum(r => r.PeriodDebits).ToString("N2")),
                new("إجمالي حركات الدائن", rows.Sum(r => r.PeriodCredits).ToString("N2")),
                new("إجمالي الرصيد الختامي", rows.Sum(r => r.ClosingBalance).ToString("N2"))
            ]);

        var columns = new List<ExportColumn<PartyBalanceReportRowDto>>
        {
            new("الكود", r => r.PartyCode),
            new("اسم العميل", r => r.PartyNameAr),
            new("المنطقة", r => r.AreaNameAr ?? "-"),
            new("الهاتف", r => r.Phone ?? "-"),
            new("افتتاحي", r => r.OpeningBalance.ToString("N2")),
            new("مدين", r => r.PeriodDebits.ToString("N2")),
            new("دائن", r => r.PeriodCredits.ToString("N2")),
            new("صافي الفترة", r => r.PeriodNetChange.ToString("N2")),
            new("الختامي", r => r.ClosingBalance.ToString("N2"))
        };

        // 1. PDF (do NOT modify fonts — exact current QuestPdfExportService behavior)
        var pdfService = new QuestPdfExportService();
        var pdfFile = pdfService.ExportReport(header, "Scenario32_AR", true, rows, columns);
        var pdfPath = Path.Combine(Scenario32OutputDir, "scenario32_ar.pdf");
        File.WriteAllBytes(pdfPath, pdfFile.Content);

        Assert.True(pdfFile.Content.Length > 1000);
        Assert.Equal((byte)'%', pdfFile.Content[0]);
        Assert.Equal((byte)'P', pdfFile.Content[1]);
        Assert.Equal((byte)'D', pdfFile.Content[2]);
        Assert.Equal((byte)'F', pdfFile.Content[3]);

        // 2. Excel (exact current ClosedXmlExcelExportService behavior)
        var excelService = new ClosedXmlExcelExportService();
        var excelFile = excelService.ExportReport(header, "Scenario32_AR", rows, columns);
        var excelPath = Path.Combine(Scenario32OutputDir, "scenario32_ar.xlsx");
        File.WriteAllBytes(excelPath, excelFile.Content);

        Assert.True(excelFile.Content.Length > 1000);
        using (var wb = new XLWorkbook(excelPath))
        {
            var ws = wb.Worksheets.First();
            Assert.True(ws.LastRowUsed()!.RowNumber() >= rows.Count);
            output.WriteLine($"[S32 Excel] Sheet='{ws.Name}', Rows={ws.LastRowUsed()!.RowNumber()}, Cols={ws.LastColumnUsed()!.ColumnNumber()}, Bytes={excelFile.Content.Length}");
        }

        output.WriteLine($"[S32 PDF] Saved to {pdfPath}, Bytes={pdfFile.Content.Length}");
        output.WriteLine($"[S32 Excel] Saved to {excelPath}");
    }

    [Fact]
    public async Task CashAndBankReport_WithTransactionsAfterToDate_ReconcilesOpeningAndClosingBalances()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // Seed exact treasury ledger directly in the isolated test DB:
        //   2026-12-01 (BEFORE fromDate): +10,000 -> BalanceAfter 10,000
        //   2026-12-02 (IN period):       + 2,000 -> BalanceAfter 12,000
        //   2026-12-02 (IN period):       -   500 -> BalanceAfter 11,500
        //   2026-12-03 (AFTER toDate):    + 3,000 -> BalanceAfter 14,500 (CurrentBalance)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var treasury = await db.CashTreasuries.FirstAsync();
            treasury.CurrentBalance = 14500m;

            db.FinancialTransactions.AddRange(
                new SalesSystem.Domain.Entities.Financial.FinancialTransaction
                {
                    TransactionDate = new DateOnly(2026, 12, 1),
                    TransactionDateUtc = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
                    TransactionType = FinancialTransactionType.OpeningBalance,
                    Direction = FinancialTransactionDirection.Inflow,
                    AccountType = PaymentAccountType.MainCashTreasury,
                    AccountNameAr = treasury.NameAr,
                    AccountNameEn = treasury.NameEn,
                    PaymentMethod = PaymentMethod.Cash,
                    Amount = 10000m,
                    SignedAmount = 10000m,
                    BalanceAfter = 10000m,
                    ReferenceType = "QA_CB",
                    ReferenceId = 1,
                    ReferenceNumber = "CB-OPEN"
                },
                new SalesSystem.Domain.Entities.Financial.FinancialTransaction
                {
                    TransactionDate = new DateOnly(2026, 12, 2),
                    TransactionDateUtc = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero),
                    TransactionType = FinancialTransactionType.CustomerCollection,
                    Direction = FinancialTransactionDirection.Inflow,
                    AccountType = PaymentAccountType.MainCashTreasury,
                    AccountNameAr = treasury.NameAr,
                    AccountNameEn = treasury.NameEn,
                    PaymentMethod = PaymentMethod.Cash,
                    Amount = 2000m,
                    SignedAmount = 2000m,
                    BalanceAfter = 12000m,
                    ReferenceType = "QA_CB",
                    ReferenceId = 2,
                    ReferenceNumber = "CB-D2-IN"
                },
                new SalesSystem.Domain.Entities.Financial.FinancialTransaction
                {
                    TransactionDate = new DateOnly(2026, 12, 2),
                    TransactionDateUtc = new DateTimeOffset(2026, 12, 2, 14, 0, 0, TimeSpan.Zero),
                    TransactionType = FinancialTransactionType.SupplierPayment,
                    Direction = FinancialTransactionDirection.Outflow,
                    AccountType = PaymentAccountType.MainCashTreasury,
                    AccountNameAr = treasury.NameAr,
                    AccountNameEn = treasury.NameEn,
                    PaymentMethod = PaymentMethod.Cash,
                    Amount = 500m,
                    SignedAmount = -500m,
                    BalanceAfter = 11500m,
                    ReferenceType = "QA_CB",
                    ReferenceId = 3,
                    ReferenceNumber = "CB-D2-OUT"
                },
                new SalesSystem.Domain.Entities.Financial.FinancialTransaction
                {
                    TransactionDate = new DateOnly(2026, 12, 3),
                    TransactionDateUtc = new DateTimeOffset(2026, 12, 3, 11, 0, 0, TimeSpan.Zero),
                    TransactionType = FinancialTransactionType.CustomerCollection,
                    Direction = FinancialTransactionDirection.Inflow,
                    AccountType = PaymentAccountType.MainCashTreasury,
                    AccountNameAr = treasury.NameAr,
                    AccountNameEn = treasury.NameEn,
                    PaymentMethod = PaymentMethod.Cash,
                    Amount = 3000m,
                    SignedAmount = 3000m,
                    BalanceAfter = 14500m,
                    ReferenceType = "QA_CB",
                    ReferenceId = 4,
                    ReferenceNumber = "CB-D3-AFTER"
                });

            await db.SaveChangesAsync();
        }

        // Filtering ONLY 2026-12-02..2026-12-02 MUST give:
        //   OpeningBalance = 10,000
        //   TotalInflows   =  2,000
        //   TotalOutflows  =    500
        //   NetMovement    =  1,500
        //   ClosingBalance = 11,500
        var repResp = await client.GetAsync("api/v1/reports/cash-bank?accountType=MainCashTreasury&fromDate=2026-12-02&toDate=2026-12-02");
        Assert.Equal(HttpStatusCode.OK, repResp.StatusCode);
        var rep = (await repResp.Content.ReadFromJsonAsync<CashAndBankReportDto>())!;

        output.WriteLine($"[CB 2026-12-02] Open={rep.Summary.TotalOpeningBalance}, In={rep.Summary.TotalInflows}, Out={rep.Summary.TotalOutflows}, Net={rep.Summary.NetMovement}, Close={rep.Summary.TotalClosingBalance}");
        Assert.Equal(10000m, rep.Summary.TotalOpeningBalance);
        Assert.Equal(2000m, rep.Summary.TotalInflows);
        Assert.Equal(500m, rep.Summary.TotalOutflows);
        Assert.Equal(1500m, rep.Summary.NetMovement);
        Assert.Equal(11500m, rep.Summary.TotalClosingBalance);
    }

    [Fact]
    public async Task Defect19_AuditLogsAndBackups_PagedResult_UsesCorrectArgumentOrder()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // Trigger a few audit entries by creating master data
        for (var i = 1; i <= 4; i++)
        {
            await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest($"دولة {i}", $"Country {i}", true));
        }

        // Audit logs page 1 size 2 => TotalCount >= 4, PageNumber == 1, PageSize == 2
        var auditResp = await client.GetAsync("api/v1/system-operations/audit-logs?pageNumber=1&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var auditPage = (await auditResp.Content.ReadFromJsonAsync<PagedResult<SalesSystem.Contracts.SystemOperations.AuditLogDto>>())!;
        output.WriteLine($"[DEFECT-19 AuditLogs] Items={auditPage.Items.Count}, TotalCount={auditPage.TotalCount}, PageNumber={auditPage.PageNumber}, PageSize={auditPage.PageSize}");
        Assert.Equal(2, auditPage.Items.Count);
        Assert.True(auditPage.TotalCount >= 4, $"Expected TotalCount >= 4, got {auditPage.TotalCount}");
        Assert.Equal(1, auditPage.PageNumber);
        Assert.Equal(2, auditPage.PageSize);

        // Backup history page 1 size 5 => TotalCount == 0, PageNumber == 1, PageSize == 5
        var backupResp = await client.GetAsync("api/v1/system-operations/backups?pageNumber=1&pageSize=5");
        Assert.Equal(HttpStatusCode.OK, backupResp.StatusCode);
        var backupPage = (await backupResp.Content.ReadFromJsonAsync<PagedResult<SalesSystem.Contracts.SystemOperations.BackupRecordDto>>())!;
        output.WriteLine($"[DEFECT-19 Backups] Items={backupPage.Items.Count}, TotalCount={backupPage.TotalCount}, PageNumber={backupPage.PageNumber}, PageSize={backupPage.PageSize}");
        Assert.Equal(0, backupPage.TotalCount);
        Assert.Equal(1, backupPage.PageNumber);
        Assert.Equal(5, backupPage.PageSize);
    }
}
