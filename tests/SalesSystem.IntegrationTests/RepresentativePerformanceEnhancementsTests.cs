using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SalesSystem.Application.Abstractions.Export;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Modules.Reports;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Purchasing;
using SalesSystem.Contracts.Reports;
using SalesSystem.Contracts.Sales;
using SalesSystem.Domain.Entities.Financial;
using SalesSystem.Domain.Entities.MasterData;
using SalesSystem.Domain.Entities.Sales;
using SalesSystem.Domain.Entities.Vehicles;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class RepresentativePerformanceEnhancementsTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SalesTargets_Create_Update_PreserveHistory_AndCalculateAchievement()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        // 1. Setup Sales Representative
        int repId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rep = new SalesRepresentative
            {
                Code = "REP-TGT1",
                NameAr = "مندوب أهداف",
                NameEn = "Target Rep",
                IsActive = true
            };
            db.SalesRepresentatives.Add(rep);
            await db.SaveChangesAsync();
            repId = rep.Id;
        }

        // 2. Set Target for 2026 (Version 1)
        var targetReq1 = new SetSalesRepresentativeTargetRequest(
            SalesRepresentativeId: repId,
            FinancialYear: 2026,
            Month1Amount: 10000m,
            Month2Amount: 10000m,
            Month3Amount: 10000m,
            Month4Amount: 10000m,
            Month5Amount: 10000m,
            Month6Amount: 10000m,
            Month7Amount: 10000m,
            Month8Amount: 10000m,
            Month9Amount: 10000m,
            Month10Amount: 10000m,
            Month11Amount: 10000m,
            Month12Amount: 10000m,
            Notes: "Initial 2026 Target");

        var createResp = await client.PostAsJsonAsync("api/v1/sales-targets", targetReq1);
        Assert.Equal(HttpStatusCode.OK, createResp.StatusCode);
        var createdDto = await createResp.Content.ReadFromJsonAsync<SalesRepresentativeTargetDto>();
        Assert.NotNull(createdDto);
        Assert.Equal(1, createdDto.Version);
        Assert.True(createdDto.IsCurrent);
        Assert.Equal(120000m, createdDto.AnnualTargetAmount);

        // 3. Update Target (Version 2)
        var targetReq2 = targetReq1 with
        {
            Month1Amount = 15000m,
            Notes = "Revised Jan Target"
        };
        var updateResp = await client.PostAsJsonAsync("api/v1/sales-targets", targetReq2);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);
        var updatedDto = await updateResp.Content.ReadFromJsonAsync<SalesRepresentativeTargetDto>();
        Assert.NotNull(updatedDto);
        Assert.Equal(2, updatedDto.Version);
        Assert.True(updatedDto.IsCurrent);
        Assert.Equal(125000m, updatedDto.AnnualTargetAmount);

        // 4. Verify History endpoint preserves both versions
        var histResp = await client.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2026/history");
        Assert.Equal(HttpStatusCode.OK, histResp.StatusCode);
        var history = await histResp.Content.ReadFromJsonAsync<List<SalesRepresentativeTargetDto>>();
        Assert.NotNull(history);
        Assert.Equal(2, history.Count);
        Assert.Contains(history, h => h.Version == 2 && h.IsCurrent && h.AnnualTargetAmount == 125000m && h.SalesRepresentativeCode == "REP-TGT1");
        Assert.Contains(history, h => h.Version == 1 && !h.IsCurrent && h.SupersededAtUtc != null && h.AnnualTargetAmount == 120000m);

        // 5. Test Missing Target returns 404
        var missingResp = await client.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2020");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);

        // 6. Test Validation error on negative target
        var badResp = await client.PostAsJsonAsync("api/v1/sales-targets", targetReq1 with { Month1Amount = -500m });
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);
    }

    [Fact]
    public async Task SalariesAndIncentives_SeparateEndpoints_AndHistoricalSalaries()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        int repId;
        int empId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var rep = new SalesRepresentative
            {
                Code = "REP-SAL1",
                NameAr = "مندوب رواتب",
                NameEn = "Salary Rep",
                IsActive = true
            };
            db.SalesRepresentatives.Add(rep);

            var emp = new Employee
            {
                Code = "EMP-SAL1",
                NameAr = "موظف رواتب",
                NameEn = "Salary Emp",
                JobTitle = "Accountant",
                Department = "Finance",
                IsActive = true
            };
            db.Employees.Add(emp);
            await db.SaveChangesAsync();

            repId = rep.Id;
            empId = emp.Id;

            // Historical Salary for Representative:
            // Jan 1 to Jun 30: 10,000 / month
            db.SalesRepresentativeSalaries.Add(new SalesRepresentativeSalary
            {
                SalesRepresentativeId = repId,
                MonthlyBaseSalary = 10000m,
                EffectiveFromDate = new DateOnly(2026, 1, 1),
                EffectiveToDate = new DateOnly(2026, 6, 30),
                IsCurrent = false,
                Notes = "H1 Salary"
            });
            // Jul 1 onward: 12,000 / month
            db.SalesRepresentativeSalaries.Add(new SalesRepresentativeSalary
            {
                SalesRepresentativeId = repId,
                MonthlyBaseSalary = 12000m,
                EffectiveFromDate = new DateOnly(2026, 7, 1),
                EffectiveToDate = null,
                IsCurrent = true,
                Notes = "H2 Salary"
            });

            // Employee Salary:
            db.EmployeeSalaries.Add(new EmployeeSalary
            {
                EmployeeId = empId,
                MonthlyBaseSalary = 8000m,
                EffectiveFromDate = new DateOnly(2026, 1, 1),
                IsCurrent = true,
                Notes = "Current Salary"
            });

            // Representative Incentive:
            db.SalesRepresentativeIncentives.Add(new SalesRepresentativeIncentive
            {
                SalesRepresentativeId = repId,
                Year = 2026,
                Month = 3,
                TransactionDate = new DateOnly(2026, 3, 15),
                Amount = 1500m,
                Description = "Q1 Incentive",
                Status = "Approved"
            });

            // Employee Incentive:
            db.EmployeeIncentives.Add(new EmployeeIncentive
            {
                EmployeeId = empId,
                Year = 2026,
                Month = 3,
                TransactionDate = new DateOnly(2026, 3, 20),
                Amount = 800m,
                Description = "Bonus",
                Status = "Approved"
            });

            await db.SaveChangesAsync();
        }

        // 1. Verify Representative Salary endpoint
        var repSalResp = await client.GetAsync($"api/v1/salaries/representatives?representativeId={repId}");
        Assert.Equal(HttpStatusCode.OK, repSalResp.StatusCode);
        var repSalaries = await repSalResp.Content.ReadFromJsonAsync<List<SalesRepresentativeSalaryDto>>();
        Assert.NotNull(repSalaries);
        Assert.Equal(2, repSalaries.Count);
        Assert.Contains(repSalaries, s => s.MonthlyBaseSalary == 10000m && !s.IsCurrent);
        Assert.Contains(repSalaries, s => s.MonthlyBaseSalary == 12000m && s.IsCurrent);

        // 2. Verify Employee Salary endpoint
        var empSalResp = await client.GetAsync($"api/v1/salaries/employees?employeeId={empId}");
        Assert.Equal(HttpStatusCode.OK, empSalResp.StatusCode);
        var empSalaries = await empSalResp.Content.ReadFromJsonAsync<List<EmployeeSalaryDto>>();
        Assert.NotNull(empSalaries);
        Assert.Single(empSalaries);
        Assert.Equal(8000m, empSalaries[0].MonthlyBaseSalary);
        Assert.Equal("Accountant", empSalaries[0].JobTitle);

        // 3. Verify Representative Incentive endpoint
        var repIncResp = await client.GetAsync($"api/v1/incentives/representatives?representativeId={repId}");
        Assert.Equal(HttpStatusCode.OK, repIncResp.StatusCode);
        var repIncentives = await repIncResp.Content.ReadFromJsonAsync<List<SalesRepresentativeIncentiveDto>>();
        Assert.NotNull(repIncentives);
        Assert.Single(repIncentives);
        Assert.Equal(1500m, repIncentives[0].Amount);

        // 4. Verify Employee Incentive endpoint
        var empIncResp = await client.GetAsync($"api/v1/incentives/employees?employeeId={empId}");
        Assert.Equal(HttpStatusCode.OK, empIncResp.StatusCode);
        var empIncentives = await empIncResp.Content.ReadFromJsonAsync<List<EmployeeIncentiveDto>>();
        Assert.NotNull(empIncentives);
        Assert.Single(empIncentives);
        Assert.Equal(800m, empIncentives[0].Amount);
    }

    [Fact]
    public async Task RepresentativePerformance_CalculatesCustomers_Target_Vehicles_Products_GrossProfit_AndNetContribution()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startOfMonth = new DateOnly(today.Year, today.Month, 1);
        var endOfMonth = startOfMonth.AddMonths(1).AddDays(-1);

        // 1. Setup Master Data
        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-FULL1", "أحمد مندوب", "Ahmed Rep", "0109999999", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var c1 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-F1", "عميل 1", "Cust 1", "0111111111", null, area!.Id, "Maadi", 100000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var c2 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-F2", "عميل 2", "Cust 2", "0111111112", null, area.Id, "Maadi", 100000m, false, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var c3 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-F3", "عميل 3", "Cust 3", "0111111113", null, area.Id, "Maadi", 100000m, false, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();
        var c4 = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-F4", "عميل 4", "Cust 4", "0111111114", null, area.Id, "Maadi", 100000m, false, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        var supplier = await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-F1", "مورد 1", "Supplier 1", "0122222222", null, area.Id, "Maadi", true)))
            .Content.ReadFromJsonAsync<SupplierDto>();

        var cat = await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("أدوات", "Tools", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>();
        var unit = await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة", "Piece", true)))
            .Content.ReadFromJsonAsync<UnitDto>();

        var prodA = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-A", "منتج أ", "Product A", null, cat!.Id, unit!.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();
        var prodB = await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-B", "منتج ب", "Product B", null, cat.Id, unit.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>();

        var wh = await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-MAIN", "مستودع رئيسي", "Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>();

        // 2. Initial stock via Purchase Invoice (50 units each @ 50 EGP)
        var purResp = await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier!.Id, null, startOfMonth, wh!.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [
                new PurchaseInvoiceLineRequest(prodA!.Id, null, unit.Id, 50m, 50m, 0m, null),
                new PurchaseInvoiceLineRequest(prodB!.Id, null, unit.Id, 50m, 50m, 0m, null)
            ],
            []));
        purResp.EnsureSuccessStatusCode();
        var pur = (await purResp.Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion)))
            .EnsureSuccessStatusCode();

        // 3. Sales Invoices:
        // Invoice 1: C1 buys 10 units of Prod A @ 100 = 1000 EGP (in current month -> Active)
        var inv1Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            c1!.Id, rep!.Id, wh.Id, null, startOfMonth, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodA.Id, null, unit.Id, 10m, 100m, DiscountType.Percentage, 0m, null)],
            []));
        inv1Resp.EnsureSuccessStatusCode();
        var inv1 = (await inv1Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv1.Id}/approve", new ApproveDocumentRequest(inv1.RowVersion)))
            .EnsureSuccessStatusCode();

        // Invoice 2: C2 buys 4 units of Prod B @ 100 = 400 EGP (in current month -> Active)
        var inv2Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            c2!.Id, rep.Id, wh.Id, null, startOfMonth, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodB.Id, null, unit.Id, 4m, 100m, DiscountType.Percentage, 0m, null)],
            []));
        inv2Resp.EnsureSuccessStatusCode();
        var inv2 = (await inv2Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv2.Id}/approve", new ApproveDocumentRequest(inv2.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Collection Voucher for C2 (in current month -> Active): 300 EGP (within receivable of 400)
        var vchResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today, 300m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, c2.Id, null, null, null, "Collection", null));
        vchResp.EnsureSuccessStatusCode();
        var vch = (await vchResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vch.Id}/approve", new ApproveDocumentRequest(vch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. C3 had an invoice 120 days ago and collection 115 days ago (> 3 months -> Inactive)
        var inv3Resp = await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            c3!.Id, rep.Id, wh.Id, null, today.AddDays(-120), DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
            null, null, null, null, null,
            [new SalesInvoiceLineRequest(prodB.Id, null, unit.Id, 2m, 100m, DiscountType.Percentage, 0m, null)],
            []));
        inv3Resp.EnsureSuccessStatusCode();
        var inv3 = (await inv3Resp.Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv3.Id}/approve", new ApproveDocumentRequest(inv3.RowVersion)))
            .EnsureSuccessStatusCode();

        var vchOldResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.CustomerCollection, null, today.AddDays(-115), 100m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, c3.Id, null, null, null, "Old Collection", null));
        vchOldResp.EnsureSuccessStatusCode();
        var vchOld = (await vchOldResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{vchOld.Id}/approve", new ApproveDocumentRequest(vchOld.RowVersion)))
            .EnsureSuccessStatusCode();

        // C4 has no transactions and was created > 90 days ago -> Inactive (pre-existing customer outside 90-day grace period)

        // 6. Set Target for Rep: 2000 per month
        await client.PostAsJsonAsync("api/v1/sales-targets", new SetSalesRepresentativeTargetRequest(
            SalesRepresentativeId: rep.Id,
            FinancialYear: today.Year,
            Month1Amount: 2000m, Month2Amount: 2000m, Month3Amount: 2000m, Month4Amount: 2000m,
            Month5Amount: 2000m, Month6Amount: 2000m, Month7Amount: 2000m, Month8Amount: 2000m,
            Month9Amount: 2000m, Month10Amount: 2000m, Month11Amount: 2000m, Month12Amount: 2000m));

        // 7. Seed Vehicle Expense, Salary, and Incentive (plus backdate C4 outside the 90-day onboarding grace window)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var c4Entity = await db.Customers.FirstAsync(c => c.Id == c4!.Id);
            c4Entity.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-120);

            var vehicle = new Vehicle
            {
                PlateNumber = "ABC-999",
                Make = "Toyota",
                Model = "Hilux",
                ManufacturingYear = 2022
            };
            db.Vehicles.Add(vehicle);
            await db.SaveChangesAsync();

            db.VehicleExpenses.Add(new VehicleExpense
            {
                ExpenseNumber = "VEXP-01",
                ExpenseDate = today,
                VehicleId = vehicle.Id,
                ResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
                ResponsiblePersonId = rep.Id,
                CategoryType = VehicleExpenseCategoryType.Fuel,
                Amount = 150m,
                OdometerReading = 1000m,
                Status = DocumentStatus.Approved,
                Description = "Fuel"
            });

            db.SalesRepresentativeSalaries.Add(new SalesRepresentativeSalary
            {
                SalesRepresentativeId = rep.Id,
                MonthlyBaseSalary = 1000m,
                EffectiveFromDate = new DateOnly(today.Year, 1, 1),
                IsCurrent = true
            });

            db.SalesRepresentativeIncentives.Add(new SalesRepresentativeIncentive
            {
                SalesRepresentativeId = rep.Id,
                Year = today.Year,
                Month = today.Month,
                TransactionDate = today,
                Amount = 200m,
                Description = "Sales Bonus",
                Status = "Approved"
            });

            await db.SaveChangesAsync();
        }

        // 8. Execute Representative Performance Report
        var reportResp = await client.GetAsync($"api/v1/reports/representative-performance?representativeId={rep.Id}&fromDate={startOfMonth:yyyy-MM-dd}&toDate={endOfMonth:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);
        var report = (await reportResp.Content.ReadFromJsonAsync<RepresentativePerformanceReportDto>())!;
        Assert.NotNull(report);
        Assert.Single(report.PagedRows.Items);

        var row = report.PagedRows.Items[0];

        // 1. Customers Breakdown (Total: 4, Active: 2, Inactive: 2)
        Assert.Equal(4, row.TotalCustomersCount);
        Assert.Equal(2, row.ActiveCustomersCount);
        Assert.Equal(2, row.InactiveCustomersCount);

        // 2. Sales Target (Month target = 2000m, Net Sales = 1400m)
        Assert.True(row.IsTargetDefined);
        Assert.Equal(2000m, row.TargetAmount);
        Assert.Equal(1400m, row.NetSales);
        Assert.Equal(70m, row.AchievementPercentage); // 1400 / 2000 * 100 = 70%
        Assert.Equal(600m, row.RemainingTargetAmount);

        // 3. Vehicle Expenses (150m)
        Assert.Equal(150m, row.ApprovedVehicleExpenses);

        // 4. Products:
        // Prod A: 10 sold -> Top Selling
        // Prod B: 4 sold -> Least Selling
        Assert.Equal("PRD-A", row.TopSellingProductCode);
        Assert.Equal(10m, row.TopSellingProductNetQuantity);
        Assert.Equal("PRD-B", row.LeastSellingProductCode);
        Assert.Equal(4m, row.LeastSellingProductNetQuantity);

        // 5. Gross Profit:
        // Net Sales = 1400m
        // Net COGS = 10 * 50 + 4 * 50 = 500 + 200 = 700m
        // Gross Profit = 1400 - 700 = 700m
        Assert.Equal(700m, row.GrossProfit);

        // 6. Net Representative Contribution:
        // Gross Profit (700) - Salary (1000) - Incentive (200) - Vehicle Expenses (150) = -650m
        Assert.True(row.IsSalaryDataAvailable);
        Assert.True(row.IsIncentiveDataAvailable);
        Assert.Equal(1000m, row.SalaryCost);
        Assert.Equal(200m, row.IncentivesAmount);
        Assert.Equal(-650m, row.NetContribution);
    }

    [Fact]
    public async Task SalaryAndIncentiveVouchers_LinkBeneficiary_SeparateEndpoints_AndFeedReports()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startOfMonth = new DateOnly(today.Year, today.Month, 1);
        var endOfMonth = startOfMonth.AddMonths(1).AddDays(-1);

        int repId;
        int empId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rep = new SalesRepresentative
            {
                Code = "REP-RAMI",
                NameAr = "رامي",
                NameEn = "Rami",
                IsActive = true
            };
            var emp = new Employee
            {
                Code = "EMP-HR1",
                NameAr = "موظف مالي",
                NameEn = "Finance Employee",
                JobTitle = "Accountant",
                IsActive = true
            };
            db.SalesRepresentatives.Add(rep);
            db.Employees.Add(emp);
            await db.SaveChangesAsync();
            repId = rep.Id;
            empId = emp.Id;
        }

        // 1. Seed Treasury opening balance so cash outflow succeeds
        var openResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, startOfMonth, 50000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null, null, null, null, null, "Opening Treasury", null));
        openResp.EnsureSuccessStatusCode();
        var openVch = (await openResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{openVch.Id}/approve", new ApproveDocumentRequest(openVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 2. Validation: Salary voucher without beneficiary or with BOTH beneficiaries must fail
        var missingBenResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Salaries,
            null, null, null, null, "No beneficiary", null));
        Assert.Equal(HttpStatusCode.BadRequest, missingBenResp.StatusCode);

        var bothBenResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Salaries,
            null, null, null, null, "Both beneficiaries", null, repId, empId));
        Assert.Equal(HttpStatusCode.BadRequest, bothBenResp.StatusCode);

        // 3. Pay 10,000 Salary to Rami (SalesRepresentative)
        var salResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 10000m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Salaries,
            null, null, null, null, "Rami Monthly Salary", null, repId, null));
        salResp.EnsureSuccessStatusCode();
        var salVch = (await salResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        Assert.Equal(repId, salVch.SalesRepresentativeId);
        Assert.Null(salVch.EmployeeId);
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{salVch.Id}/approve", new ApproveDocumentRequest(salVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 4. Pay 2,500 Incentive to Employee
        var incResp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.ExpensePayment, null, today, 2500m, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, FinancialExpenseCategory.Incentives,
            null, null, null, null, "Employee Bonus", null, null, empId));
        incResp.EnsureSuccessStatusCode();
        var incVch = (await incResp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        Assert.Equal(empId, incVch.EmployeeId);
        Assert.Null(incVch.SalesRepresentativeId);
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{incVch.Id}/approve", new ApproveDocumentRequest(incVch.RowVersion)))
            .EnsureSuccessStatusCode();

        // 5. Verify Compensation Endpoints preserve strict separation & display voucher numbers
        var repSals = (await client.GetFromJsonAsync<List<SalesRepresentativeSalaryDto>>($"api/v1/salaries/representatives?representativeId={repId}"))!;
        Assert.Single(repSals);
        Assert.Equal(10000m, repSals[0].MonthlyBaseSalary);
        Assert.Equal(salVch.VoucherNumber, repSals[0].VoucherNumber);

        var empSals = (await client.GetFromJsonAsync<List<EmployeeSalaryDto>>($"api/v1/salaries/employees?employeeId={empId}"))!;
        Assert.Empty(empSals);

        var empIncs = (await client.GetFromJsonAsync<List<EmployeeIncentiveDto>>($"api/v1/incentives/employees?employeeId={empId}"))!;
        Assert.Single(empIncs);
        Assert.Equal(2500m, empIncs[0].Amount);
        Assert.Equal(incVch.VoucherNumber, empIncs[0].VoucherNumber);

        var repIncs = (await client.GetFromJsonAsync<List<SalesRepresentativeIncentiveDto>>($"api/v1/incentives/representatives?representativeId={repId}"))!;
        Assert.Empty(repIncs);

        // 6. Verify Representative Performance calculates Salary = 10,000, Incentives = 0 (missing incentives defaulted to 0), NetContribution = -10,000
        var report = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?representativeId={repId}&fromDate={startOfMonth:yyyy-MM-dd}&toDate={endOfMonth:yyyy-MM-dd}"))!;
        Assert.Single(report.PagedRows.Items);
        var row = report.PagedRows.Items[0];
        Assert.True(row.IsSalaryDataAvailable);
        Assert.True(row.IsIncentiveDataAvailable);
        Assert.Equal(10000m, row.SalaryCost);
        Assert.Equal(0m, row.IncentivesAmount);
        Assert.Equal(-10000m, row.NetContribution);
        Assert.Equal(-10000m, report.Summary.TotalNetRepresentativeContribution);
    }

    [Fact]
    public async Task SalesTargets_RbacEnforcement_DistinguishesViewCreateAndUpdate()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();
        int repId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rep = new SalesRepresentative { Code = "REP-RBAC-T", NameAr = "مندوب", NameEn = "RBAC Rep", IsActive = true };
            db.SalesRepresentatives.Add(rep);
            await db.SaveChangesAsync();
            repId = rep.Id;
        }

        var anon = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("api/v1/sales-targets")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2026/history")).StatusCode);

        var treasuryOnly = await factory.CreateUserClientAsync("tgt_treasury", "User@12345", [Permissions.Treasury.View], []);
        Assert.Equal(HttpStatusCode.Forbidden, (await treasuryOnly.GetAsync("api/v1/sales-targets")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await treasuryOnly.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2026")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await treasuryOnly.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2026/history")).StatusCode);

        var targetReq = new SetSalesRepresentativeTargetRequest(
            repId, 2026,
            1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m,
            "RBAC test");
        Assert.Equal(HttpStatusCode.Forbidden, (await treasuryOnly.PostAsJsonAsync("api/v1/sales-targets", targetReq)).StatusCode);

        var salesViewOnly = await factory.CreateUserClientAsync("tgt_view", "User@12345", [Permissions.Sales.View], []);
        Assert.Equal(HttpStatusCode.OK, (await salesViewOnly.GetAsync("api/v1/sales-targets")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await salesViewOnly.GetAsync($"api/v1/sales-targets/representative/{repId}/year/2026/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await salesViewOnly.PostAsJsonAsync("api/v1/sales-targets", targetReq)).StatusCode);

        // User with Sales.Update ONLY cannot create initial V1 target (requires Sales.Create)
        var updateOnly = await factory.CreateUserClientAsync("tgt_update", "User@12345", [Permissions.Sales.View, Permissions.Sales.Update], []);
        Assert.Equal(HttpStatusCode.Forbidden, (await updateOnly.PostAsJsonAsync("api/v1/sales-targets", targetReq)).StatusCode);

        // User with Sales.Create ONLY can create initial V1 target
        var createOnly = await factory.CreateUserClientAsync("tgt_create", "User@12345", [Permissions.Sales.View, Permissions.Sales.Create], []);
        var v1Resp = await createOnly.PostAsJsonAsync("api/v1/sales-targets", targetReq);
        Assert.Equal(HttpStatusCode.OK, v1Resp.StatusCode);

        // User with Sales.Create ONLY cannot supersede existing V1 into V2 (requires Sales.Update)
        var v2Req = targetReq with { Month1Amount = 2000m, Notes = "V2" };
        Assert.Equal(HttpStatusCode.Forbidden, (await createOnly.PostAsJsonAsync("api/v1/sales-targets", v2Req)).StatusCode);

        // User with Sales.Update can now update V1 into V2
        var v2Resp = await updateOnly.PostAsJsonAsync("api/v1/sales-targets", v2Req);
        Assert.Equal(HttpStatusCode.OK, v2Resp.StatusCode);
        var v2Dto = await v2Resp.Content.ReadFromJsonAsync<SalesRepresentativeTargetDto>();
        Assert.NotNull(v2Dto);
        Assert.Equal(2, v2Dto.Version);
    }

    [Fact]
    public async Task CompensationEndpoints_RbacEnforcement_RequireTreasuryView()
    {
        string[] endpoints =
        [
            "api/v1/salaries/representatives",
            "api/v1/salaries/employees",
            "api/v1/incentives/representatives",
            "api/v1/incentives/employees"
        ];

        var anon = factory.CreateClient();
        foreach (var ep in endpoints)
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(ep)).StatusCode);

        var salesAndReports = await factory.CreateUserClientAsync("comp_denied", "User@12345", [Permissions.Sales.View, Permissions.Reports.View], []);
        foreach (var ep in endpoints)
            Assert.Equal(HttpStatusCode.Forbidden, (await salesAndReports.GetAsync(ep)).StatusCode);

        var treasuryViewer = await factory.CreateUserClientAsync("comp_allowed", "User@12345", [Permissions.Treasury.View], []);
        foreach (var ep in endpoints)
            Assert.Equal(HttpStatusCode.OK, (await treasuryViewer.GetAsync(ep)).StatusCode);
    }

    [Fact]
    public async Task RepresentativePerformance_Exports_IncludeWarehouseMetadata_AllKpis_AndAvailabilityFallbacks()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startOfMonth = new DateOnly(today.Year, today.Month, 1);
        var endOfMonth = startOfMonth.AddMonths(1).AddDays(-1);

        // 1. Master data: 2 Reps (Rep1 with dedicated warehouse + target + salary; Rep2 without target or salary) + 1 Main warehouse
        var country = (await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "مدينة نصر", "Nasr City", true)))
            .Content.ReadFromJsonAsync<AreaDto>())!;

        var rep1 = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-EXP1", "مندوب التصدير الأول", "Export Rep One", "0101112233", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var rep2 = (await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-EXP2", "مندوب التصدير الثاني", "Export Rep Two", "0102223344", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var whCar1 = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-EXP-CAR1", "مستودع سيارة أولى", "Export Car Warehouse 1", WarehouseType.SubWarehouse, rep1.Id, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;
        var whMain = (await (await client.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest(
            "WH-EXP-MAIN", "المستودع الرئيسي", "Export Main Warehouse", WarehouseType.Main, null, true)))
            .Content.ReadFromJsonAsync<WarehouseDto>())!;

        var cust1 = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-EXP1", "عميل 1", "Cust Export 1", "0110000001", null, area.Id, "Nasr", 100000m, false, rep1.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;
        var cust2 = (await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-EXP2", "عميل 2", "Cust Export 2", "0110000002", null, area.Id, "Nasr", 100000m, false, rep2.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>())!;

        var supplier = (await (await client.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest(
            "SUP-EXP1", "مورد تصدير", "Export Supplier", "0120000001", null, area.Id, "Nasr", true)))
            .Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await client.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة", "Category", true)))
            .Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await client.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("وحدة", "Unit", true)))
            .Content.ReadFromJsonAsync<UnitDto>())!;
        var prodTop = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-TOP", "منتج أعلى", "Top Item", null, cat.Id, unit.Id, 200m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var prodLow = (await (await client.PostAsJsonAsync("api/v1/products", new CreateProductRequest(
            "PRD-LOW", "منتج أقل", "Low Item", null, cat.Id, unit.Id, 100m, true, [])))
            .Content.ReadFromJsonAsync<ProductDetailDto>())!;

        // Purchase stock into whMain and transfer to whCar1
        var purMain = (await (await client.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            supplier.Id, null, startOfMonth, whMain.Id, 0m, 0m, PurchasePaymentType.Credit, 0m, null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prodTop.Id, null, unit.Id, 20m, 100m, 0m, null),
             new PurchaseInvoiceLineRequest(prodLow.Id, null, unit.Id, 40m, 50m, 0m, null)], [])))
            .Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/purchasing/invoices/{purMain.Id}/approve", new ApproveDocumentRequest(purMain.RowVersion)))
            .EnsureSuccessStatusCode();

        var trnCar = (await (await client.PostAsJsonAsync("api/v1/inventory/documents", new CreateInventoryDocumentRequest(
            InventoryDocumentType.WarehouseTransfer, null, startOfMonth, whMain.Id, whCar1.Id, "Stock car wh", null,
            [new InventoryDocumentLineRequest(prodTop.Id, null, unit.Id, 10m, 0m, StockStatus.Available, null, null, null),
             new InventoryDocumentLineRequest(prodLow.Id, null, unit.Id, 10m, 0m, StockStatus.Available, null, null, null)])))
            .Content.ReadFromJsonAsync<InventoryDocumentDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/inventory/documents/{trnCar.Id}/approve", new ApproveDocumentRequest(trnCar.RowVersion)))
            .EnsureSuccessStatusCode();

        // Rep1 sale from whCar1: 5 x PRD-TOP (@200 = 1000) + 1 x PRD-LOW (@100 = 100) => 1100 Gross, 500 Cash paid
        var inv1 = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust1.Id, rep1.Id, whCar1.Id, null, startOfMonth, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Partial, 500m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prodTop.Id, null, unit.Id, 5m, 200m, DiscountType.FixedAmount, 0m, null),
             new SalesInvoiceLineRequest(prodLow.Id, null, unit.Id, 1m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv1.Id}/approve", new ApproveDocumentRequest(inv1.RowVersion)))
            .EnsureSuccessStatusCode();

        // Rep2 sale from whMain: 2 x PRD-LOW (@100 = 200), Cash
        var inv2 = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust2.Id, rep2.Id, whMain.Id, null, startOfMonth, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 200m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prodLow.Id, null, unit.Id, 2m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{inv2.Id}/approve", new ApproveDocumentRequest(inv2.RowVersion)))
            .EnsureSuccessStatusCode();

        // Historical NULL-rep invoice on whMain
        var invNull = (await (await client.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
            cust2.Id, rep2.Id, whMain.Id, null, startOfMonth, DiscountType.FixedAmount, 0m, null, SalesPaymentType.Cash, 300m,
            PaymentMethod.Cash, PaymentAccountType.MainCashTreasury, null, null, null,
            [new SalesInvoiceLineRequest(prodLow.Id, null, unit.Id, 3m, 100m, DiscountType.FixedAmount, 0m, null)], [])))
            .Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
        (await client.PostAsJsonAsync($"api/v1/sales/invoices/{invNull.Id}/approve", new ApproveDocumentRequest(invNull.RowVersion)))
            .EnsureSuccessStatusCode();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SalesInvoices.Where(i => i.Id == invNull.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.SalesRepresentativeId, (int?)null));

            // Target, Salary, Incentive, and Vehicle Expense ONLY for Rep1 (Rep2 stays without target/salary/incentive)
            var t1 = new SalesRepresentativeTarget
            {
                SalesRepresentativeId = rep1.Id,
                FinancialYear = today.Year,
                Version = 1,
                IsCurrent = true
            };
            typeof(SalesRepresentativeTarget).GetProperty($"Month{today.Month}Amount")!.SetValue(t1, 2000m);
            t1.AnnualTargetAmount = 2000m;
            db.SalesRepresentativeTargets.Add(t1);

            db.SalesRepresentativeSalaries.Add(new SalesRepresentativeSalary
            {
                SalesRepresentativeId = rep1.Id,
                MonthlyBaseSalary = 300m,
                EffectiveFromDate = startOfMonth,
                IsCurrent = true
            });
            db.SalesRepresentativeIncentives.Add(new SalesRepresentativeIncentive
            {
                SalesRepresentativeId = rep1.Id,
                Year = today.Year,
                Month = today.Month,
                TransactionDate = startOfMonth,
                Amount = 50m,
                Description = "Export bonus",
                Status = "Approved"
            });

            var veh = new Vehicle { PlateNumber = "EXP-100", Make = "Nissan", Model = "Pickup", ManufacturingYear = 2024 };
            db.Vehicles.Add(veh);
            await db.SaveChangesAsync();

            db.VehicleExpenses.Add(new VehicleExpense
            {
                ExpenseNumber = "VEXP-EXP1",
                VehicleId = veh.Id,
                ExpenseDate = startOfMonth,
                CategoryType = VehicleExpenseCategoryType.Fuel,
                Amount = 75m,
                OdometerReading = 5000m,
                Description = "Fuel",
                Status = DocumentStatus.Approved,
                ResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
                ResponsiblePersonId = rep1.Id
            });
            await db.SaveChangesAsync();
        }

        // 2. Filtered by WarehouseId + RepresentativeId -> screen DTO, Excel, PDF EN, PDF AR
        var qsFiltered = $"fromDate={startOfMonth:yyyy-MM-dd}&toDate={endOfMonth:yyyy-MM-dd}&representativeId={rep1.Id}&warehouseId={whCar1.Id}";
        var dtoFiltered = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>($"api/v1/reports/representative-performance?{qsFiltered}"))!;
        var row1Dto = Assert.Single(dtoFiltered.PagedRows.Items);

        var excelFilteredResp = await client.GetAsync($"api/v1/reports/representative-performance/export/excel?{qsFiltered}");
        Assert.Equal(HttpStatusCode.OK, excelFilteredResp.StatusCode);
        using (var ms = new MemoryStream(await excelFilteredResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var subtitle = ws.Cell(3, 1).GetString();
            Assert.Contains("REP-EXP1", subtitle);
            Assert.Contains("WH-EXP-CAR1", subtitle);
            Assert.Contains("مستودع سيارة أولى", subtitle);

            // Summary cards contain enhanced KPIs & values
            var allText = string.Join(" | ", ws.CellsUsed().Select(c => c.GetString()));
            Assert.Contains("Gross Profit", allText);
            Assert.Contains("Vehicle Expenses", allText);
            Assert.Contains("Salary Cost", allText);
            Assert.Contains("Incentives", allText);
            Assert.Contains("Net Contribution", allText);
            Assert.Contains("Remaining Target", allText);
            Assert.Contains("PRD-TOP", allText);
            Assert.Contains("PRD-LOW", allText);

            // Find table header row dynamically and verify exact DTO parity for Rep1 row
            var headerRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Code");
            var colIndex = Enumerable.Range(1, 30)
                .TakeWhile(i => !string.IsNullOrEmpty(headerRow.Cell(i).GetString()))
                .ToDictionary(i => headerRow.Cell(i).GetString(), i => i);
            var dataRow = ws.Row(headerRow.RowNumber() + 1);

            Assert.Equal(row1Dto.RepresentativeCode, dataRow.Cell(colIndex["Code"]).GetString());
            Assert.Equal("مستودع سيارة أولى", dataRow.Cell(colIndex["Warehouse (Ar)"]).GetString());
            Assert.Equal("Export Car Warehouse 1", dataRow.Cell(colIndex["Warehouse (En)"]).GetString());
            Assert.Equal((double)row1Dto.GrossSales, dataRow.Cell(colIndex["Gross Sales"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.ReturnsAmount, dataRow.Cell(colIndex["Returns"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.NetSales, dataRow.Cell(colIndex["Net Sales"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.CollectionsAmount, dataRow.Cell(colIndex["Collections"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.OutstandingCustomerBalance, dataRow.Cell(colIndex["Current Outstanding Balance"]).GetDouble(), 4);
            var sheetText = string.Join("\n", ws.CellsUsed().Select(c => c.GetString()));
            Assert.Contains("Current balance as of today; not limited to the selected date range.", sheetText);
            Assert.Contains("الرصيد الحالي حتى اليوم، ولا يقتصر على الفترة المحددة.", sheetText);
            Assert.Equal(row1Dto.TotalCustomersCount, (int)dataRow.Cell(colIndex["Total Customers"]).GetDouble());
            Assert.Equal((double)row1Dto.TargetAmount!.Value, dataRow.Cell(colIndex["Target"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.RemainingTargetAmount!.Value, dataRow.Cell(colIndex["Remaining Target"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.GrossProfit, dataRow.Cell(colIndex["Gross Profit"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.ApprovedVehicleExpenses, dataRow.Cell(colIndex["Vehicle Expenses"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.SalaryCost!.Value, dataRow.Cell(colIndex["Salary Cost"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.IncentivesAmount!.Value, dataRow.Cell(colIndex["Incentives"]).GetDouble(), 4);
            Assert.Equal((double)row1Dto.NetContribution!.Value, dataRow.Cell(colIndex["Net Contribution"]).GetDouble(), 4);
        }

        // Filtered PDF exports (EN & AR) render cleanly with valid PDF bytes
        var pdfEnResp = await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?{qsFiltered}&lang=en");
        Assert.Equal(HttpStatusCode.OK, pdfEnResp.StatusCode);
        var pdfEnBytes = await pdfEnResp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfEnBytes, 0, 4));

        var pdfArResp = await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?{qsFiltered}&lang=ar");
        Assert.Equal(HttpStatusCode.OK, pdfArResp.StatusCode);
        var pdfArBytes = await pdfArResp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdfArBytes, 0, 4));

        // 3. Unfiltered All export preserves Rep2 availability fallbacks (not zero!) and Unassigned row
        var qsAll = $"fromDate={startOfMonth:yyyy-MM-dd}&toDate={endOfMonth:yyyy-MM-dd}";
        var excelAllResp = await client.GetAsync($"api/v1/reports/representative-performance/export/excel?{qsAll}");
        Assert.Equal(HttpStatusCode.OK, excelAllResp.StatusCode);
        using (var ms = new MemoryStream(await excelAllResp.Content.ReadAsByteArrayAsync()))
        using (var wb = new XLWorkbook(ms))
        {
            var ws = wb.Worksheet(1);
            var subtitle = ws.Cell(3, 1).GetString();
            Assert.Contains("All Representatives", subtitle);
            Assert.Contains("All Warehouses", subtitle);

            var headerRow = ws.RowsUsed().First(r => r.Cell(1).GetString() == "Code");
            var colIndex = Enumerable.Range(1, 30)
                .TakeWhile(i => !string.IsNullOrEmpty(headerRow.Cell(i).GetString()))
                .ToDictionary(i => headerRow.Cell(i).GetString(), i => i);

            var dataRows = ws.RowsUsed()
                .Where(r => r.RowNumber() > headerRow.RowNumber())
                .ToList();

            var rep2Row = Assert.Single(dataRows, r => r.Cell(colIndex["Code"]).GetString() == "REP-EXP2");
            Assert.Equal("No Target Defined", rep2Row.Cell(colIndex["Target"]).GetString());
            Assert.Equal("No Target Defined", rep2Row.Cell(colIndex["Remaining Target"]).GetString());
            Assert.Equal("Data Unavailable", rep2Row.Cell(colIndex["Salary Cost"]).GetString());
            Assert.Equal(0d, rep2Row.Cell(colIndex["Incentives"]).GetDouble(), 4);
            Assert.Equal("Data Unavailable", rep2Row.Cell(colIndex["Net Contribution"]).GetString());

            var unassignedRow = Assert.Single(dataRows, r => r.Cell(colIndex["Representative Name (En)"]).GetString() == "Unassigned Representative");
            Assert.Equal(300d, unassignedRow.Cell(colIndex["Collections"]).GetDouble(), 4);
            Assert.Equal("No Target Defined", unassignedRow.Cell(colIndex["Target"]).GetString());
            Assert.Equal("Data Unavailable", unassignedRow.Cell(colIndex["Salary Cost"]).GetString());
            Assert.Equal("Data Unavailable", unassignedRow.Cell(colIndex["Incentives"]).GetString());
            Assert.Equal("Data Unavailable", unassignedRow.Cell(colIndex["Net Contribution"]).GetString());
        }

        // Unfiltered PDF exports (EN & AR) render cleanly with Rep1, Rep2 fallbacks, and Unassigned row
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?{qsAll}&lang=en")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/v1/reports/representative-performance/export/pdf?{qsAll}&lang=ar")).StatusCode);

        // 4. Inspect exact PDF header, localized Warehouse labels, and KPI values/fallbacks emitted to IPdfExportService
        using var verifyScope = factory.Services.CreateScope();
        var sp = verifyScope.ServiceProvider;
        var spyPdf = new CapturingPdfExportService(sp.GetRequiredService<IPdfExportService>());
        var rptSvc = new ReportService(
            sp.GetRequiredService<IApplicationDbContext>(),
            new TestExportCurrentUser(),
            sp.GetRequiredService<ISystemSettingsAccessor>(),
            sp.GetRequiredService<IExcelExportService>(),
            spyPdf,
            NullLogger<ReportService>.Instance);

        var pdfEnSvcRes = await rptSvc.ExportRepresentativePerformancePdfAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = startOfMonth,
            ToDate = endOfMonth,
            WarehouseId = whCar1.Id
        }, isRtl: false);
        Assert.True(pdfEnSvcRes.IsSuccess);
        Assert.Contains("Export Car Warehouse 1", spyPdf.LastSubtitle);
        Assert.Contains("Warehouse", spyPdf.LastColumnHeaders);
        Assert.Contains("Gross Profit", spyPdf.LastColumnHeaders);
        Assert.Contains("Salary", spyPdf.LastColumnHeaders);
        Assert.Contains("Net Contrib.", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("Export Car Warehouse 1") && r.Contains("75.00"));

        var pdfArAllRes = await rptSvc.ExportRepresentativePerformancePdfAsync(new RepresentativePerformanceFilterRequest
        {
            FromDate = startOfMonth,
            ToDate = endOfMonth
        }, isRtl: true);
        Assert.True(pdfArAllRes.IsSuccess);
        Assert.Contains("جميع المستودعات", spyPdf.LastSubtitle);
        Assert.Contains("المستودع", spyPdf.LastColumnHeaders);
        Assert.Contains("صافي المساهمة", spyPdf.LastColumnHeaders);
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("مستودع سيارة أولى"));
        Assert.Contains(spyPdf.LastRenderedRows, r => r.Contains("لم يُحدد تارجت") && r.Contains("البيانات غير متاحة"));
    }

    private sealed class TestExportCurrentUser : ICurrentUserService
    {
        public int? UserId => 1;
        public string? Username => "export_verifier";
        public string? Role => "Admin";
        public string? CorrelationId => "test";
        public bool IsAuthenticated => true;
        public bool IsAdmin => true;
        public bool CanAccessAllWarehouses => true;
        public IReadOnlyCollection<int> AllowedWarehouseIds => [];
        public bool HasPermission(string permissionCode) => true;
        public bool CanAccessWarehouse(int warehouseId) => true;
    }

    private sealed class CapturingPdfExportService(IPdfExportService inner) : IPdfExportService
    {
        public string LastSubtitle { get; private set; } = string.Empty;
        public List<string> LastColumnHeaders { get; private set; } = [];
        public List<List<string>> LastRenderedRows { get; private set; } = [];

        public ExportFileResponse ExportTable<T>(string title, string fileNamePrefix, bool isRtl, IReadOnlyList<T> rows, IReadOnlyList<ExportColumn<T>> columns) =>
            inner.ExportTable(title, fileNamePrefix, isRtl, rows, columns);

        public ExportFileResponse ExportReport<T>(ReportExportHeader header, string fileNamePrefix, bool isRtl, IReadOnlyList<T> rows, IReadOnlyList<ExportColumn<T>> columns)
        {
            LastSubtitle = header.Subtitle ?? string.Empty;
            LastColumnHeaders = columns.Select(c => c.Header).ToList();
            LastRenderedRows = rows.Select(row => columns.Select(c => c.ValueSelector(row)?.ToString() ?? "-").ToList()).ToList();
            return inner.ExportReport(header, fileNamePrefix, isRtl, rows, columns);
        }

        public ExportFileResponse ExportDashboardPdf(ReportExportHeader header, SalesSystem.Contracts.Analytics.DashboardAnalyticsDto analytics, bool isRtl) =>
            inner.ExportDashboardPdf(header, analytics, isRtl);

        public ExportFileResponse ExportDocumentPdf(DocumentPdfModel model, bool isRtl) =>
            inner.ExportDocumentPdf(model, isRtl);

        public ExportFileResponse ExportCustomerFlatStatementPdf(CustomerFlatStatementPdfModel model, bool isRtl) =>
            inner.ExportCustomerFlatStatementPdf(model, isRtl);

        public ExportFileResponse ExportSupplierFlatStatementPdf(SupplierFlatStatementPdfModel model, bool isRtl) =>
            inner.ExportSupplierFlatStatementPdf(model, isRtl);
    }

    [Fact]
    public async Task Defect10_RepresentativePerformance_NewCustomerWithin90DaysGracePeriod_CountsAsActive()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var country = await (await client.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر", "Egypt", true)))
            .Content.ReadFromJsonAsync<CountryDto>();
        var city = await (await client.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country!.Id, "القاهرة", "Cairo", true)))
            .Content.ReadFromJsonAsync<CityDto>();
        var area = await (await client.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city!.Id, "المعادي", "Maadi", true)))
            .Content.ReadFromJsonAsync<AreaDto>();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-GRACE", "مندوب سماح", "Grace Rep", "0109991111", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        // Fresh customer created today with 0 qualifying transactions (< 90 days grace period -> Active)
        var cNew = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-GRC-NEW", "عميل جديد", "New Grace Cust", "0119991111", null, area!.Id, "Maadi", 50000m, false, rep!.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        // Old customer created 100 days ago with 0 qualifying transactions (>= 90 days -> Inactive)
        var cOld = await (await client.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest(
            "CUS-GRC-OLD", "عميل قديم", "Old Zero-Txn Cust", "0119991112", null, area.Id, "Maadi", 50000m, false, rep.Id, true)))
            .Content.ReadFromJsonAsync<CustomerDto>();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var oldCust = await db.Customers.FirstAsync(c => c.Id == cOld!.Id);
            oldCust.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-100);
            await db.SaveChangesAsync();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var repResp = await client.GetAsync(
            $"api/v1/reports/representative-performance?representativeId={rep.Id}&fromDate={today.Year}-01-01&toDate={today.Year}-12-31");
        repResp.EnsureSuccessStatusCode();
        var repReport = (await repResp.Content.ReadFromJsonAsync<RepresentativePerformanceReportDto>())!;

        var row = Assert.Single(repReport.PagedRows.Items);
        Assert.Equal(2, row.TotalCustomersCount);
        Assert.Equal(1, row.ActiveCustomersCount);   // cNew in 90d grace period
        Assert.Equal(1, row.InactiveCustomersCount); // cOld outside grace period
        Assert.Equal(row.TotalCustomersCount, row.ActiveCustomersCount + row.InactiveCustomersCount);

        // Consistency check with Inactive Customers (90 days): cNew excluded, cOld included
        var inactResp = await client.GetAsync($"api/v1/reports/inactive-customers?representativeId={rep.Id}&inactivityDays=90&pageSize=100");
        inactResp.EnsureSuccessStatusCode();
        var inactReport = (await inactResp.Content.ReadFromJsonAsync<InactiveCustomersReportDto>())!;
        Assert.DoesNotContain(inactReport.PagedRows.Items, r => r.CustomerId == cNew!.Id);
        Assert.Contains(inactReport.PagedRows.Items, r => r.CustomerId == cOld!.Id);
    }

    [Fact]
    public async Task Defect10_SalesTarget_UniqueIndexPreventsDuplicateCurrentTargetsPerYear_AndQueriesTargetByYear()
    {
        var client = await factory.CreateAuthenticatedClientAsync();

        var rep = await (await client.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest(
            "REP-IDX", "مندوب فهرس", "Index Rep", "0109992222", null, true)))
            .Content.ReadFromJsonAsync<SalesRepresentativeDto>();

        var targetYear2026Resp = await client.PostAsJsonAsync("api/v1/sales-targets", new SetSalesRepresentativeTargetRequest(
            rep!.Id, 2026,
            1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m, 1000m));
        targetYear2026Resp.EnsureSuccessStatusCode();

        // Different financial year for same rep MUST succeed with IsCurrent = true
        var targetYear2027Resp = await client.PostAsJsonAsync("api/v1/sales-targets", new SetSalesRepresentativeTargetRequest(
            rep.Id, 2027,
            3000m, 3000m, 3000m, 3000m, 3000m, 3000m, 3000m, 3000m, 3000m, 3000m, 3000m, 3000m));
        targetYear2027Resp.EnsureSuccessStatusCode();

        // Filtered unique index (SalesRepresentativeId, FinancialYear WHERE IsCurrent = 1) MUST reject duplicate current row
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SalesRepresentativeTargets.Add(new SalesRepresentativeTarget
            {
                SalesRepresentativeId = rep.Id,
                FinancialYear = 2026,
                Version = 99,
                IsCurrent = true,
                Month1Amount = 500m,
                AnnualTargetAmount = 500m
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Report query for 2026 returns 2026 target (12,000), while 2027 returns 2027 target (36,000)
        var r2026 = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?representativeId={rep.Id}&fromDate=2026-01-01&toDate=2026-12-31"))!;
        var r2027 = (await client.GetFromJsonAsync<RepresentativePerformanceReportDto>(
            $"api/v1/reports/representative-performance?representativeId={rep.Id}&fromDate=2027-01-01&toDate=2027-12-31"))!;

        Assert.Equal(12000m, r2026.PagedRows.Items[0].TargetAmount);
        Assert.Equal(36000m, r2027.PagedRows.Items[0].TargetAmount);
    }

    [Fact]
    public async Task Defect10_RepresentativePerformance_OmittedDatesUseCustomFinancialYear_AndAllowsOutOfRangeDates()
    {
        var admin = await factory.CreateAuthenticatedClientAsync();

        // Configure Custom Financial Year: 2026-07-01 .. 2027-06-30
        var settings = (await admin.GetFromJsonAsync<SalesSystem.Contracts.Settings.SystemSettingsDto>("api/v1/settings"))!;
        var updateReq = new SalesSystem.Contracts.Settings.UpdateSystemSettingsRequest(
            settings.CompanyNameAr, settings.CompanyNameEn, null, null, false,
            settings.CompanyAddressAr, settings.CompanyAddressEn, settings.PrimaryPhone, settings.SecondaryPhone,
            settings.Email, settings.Website, settings.TaxRegistrationNumber,
            settings.CurrencyCode, settings.CurrencyNameAr, settings.CurrencyNameEn, settings.CurrencySymbol,
            settings.CurrencyDecimalPlaces, settings.CurrencySymbolPosition,
            FinancialYearMode.Custom, new DateOnly(2026, 7, 1), new DateOnly(2027, 6, 30),
            settings.IsTaxEnabled, settings.DefaultTaxRate, settings.PricesIncludeTax,
            settings.DefaultLanguage, settings.DateFormat, settings.NumberFormatMode, settings.DocumentOutputLanguage,
            settings.DefaultPageSize, settings.CompactTables, settings.ShowDashboardSummary,
            settings.SalesInvoicePrefix, settings.PurchaseInvoicePrefix, settings.SalesReturnPrefix,
            settings.PurchaseReturnPrefix, settings.InventoryTransferPrefix, settings.ReceiptPrefix,
            settings.PaymentPrefix, settings.DocumentSequenceDigits, settings.IncludeYearInDocumentNumber,
            settings.ShowCompanyLogoOnInvoices, settings.ShowCompanyAddressOnInvoices,
            settings.ShowCompanyPhoneOnInvoices, settings.ShowTaxNumberOnInvoices,
            settings.ShowBatchAndExpiryOnInvoices, settings.InvoicePaperSize,
            settings.InvoiceHeaderTextAr, settings.InvoiceHeaderTextEn,
            settings.InvoiceFooterTextAr, settings.InvoiceFooterTextEn,
            settings.AllowNegativeStock, settings.EnableMinimumStockAlerts, settings.DefaultMinimumStockThreshold,
            settings.EnableExpiryNotifications, settings.ExpiryWarningDays, settings.ExpiryPolicy,
            settings.NotifyLowStock, settings.NotifyNearExpiry, settings.NotifyOverdueCustomerBalance,
            settings.NotifyOverdueSupplierPayable, settings.NotifyPendingApprovals,
            settings.NearExpiryReminderDays, settings.OverdueBalanceReminderDays, settings.NotificationRefreshMinutes,
            settings.RowVersion);
        (await admin.PutAsJsonAsync("api/v1/settings", updateReq)).EnsureSuccessStatusCode();

        // Seed stock + 3 sales: 2025-03-10 (100 EGP), 2026-02-15 (200 EGP - inside Calendar 2026, OUTSIDE Custom 2026-07..2027-06), 2027-02-15 (300 EGP - INSIDE Custom FY)
        var country = (await (await admin.PostAsJsonAsync("api/v1/countries", new CreateCountryRequest("مصر-سنة", "Egypt FY", true))).Content.ReadFromJsonAsync<CountryDto>())!;
        var city = (await (await admin.PostAsJsonAsync("api/v1/cities", new CreateCityRequest(country.Id, "القاهرة-سنة", "Cairo FY", true))).Content.ReadFromJsonAsync<CityDto>())!;
        var area = (await (await admin.PostAsJsonAsync("api/v1/areas", new CreateAreaRequest(city.Id, "المعادي-سنة", "Maadi FY", true))).Content.ReadFromJsonAsync<AreaDto>())!;
        var rep = (await (await admin.PostAsJsonAsync("api/v1/sales-representatives", new CreateSalesRepresentativeRequest("REP-FY", "مندوب سنة", "FY Rep", "0108881111", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var cust = (await (await admin.PostAsJsonAsync("api/v1/customers", new CreateCustomerRequest("CUS-FY", "عميل سنة", "FY Cust", "0118881111", null, area.Id, "Maadi", 100000m, false, rep.Id, true))).Content.ReadFromJsonAsync<CustomerDto>())!;
        var sup = (await (await admin.PostAsJsonAsync("api/v1/suppliers", new CreateSupplierRequest("SUP-FY", "مورد سنة", "FY Sup", "0128881111", null, area.Id, "Maadi", true))).Content.ReadFromJsonAsync<SupplierDto>())!;
        var cat = (await (await admin.PostAsJsonAsync("api/v1/categories", new CreateProductCategoryRequest("فئة سنة", "FY Cat", true))).Content.ReadFromJsonAsync<ProductCategoryDto>())!;
        var unit = (await (await admin.PostAsJsonAsync("api/v1/units", new CreateUnitRequest("قطعة سنة", "FY Unit", true))).Content.ReadFromJsonAsync<UnitDto>())!;
        var prod = (await (await admin.PostAsJsonAsync("api/v1/products", new CreateProductRequest("PRD-FY", "صنف سنة", "FY Prod", null, cat.Id, unit.Id, 100m, true, []))).Content.ReadFromJsonAsync<ProductDetailDto>())!;
        var wh = (await (await admin.PostAsJsonAsync("api/v1/warehouses", new CreateWarehouseRequest("WH-FY", "مخزن سنة", "FY WH", WarehouseType.Main, null, true))).Content.ReadFromJsonAsync<WarehouseDto>())!;

        var pur = (await (await admin.PostAsJsonAsync("api/v1/purchasing/invoices", new CreatePurchaseInvoiceRequest(
            sup.Id, null, new DateOnly(2025, 1, 5), wh.Id, 0m, 0m, PurchasePaymentType.Credit, 0m,
            null, null, null, null, null,
            [new PurchaseInvoiceLineRequest(prod.Id, null, unit.Id, 50m, 40m, 0m, null)], []))).Content.ReadFromJsonAsync<PurchaseInvoiceDetailDto>())!;
        (await admin.PostAsJsonAsync($"api/v1/purchasing/invoices/{pur.Id}/approve", new ApproveDocumentRequest(pur.RowVersion))).EnsureSuccessStatusCode();

        foreach (var (d, qty) in new[] { (new DateOnly(2025, 3, 10), 1m), (new DateOnly(2026, 2, 15), 2m), (new DateOnly(2027, 2, 15), 3m) })
        {
            var inv = (await (await admin.PostAsJsonAsync("api/v1/sales/invoices", new CreateSalesInvoiceRequest(
                cust.Id, rep.Id, wh.Id, null, d, DiscountType.Percentage, 0m, null, SalesPaymentType.Credit, 0m,
                null, null, null, null, null,
                [new SalesInvoiceLineRequest(prod.Id, null, unit.Id, qty, 100m, DiscountType.Percentage, 0m, null)], []))).Content.ReadFromJsonAsync<SalesInvoiceDetailDto>())!;
            (await admin.PostAsJsonAsync($"api/v1/sales/invoices/{inv.Id}/approve", new ApproveDocumentRequest(inv.RowVersion))).EnsureSuccessStatusCode();
        }

        // Omitting fromDate/toDate resolves to Custom FY (2026-07-01 .. 2027-06-30) -> returns ONLY the 2027-02-15 invoice (300 EGP)
        var omittedResp = await admin.GetAsync($"api/v1/reports/representative-performance?representativeId={rep.Id}");
        omittedResp.EnsureSuccessStatusCode();
        var omittedReport = (await omittedResp.Content.ReadFromJsonAsync<RepresentativePerformanceReportDto>())!;
        var omittedRow = Assert.Single(omittedReport.PagedRows.Items);
        Assert.Equal(300m, omittedRow.GrossSales);

        // Explicit dates OUTSIDE configured Financial Year (2025-01-01 .. 2025-06-15) are unrestricted -> returns 2025-03-10 invoice (100 EGP)
        var customOutResp = await admin.GetAsync($"api/v1/reports/representative-performance?representativeId={rep.Id}&fromDate=2025-01-01&toDate=2025-06-15");
        customOutResp.EnsureSuccessStatusCode();
        var customOutReport = (await customOutResp.Content.ReadFromJsonAsync<RepresentativePerformanceReportDto>())!;
        var outRow = Assert.Single(customOutReport.PagedRows.Items);
        Assert.Equal(100m, outRow.GrossSales);
    }
}
