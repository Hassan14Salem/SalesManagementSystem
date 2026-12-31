using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Modules.Vehicles;
using SalesSystem.Contracts.Analytics;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Expenses;
using SalesSystem.Contracts.Financial;
using SalesSystem.Contracts.Inventory;
using SalesSystem.Contracts.MasterData;
using SalesSystem.Contracts.Reports;
using SalesSystem.Contracts.Settings;
using SalesSystem.Contracts.SystemOperations;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Domain.Entities.Vehicles;
using SalesSystem.Infrastructure.Persistence;
using Xunit;

namespace SalesSystem.IntegrationTests;

public sealed class VehicleCustodyIntegrationTests(SalesWebApplicationFactory factory)
    : IClassFixture<SalesWebApplicationFactory>, IAsyncLifetime
{
    public Task InitializeAsync() => factory.ResetDatabaseAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task FundTreasuryAsync(HttpClient client, decimal amount, DateOnly date)
    {
        var resp = await client.PostAsJsonAsync("api/v1/financial/vouchers", new CreateFinancialVoucherRequest(
            FinancialVoucherType.TreasuryOpeningBalance, null, date, amount, PaymentMethod.Cash,
            PaymentAccountType.MainCashTreasury, null, null, null, null, null,
            null, null, null, null, "Treasury Seed", null));
        resp.EnsureSuccessStatusCode();
        var v = (await resp.Content.ReadFromJsonAsync<FinancialVoucherDto>())!;
        (await client.PostAsJsonAsync($"api/v1/financial/vouchers/{v.Id}/approve", new ApproveDocumentRequest(v.RowVersion)))
            .EnsureSuccessStatusCode();
    }

    private static async Task<(VehicleDto Vehicle, SalesRepresentativeDto Rep)> CreateAssignedVehicleAsync(
        HttpClient client, string plate, string repCode, DateOnly assignDate, int? existingRepId = null)
    {
        SalesRepresentativeDto rep;
        if (existingRepId.HasValue)
        {
            rep = (await client.GetFromJsonAsync<SalesRepresentativeDto>($"api/v1/sales-representatives/{existingRepId.Value}"))!;
        }
        else
        {
            var repResp = await client.PostAsJsonAsync("api/v1/sales-representatives",
                new CreateSalesRepresentativeRequest(repCode, $"مندوب {repCode}", $"Rep {repCode}", "0100001111", null, true));
            repResp.EnsureSuccessStatusCode();
            rep = (await repResp.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        }

        var vehResp = await client.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            plate, "Toyota", "Hilux", 2024, assignDate, 500_000m, null, null, 10_000m, 1_000m));
        vehResp.EnsureSuccessStatusCode();
        var veh = (await vehResp.Content.ReadFromJsonAsync<VehicleDto>())!;

        var assignResp = await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh.Id, ResponsiblePersonType.SalesRepresentative, rep.Id, assignDate, 10_000m, "Good"));
        assignResp.EnsureSuccessStatusCode();

        return (veh, rep);
    }

    private static async Task<VehicleExpenseDto> CreateVehicleExpenseAsync(
        HttpClient client, int vehicleId, DateOnly expenseDate, decimal amount, bool approve = true, string desc = "Fuel", int? vehicleAssignmentId = null)
    {
        var createResp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            vehicleId, expenseDate, VehicleExpenseCategoryType.Fuel, amount, 10_100m, 20m, null, "Station", "REC-1", desc, null, vehicleAssignmentId));
        createResp.EnsureSuccessStatusCode();
        var exp = (await createResp.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        if (approve)
        {
            var appResp = await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{exp.Id}/approve", new ApproveDocumentRequest(exp.RowVersion));
            appResp.EnsureSuccessStatusCode();
            exp = (await appResp.Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        }
        return exp;
    }

    [Fact]
    public async Task Scenarios1And2_SurplusReturnAndCarryForward_And_ExcessSupplement_ReconcileTreasuryCorrectly()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 50_000m, today);

        var (veh1, _) = await CreateAssignedVehicleAsync(client, "CUS-101", "REP-V1", today);
        var (veh2, _) = await CreateAssignedVehicleAsync(client, "CUS-102", "REP-V2", today);

        // 1. 1,000 EGP custody with 750 EGP approved expenses -> 250 remaining -> ReturnToTreasury
        var d1Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh1.Id, today, 1_000m, "Initial advance"));
        d1Resp.EnsureSuccessStatusCode();
        var c1 = (await d1Resp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.NotEqual(default, c1.DisbursedAtUtc);

        await CreateVehicleExpenseAsync(client, veh1.Id, today, 750m, approve: true, "Fuel 750");

        // Live stats while Active + Fleet KPI net remaining check
        var liveC1 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        Assert.Equal(750m, liveC1.LiveApprovedExpenses);
        Assert.Equal(250m, liveC1.LiveRemainingBalance);

        var s1Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.ReturnToTreasury, "Returned surplus", liveC1.RowVersion));
        s1Resp.EnsureSuccessStatusCode();
        var settled1 = (await s1Resp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(WeeklyCustodyStatus.Settled, settled1.Status);
        Assert.Equal(750m, settled1.TotalApprovedExpenses);
        Assert.Equal(250m, settled1.BalanceDifference);
        Assert.Equal(250m, settled1.ReturnedAmount);
        Assert.Equal(0m, settled1.CarriedForwardToNextWeekAmount);
        Assert.NotNull(settled1.SettledAtUtc);

        // 2. 1,000 EGP custody with 1,200 EGP approved expenses -> 200 EGP supplement
        var d2Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh2.Id, today, 1_000m, "Second vehicle advance"));
        d2Resp.EnsureSuccessStatusCode();
        var c2 = (await d2Resp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        await CreateVehicleExpenseAsync(client, veh2.Id, today, 1_200m, approve: true, "Repair 1200");

        var s2Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c2.Id, CustodySettlementAction.CustodySupplement, "Excess paid", c2.RowVersion));
        s2Resp.EnsureSuccessStatusCode();
        var settled2 = (await s2Resp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(1_200m, settled2.TotalApprovedExpenses);
        Assert.Equal(-200m, settled2.BalanceDifference);
        Assert.Equal(200m, settled2.CustodySupplementAmount);

        // Treasury reconciliation: 50,000 - 1,000 + 250 - 1,000 - 200 = 48,050
        var finSummary = (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(48_050m, finSummary.MainCashTreasury.CurrentBalance);
    }

    [Fact]
    public async Task Scenario3_CustodyOpenLongerThanSevenDays_IncludesAllEligibleExpensesAfterDay7()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 20_000m, today);

        var (veh, _) = await CreateAssignedVehicleAsync(client, "DAYS-15", "REP-LONG", today.AddDays(-20));
        var dResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today.AddDays(-15), 1_000m));
        dResp.EnsureSuccessStatusCode();
        var custody = (await dResp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        // Simulate real disbursement timestamp 15 days ago (> 7 days open without forced closure)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.VehicleWeeklyCustodies.FirstAsync(c => c.Id == custody.Id);
            entity.DisbursedAtUtc = DateTimeOffset.UtcNow.AddDays(-15);
            await db.SaveChangesAsync();
        }
        custody = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{custody.Id}"))!;

        // Expenses on day +2, +9 (past old 7-day boundary), and +14 -> ALL must be included!
        await CreateVehicleExpenseAsync(client, veh.Id, today.AddDays(-13), 200m, approve: true, "Day 2");
        await CreateVehicleExpenseAsync(client, veh.Id, today.AddDays(-6), 300m, approve: true, "Day 9");
        await CreateVehicleExpenseAsync(client, veh.Id, today.AddDays(-1), 250m, approve: true, "Day 14");

        var kpis = (await client.GetFromJsonAsync<VehicleSummaryKpiDto>("api/v1/vehicle-reports/summary"))!;
        Assert.Equal(250m, kpis.TotalWeeklyCustodyActive); // 1000 - (200+300+250) = 250 net remaining

        var settleResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(custody.Id, CustodySettlementAction.CarryForward, "Open 15 days settled", custody.RowVersion));
        settleResp.EnsureSuccessStatusCode();
        var settled = (await settleResp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(750m, settled.TotalApprovedExpenses);
        Assert.Equal(250m, settled.CarriedForwardToNextWeekAmount);
    }

    [Fact]
    public async Task Scenario4_PreventsConcurrentActiveCustodies_SameVehicle_SamePersonAcrossVehicles_AndRaceCondition()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 30_000m, today);

        var (veh1, rep) = await CreateAssignedVehicleAsync(client, "CONC-1", "REP-SHARED", today);
        var (veh2, _) = await CreateAssignedVehicleAsync(client, "CONC-2", "REP-SHARED", today, existingRepId: rep.Id);

        // Concurrent burst on same vehicle -> strictly ONE succeeds
        var burstTasks = Enumerable.Range(0, 4)
            .Select(i => client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
                new DisburseWeeklyCustodyRequest(veh1.Id, today.AddDays(i), 500m)))
            .ToArray();
        var burstResponses = await Task.WhenAll(burstTasks);
        Assert.Equal(1, burstResponses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(3, burstResponses.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        // Second custody for same vehicle on another date -> 409 Conflict
        var dupVehResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh1.Id, today.AddDays(10), 500m));
        Assert.Equal(HttpStatusCode.Conflict, dupVehResp.StatusCode);

        // Second custody for same responsible person on Vehicle 2 -> 409 Conflict
        var dupPersonResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh2.Id, today, 500m));
        Assert.Equal(HttpStatusCode.Conflict, dupPersonResp.StatusCode);
    }

    [Fact]
    public async Task Scenario5To7And19_ExcludesDraftCancelledPreDisbursementAndOtherPerson_AndZeroExpensesLeavesFullAmount()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 30_000m, today);

        var (veh, rep1) = await CreateAssignedVehicleAsync(client, "ATTR-1", "REP-A1", today.AddDays(-5));
        var rep2Resp = await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-A2", "مندوب آخر", "Rep A2", "0100002222", null, true));
        rep2Resp.EnsureSuccessStatusCode();
        var rep2 = (await rep2Resp.Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        // 1. Pre-disbursement standalone approved expense (#19) and same-day pre-disbursement expense (#10)
        var standaloneOld = await CreateVehicleExpenseAsync(client, veh.Id, today.AddDays(-3), 400m, approve: true, "Historical standalone");
        var preDisburseSameDay = await CreateVehicleExpenseAsync(client, veh.Id, today, 150m, approve: true, "Created before disbursement");
        await Task.Delay(50);

        // Disburse 1,000 EGP custody for rep1 now
        var dResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today, 1_000m));
        dResp.EnsureSuccessStatusCode();
        var custody = (await dResp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        // 2. Post-disbursement Draft & Cancelled expenses (#8)
        await CreateVehicleExpenseAsync(client, veh.Id, today, 300m, approve: false, "Draft excluded");
        var toCancel = await CreateVehicleExpenseAsync(client, veh.Id, today, 250m, approve: true, "Cancelled excluded");
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{toCancel.Id}/cancel",
            new CancelDocumentRequest(toCancel.RowVersion, "Mistake"))).EnsureSuccessStatusCode();

        // 3. Expense belonging to a DIFFERENT responsible person on the same vehicle (#11)
        var otherPersonExp = await CreateVehicleExpenseAsync(client, veh.Id, today, 500m, approve: true, "Belongs to Rep2");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.VehicleExpenses.FirstAsync(e => e.Id == otherPersonExp.Id);
            entity.ResponsiblePersonId = rep2.Id;
            await db.SaveChangesAsync();
        }

        // 4. Backdated receipt entered after disbursement with ExpenseDate < disbursed date
        await CreateVehicleExpenseAsync(client, veh.Id, today.AddDays(-2), 120m, approve: true, "Backdated prior to disbursement");

        // Zero eligible approved expenses -> full 1,000 EGP remains due (#9)
        var preview = (await client.GetFromJsonAsync<WeeklyCustodyPreviewDto>($"api/v1/vehicle-custodies/{custody.Id}/preview"))!;
        Assert.Equal(0m, preview.TotalApprovedExpenses);
        Assert.Equal(1_000m, preview.BalanceDifference);

        var settleResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(custody.Id, CustodySettlementAction.ReturnToTreasury, "Zero expenses", custody.RowVersion));
        settleResp.EnsureSuccessStatusCode();
        var settled = (await settleResp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(0m, settled.TotalApprovedExpenses);
        Assert.Equal(1_000m, settled.ReturnedAmount);

        // Standalone expenses (#19) were never attached to this custody
        var oldExpAfter = (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{standaloneOld.Id}"))!;
        var preSameDayAfter = (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{preDisburseSameDay.Id}"))!;
        Assert.Null(oldExpAfter.WeeklyCustodyId);
        Assert.Null(preSameDayAfter.WeeklyCustodyId);
    }

    [Fact]
    public async Task Scenario6_VehicleReassignmentAndTermination_BlockedWhileCustodyActive_AllowedAfterSettlement()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 20_000m, today);

        var (veh, _) = await CreateAssignedVehicleAsync(client, "LOCK-1", "REP-L1", today);
        var rep2 = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-L2", "مندوب بديل", "Rep L2", "0100003333", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var c1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today, 1_000m))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        var vehDetail = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{veh.Id}"))!;

        // Direct assignment and EndAssignment MUST both be rejected while custody is Active (#12)
        var reassignBlocked = await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh.Id, ResponsiblePersonType.SalesRepresentative, rep2.Id, today, 10_200m, "Blocked"));
        Assert.Equal(HttpStatusCode.Conflict, reassignBlocked.StatusCode);

        var endBlocked = await client.PostAsJsonAsync("api/v1/vehicles/assignments/end", new EndVehicleAssignmentRequest(
            vehDetail.CurrentAssignmentId!.Value, today, 10_200m, "Blocked end"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, endBlocked.StatusCode);

        // Settle custody -> reassignment now succeeds
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.ReturnToTreasury, "Settled", c1.RowVersion))).EnsureSuccessStatusCode();

        var reassignOk = await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh.Id, ResponsiblePersonType.SalesRepresentative, rep2.Id, today, 10_200m, "Allowed after settle"));
        Assert.Equal(HttpStatusCode.OK, reassignOk.StatusCode);
    }

    [Fact]
    public async Task Scenario7And8_CarryForwardConsumedOnce_ZeroCashCustodySupported_AndRollbackOnInsufficientTreasury()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 2_000m, today);

        var (veh, _) = await CreateAssignedVehicleAsync(client, "CARRY-1", "REP-CF1", today);

        // 1. Insufficient treasury disbursement fails and leaves ZERO orphan custodies (#15)
        var overResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today, 9_999m, "Should rollback"));
        Assert.Equal(HttpStatusCode.BadRequest, overResp.StatusCode);

        var afterFail = (await client.GetFromJsonAsync<PagedResult<VehicleWeeklyCustodyDto>>($"api/v1/vehicle-custodies?vehicleId={veh.Id}"))!;
        Assert.Empty(afterFail.Items);
        var summaryAfterFail = (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(2_000m, summaryAfterFail.MainCashTreasury.CurrentBalance);

        // 2. Disburse 1,000 -> approve 750 -> settle with CarryForward = 250
        var c1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today, 1_000m))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        await CreateVehicleExpenseAsync(client, veh.Id, today, 750m, approve: true, "First cycle 750");
        var settled1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.CarryForward, "Carry 250", c1.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        // 3. Open new custody funded 100% by carry-forward (DisbursedAmount = 0) (#14)
        var c2Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today, 0m, "Zero cash carry-forward cycle"));
        c2Resp.EnsureSuccessStatusCode();
        var c2 = (await c2Resp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(0m, c2.DisbursedAmount);
        Assert.Equal(250m, c2.CarriedForwardFromPreviousWeek);
        Assert.Equal(250m, c2.TotalAvailableFunds);
        Assert.Equal(c1.Id, c2.CarriedForwardFromCustodyId);
        Assert.Null(c2.DisbursementTransactionId);

        // Source c1 is now locked as consumed by c2
        var refreshedC1 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        Assert.Equal(c2.Id, refreshedC1.ConsumedByCustodyId);

        // DB unique index prevents duplicate carry-forward consumption (#13)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.VehicleWeeklyCustodies.Add(new VehicleWeeklyCustody
            {
                VehicleId = veh.Id,
                ResponsiblePersonType = c2.ResponsiblePersonType,
                ResponsiblePersonId = c2.ResponsiblePersonId,
                WeekStartDate = today,
                WeekEndDate = today,
                CarriedForwardFromPreviousWeek = 250m,
                CarriedForwardFromCustodyId = c1.Id,
                DisbursedAmount = 100m,
                TotalAvailableFunds = 350m,
                Status = WeeklyCustodyStatus.Settled,
                DisbursedAtUtc = DateTimeOffset.UtcNow,
                DisbursedBy = "test"
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        // Cannot cancel c1 settlement while c2 consumes it; settle c2 -> open c3 with 1000 -> c3 gets 0 carry-forward!
        var cancelC1Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/cancel-settlement",
            new CancelWeeklyCustodySettlementRequest(c1.Id, "Blocked", refreshedC1.RowVersion));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cancelC1Resp.StatusCode);

        await CreateVehicleExpenseAsync(client, veh.Id, today, 250m, approve: true, "Exhausts carry-forward");
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c2.Id, CustodySettlementAction.Balanced, "Exhausted", c2.RowVersion))).EnsureSuccessStatusCode();

        var c3 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today, 1_000m, "Fresh cycle after balanced")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(0m, c3.CarriedForwardFromPreviousWeek); // Never re-consumes c1!
        Assert.Null(c3.CarriedForwardFromCustodyId);
        Assert.Equal(1_000m, c3.TotalAvailableFunds);

        // Treasury spent: 1,000 (c1) + 0 (c2) + 1,000 (c3) -> remaining = 0
        var finSummary = (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(0m, finSummary.MainCashTreasury.CurrentBalance);
    }

    [Fact]
    public async Task Scenario9_SettlementDateReversalClosingWarnings_And_PnLExcludesCustodyDoubleCounting()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 20_000m, today);

        var (veh, _) = await CreateAssignedVehicleAsync(client, "RECON-1", "REP-RC1", today.AddDays(-12));

        // Backdate custody WeekStartDate 10 days ago to prove settlement uses ACTUAL today date (#16), not +6 days
        var c1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today.AddDays(-10), 1_000m))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entity = await db.VehicleWeeklyCustodies.FirstAsync(c => c.Id == c1.Id);
            entity.DisbursedAtUtc = DateTimeOffset.UtcNow.AddDays(-10);
            await db.SaveChangesAsync();
        }
        c1 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;

        await CreateVehicleExpenseAsync(client, veh.Id, today, 600m, approve: true, "Approved 600");
        await CreateVehicleExpenseAsync(client, veh.Id, today, 150m, approve: false, "Draft 150");

        // Pre-close validation emits non-blocking warnings for Active custody and Draft vehicle expense
        var activePeriod = (await client.GetFromJsonAsync<FinancialPeriodDto>("api/v1/system-operations/periods/active"))!;
        var preClose = (await client.GetFromJsonAsync<PreCloseValidationResultDto>(
            $"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check"))!;
        Assert.True(preClose.IsEligibleToClose); // Non-blocking!
        Assert.NotNull(preClose.Warnings);
        var custodyWarning = Assert.Single(preClose.Warnings!, w => w.WarningType == "ActiveVehicleCustody");
        Assert.Equal(400m, custodyWarning.Amount); // Net remaining balance (1,000 - 600), not gross 1,000
        Assert.Contains(preClose.Warnings!, w => w.WarningType == "DraftVehicleExpense");

        // Settle custody with ReturnToTreasury (400 EGP) -> TransactionDate MUST be actual today (#16)
        var settleResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.ReturnToTreasury, "Settled today", c1.RowVersion));
        settleResp.EnsureSuccessStatusCode();
        var settled = (await settleResp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(today, settled.WeekEndDate);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var retTx = await db.FinancialTransactions.FirstAsync(t => t.Id == settled.ReturnTransactionId!.Value);
            Assert.Equal(today, retTx.TransactionDate);
            Assert.Equal(400m, retTx.Amount);
        }

        // Cancel settlement -> reverses CustodyReturn cleanly and restores custody to Active (#17)
        var cancelledSettlement = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/cancel-settlement",
            new CancelWeeklyCustodySettlementRequest(c1.Id, "Audit adjustment", settled.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(WeeklyCustodyStatus.Active, cancelledSettlement.Status);
        Assert.Null(cancelledSettlement.SettledAtUtc);
        var finAfterCancel = (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(19_000m, finAfterCancel.MainCashTreasury.CurrentBalance); // 20,000 - 1,000 (return reversed)

        // Re-settling after cancel succeeds cleanly!
        var resettled = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.ReturnToTreasury, "Re-settled", cancelledSettlement.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(WeeklyCustodyStatus.Settled, resettled.Status);
        var finAfterReSettle = (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!;
        Assert.Equal(19_400m, finAfterReSettle.MainCashTreasury.CurrentBalance);

        // P&L / Expenses Report verify approved VehicleExpenses counted ONCE (600m), custody cash flows NEVER counted (#18)
        var dash = (await client.GetFromJsonAsync<DashboardAnalyticsDto>("api/v1/analytics/dashboard"))!;
        Assert.Equal(600m, dash.Kpis.OperatingExpenses);

        var expReport = (await client.GetFromJsonAsync<ExpensesReportResponseDto>(
            $"api/v1/reports/expenses?fromDate={today.Year}-01-01&toDate={today.Year}-12-31"))!;
        Assert.Equal(600m, expReport.Summary.TotalOperatingExpenses);
        Assert.Equal(1, expReport.Summary.TotalCount);
    }

    [Fact]
    public async Task Phase4_M1_ExpenseEligibility_ExcludesPreDisbursementExpenseDateEvenWithBackdatedStart_AndDraftApprovedLater()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 20_000m, today.AddDays(-20));

        var (veh, _) = await CreateAssignedVehicleAsync(client, "M1-101", "REP-M1", today.AddDays(-15));

        // 1. Draft created BEFORE custody disbursement (to verify later post-disbursement approval remains excluded)
        var draftBefore = await CreateVehicleExpenseAsync(client, veh.Id, today, 180m, approve: false, "Draft created pre-disbursement");
        await Task.Delay(50);

        // 2. Disburse custody with backdated WeekStartDate (-10 days), while actual DisbursedAtUtc is today
        var custody = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh.Id, today.AddDays(-10), 1_000m, "Backdated start M-1 test")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        // Approve the pre-disbursement Draft AFTER disbursement -> MUST remain excluded (CreatedAtUtc < DisbursedAtUtc)
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{draftBefore.Id}/approve",
            new ApproveDocumentRequest(draftBefore.RowVersion))).EnsureSuccessStatusCode();

        // 3. Create & approve expense AFTER disbursement with ExpenseDate BEFORE DisbursedUtcDate (-3 days, even though >= WeekStartDate -10) -> MUST be excluded!
        var earlierDateAfterCreate = await CreateVehicleExpenseAsync(client, veh.Id, today.AddDays(-3), 240m, approve: true, "Earlier ExpenseDate after disbursement");

        // 4. Create & approve valid expense with both dates >= DisbursedUtcDate -> MUST be included!
        var validExp = await CreateVehicleExpenseAsync(client, veh.Id, today, 350m, approve: true, "Valid post-disbursement");

        // Verify ALL consumers agree on 350 approved / 650 remaining
        var fetched = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{custody.Id}"))!;
        Assert.Equal(350m, fetched.LiveApprovedExpenses);
        Assert.Equal(650m, fetched.LiveRemainingBalance);

        var preview = (await client.GetFromJsonAsync<WeeklyCustodyPreviewDto>($"api/v1/vehicle-custodies/{custody.Id}/preview"))!;
        Assert.Equal(350m, preview.TotalApprovedExpenses);
        Assert.Equal(650m, preview.BalanceDifference);

        var vehDetail = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{veh.Id}"))!;
        Assert.Equal(650m, vehDetail.ActiveCustodyBalance);

        var kpis = (await client.GetFromJsonAsync<VehicleSummaryKpiDto>("api/v1/vehicle-reports/summary"))!;
        Assert.Equal(650m, kpis.TotalWeeklyCustodyActive);

        var activePeriod = (await client.GetFromJsonAsync<FinancialPeriodDto>("api/v1/system-operations/periods/active"))!;
        var preClose = (await client.GetFromJsonAsync<PreCloseValidationResultDto>(
            $"api/v1/system-operations/periods/{activePeriod.Year}/pre-close-check"))!;
        var warning = Assert.Single(preClose.Warnings!, w => w.WarningType == "ActiveVehicleCustody");
        Assert.Equal(650m, warning.Amount);

        var settleResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(custody.Id, CustodySettlementAction.ReturnToTreasury, "M-1 verified", fetched.RowVersion));
        settleResp.EnsureSuccessStatusCode();
        var settled = (await settleResp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(350m, settled.TotalApprovedExpenses);
        Assert.Equal(650m, settled.ReturnedAmount);

        // Excluded expenses remain unlinked (WeeklyCustodyId == null)
        Assert.Null((await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{draftBefore.Id}"))!.WeeklyCustodyId);
        Assert.Null((await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{earlierDateAfterCreate.Id}"))!.WeeklyCustodyId);
        Assert.Equal(custody.Id, (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{validExp.Id}"))!.WeeklyCustodyId);
    }

    [Fact]
    public async Task Phase4_Handover_MultiHopChain_Attribution_Balance_Concurrency_Rollback_AndCarryForward()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 30_000m, today);

        var (veh1, repA) = await CreateAssignedVehicleAsync(client, "HO-1", "REP-HA", today);
        var (veh2, repD) = await CreateAssignedVehicleAsync(client, "HO-2", "REP-HD", today);
        var (veh3, _) = await CreateAssignedVehicleAsync(client, "HO-3", "REP-H3", today);

        var repB = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-HB", "مندوب ب", "Rep HB", "0101000002", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var repC = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-HC", "مندوب ج", "Rep HC", "0101000003", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var repE = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-HE", "مندوب هـ", "Rep HE", "0101000005", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        // Seed Carry-Forward on veh1 (1,000 disbursed - 750 spent = 250 carry-forward) + Active custody on veh2 for repD
        var c0 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh1.Id, today, 1_000m))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        await CreateVehicleExpenseAsync(client, veh1.Id, today, 750m, approve: true, "c0 expense");
        await Task.Delay(30);
        c0 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c0.Id}"))!;
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c0.Id, CustodySettlementAction.CarryForward, "Carry 250", c0.RowVersion))).EnsureSuccessStatusCode();

        // Disburse open custody on veh2 for repD so repD is busy with an Active custody
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh2.Id, today, 500m))).EnsureSuccessStatusCode();

        // Disburse custody C1 on veh1: 250 carry-forward + 750 cash = 1,000 total available
        var c1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh1.Id, today, 750m, "Handover custody")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(250m, c1.CarriedForwardFromPreviousWeek);
        Assert.Equal(1_000m, c1.TotalAvailableFunds);
        Assert.Equal(c0.Id, c1.CarriedForwardFromCustodyId);

        // Segment 0 (Rep A): spend 200
        var expA = await CreateVehicleExpenseAsync(client, veh1.Id, today, 200m, approve: true, "Rep A segment");
        Assert.Equal(repA.Id, expA.ResponsiblePersonId);
        await Task.Delay(40);

        // Snapshot financial transaction count BEFORE handovers (handovers MUST create 0 financial txs)
        int txCountBeforeHandover;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            txCountBeforeHandover = await db.FinancialTransactions.CountAsync();
        }

        // Reject handover to repD who already holds Active custody on veh2 -> 409 Conflict + zero mutation!
        var conflictHoResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            c1.Id, ResponsiblePersonType.SalesRepresentative, repD.Id, today, 10_200m, "Conflict", "Should rollback", c1.RowVersion));
        Assert.Equal(HttpStatusCode.Conflict, conflictHoResp.StatusCode);

        var c1AfterFail = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        Assert.Equal(repA.Id, c1AfterFail.ResponsiblePersonId);
        Assert.Empty((await client.GetFromJsonAsync<List<VehicleCustodyHandoverDto>>($"api/v1/vehicle-custodies/{c1.Id}/handovers"))!);

        // Direct assignment update while custody open MUST be blocked -> 409 Conflict
        var silentAssignResp = await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh1.Id, ResponsiblePersonType.SalesRepresentative, repB.Id, today, 10_200m, "Silent forbidden"));
        Assert.Equal(HttpStatusCode.Conflict, silentAssignResp.StatusCode);

        // Handover 1: Rep A -> Rep B (same custody ID, same balance, releases Rep A!)
        var ho1Resp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            c1.Id, ResponsiblePersonType.SalesRepresentative, repB.Id, today, 10_250m, "Clean A->B", "Shift 1 handover", c1AfterFail.RowVersion));
        ho1Resp.EnsureSuccessStatusCode();
        var afterHo1 = (await ho1Resp.Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(c1.Id, afterHo1.Id);
        Assert.Equal(repB.Id, afterHo1.ResponsiblePersonId);
        Assert.Equal(1_000m, afterHo1.TotalAvailableFunds);
        Assert.Equal(200m, afterHo1.LiveApprovedExpenses);
        Assert.Equal(800m, afterHo1.LiveRemainingBalance);
        Assert.Equal(1, afterHo1.HandoverCount);

        // Released Rep A can now open a custody on veh3 after reassigning veh3 -> Rep A
        (await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            veh3.Id, ResponsiblePersonType.SalesRepresentative, repA.Id, today, 10_100m, "Assign veh3 to released Rep A"))).EnsureSuccessStatusCode();
        var repANewCustodyResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh3.Id, today, 300m, "Released A custody"));
        Assert.Equal(HttpStatusCode.Created, repANewCustodyResp.StatusCode);

        // Segment 1 (Rep B): spend 150 (same-day overlap A & B cover today -> pass active Assignment B explicitly)
        var veh1DetailAfterHo1 = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{veh1.Id}"))!;
        await Task.Delay(40);
        var expB = await CreateVehicleExpenseAsync(client, veh1.Id, today, 150m, approve: true, "Rep B segment", veh1DetailAfterHo1.CurrentAssignment!.Id);
        Assert.Equal(repB.Id, expB.ResponsiblePersonId);

        // Historical expA stays owned by Rep A!
        var expARefreshed = (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{expA.Id}"))!;
        Assert.Equal(repA.Id, expARefreshed.ResponsiblePersonId);

        // Concurrent handover race with stale/same RowVersion (B->C vs B->E) -> strictly 1 succeeds, 1 returns 409 Conflict
        await Task.Delay(40);
        var hoRace1 = client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            c1.Id, ResponsiblePersonType.SalesRepresentative, repC.Id, today, 10_300m, "A->B->C", "Win race", afterHo1.RowVersion));
        var hoRace2 = client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            c1.Id, ResponsiblePersonType.SalesRepresentative, repE.Id, today, 10_300m, "Lost race", "Lose race", afterHo1.RowVersion));
        var raceResults = await Task.WhenAll(hoRace1, hoRace2);
        Assert.Equal(1, raceResults.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, raceResults.Count(r => r.StatusCode == HttpStatusCode.Conflict));

        var winnerDto = (await raceResults.First(r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        var finalHolderId = winnerDto.ResponsiblePersonId;

        // Segment 2 (Final holder C or E): spend 100 (same-day overlap -> pass winning active assignment explicitly)
        var veh1DetailAfterHo2 = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{veh1.Id}"))!;
        await Task.Delay(40);
        var expC = await CreateVehicleExpenseAsync(client, veh1.Id, today, 100m, approve: true, "Segment 2 expense", veh1DetailAfterHo2.CurrentAssignment!.Id);
        Assert.Equal(finalHolderId, expC.ResponsiblePersonId);

        // Still ZERO extra financial transactions caused by handovers (ignoring the 300 disbursement on veh3 -> net diff is only +1 tx)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.VehicleWeeklyCustodies.CountAsync(c => c.VehicleId == veh1.Id && c.Status == WeeklyCustodyStatus.Active));
            Assert.Equal(txCountBeforeHandover + 1, await db.FinancialTransactions.CountAsync());
        }

        // Verify handover history order & snapshots (2 hops total)
        var history = (await client.GetFromJsonAsync<List<VehicleCustodyHandoverDto>>($"api/v1/vehicle-custodies/{c1.Id}/handovers"))!;
        Assert.Equal(2, history.Count);
        Assert.Equal(repA.Id, history[0].PreviousResponsiblePersonId);
        Assert.Equal(repB.Id, history[0].NewResponsiblePersonId);
        Assert.Equal(800m, history[0].BalanceAtHandover);
        Assert.Equal(repB.Id, history[1].PreviousResponsiblePersonId);
        Assert.Equal(finalHolderId, history[1].NewResponsiblePersonId);
        Assert.Equal(650m, history[1].BalanceAtHandover);

        // Settle C1 -> totals 200 + 150 + 100 = 450, CarryForward = 550 (carry-forward consumed once!)
        var latestC1 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        var settledC1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.CarryForward, "Multi-hop settle", latestC1.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(450m, settledC1.TotalApprovedExpenses);
        Assert.Equal(550m, settledC1.CarriedForwardToNextWeekAmount);
        Assert.Equal(repA.Id, (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{expA.Id}"))!.ResponsiblePersonId);
        Assert.Equal(repB.Id, (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{expB.Id}"))!.ResponsiblePersonId);
        Assert.Equal(finalHolderId, (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{expC.Id}"))!.ResponsiblePersonId);
    }

    [Fact]
    public async Task Phase5_Hardening_SupplementCancelReSettle_CarryForwardMultiHop_InsufficientTreasurySettleRollback_Employees_AndDraftDateEdit()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 2_500m, today);

        // 1. Create two Employees and assign Employee 1 to vehEmp
        var emp1 = (await (await client.PostAsJsonAsync("api/v1/employees", new CreateEmployeeRequest(
            "EMP-1", "موظف ١", "Emp 1", "Driver", "Fleet", "0102000001", null, null, null, true))).Content.ReadFromJsonAsync<EmployeeDto>())!;
        var emp2 = (await (await client.PostAsJsonAsync("api/v1/employees", new CreateEmployeeRequest(
            "EMP-2", "موظف ٢", "Emp 2", "Driver", "Fleet", "0102000002", null, null, null, true))).Content.ReadFromJsonAsync<EmployeeDto>())!;

        var vehEmp = (await (await client.PostAsJsonAsync("api/v1/vehicles", new CreateVehicleRequest(
            "EMP-V1", "Ford", "Transit", 2024, today, 450_000m, null, null, 5_000m, 1_000m))).Content.ReadFromJsonAsync<VehicleDto>())!;
        (await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            vehEmp.Id, ResponsiblePersonType.Employee, emp1.Id, today, 5_000m, "Emp1 handover"))).EnsureSuccessStatusCode();

        // Disburse 1,000 for Employee 1 -> Treasury = 1,500
        var ec1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(vehEmp.Id, today, 1_000m, "Emp custody")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(ResponsiblePersonType.Employee, ec1.ResponsiblePersonType);
        Assert.Equal(emp1.Id, ec1.ResponsiblePersonId);

        // Handover Employee 1 -> Employee 2 while custody Active
        var hoEmp = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            ec1.Id, ResponsiblePersonType.Employee, emp2.Id, today, 5_100m, "Shift", "Emp1->Emp2", ec1.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(ResponsiblePersonType.Employee, hoEmp.ResponsiblePersonType);
        Assert.Equal(emp2.Id, hoEmp.ResponsiblePersonId);
        var emp2AssignmentId = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{vehEmp.Id}"))!.CurrentAssignment!.Id;

        // Supplement Cancel & Re-Settle: spend 1,300 -> settle CustodySupplement (300 outflow -> Treasury = 1,200)
        await CreateVehicleExpenseAsync(client, vehEmp.Id, today, 1_300m, approve: true, "Excess 1300", emp2AssignmentId);
        var settledSupp1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(ec1.Id, CustodySettlementAction.CustodySupplement, "Supp 300", hoEmp.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(300m, settledSupp1.CustodySupplementAmount);
        Assert.Equal(1_200m, (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!.MainCashTreasury.CurrentBalance);

        // Cancel Supplement settlement -> reverses 300 back to Treasury (= 1,500) -> add 100 more -> Re-Settle Supplement (400 -> Treasury = 1,100)
        var cancelledSupp = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/cancel-settlement",
            new CancelWeeklyCustodySettlementRequest(ec1.Id, "Fix amount", settledSupp1.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(WeeklyCustodyStatus.Active, cancelledSupp.Status);
        Assert.Equal(1_500m, (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!.MainCashTreasury.CurrentBalance);

        await CreateVehicleExpenseAsync(client, vehEmp.Id, today, 100m, approve: true, "Extra 100", emp2AssignmentId);
        var reSettledSupp = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(ec1.Id, CustodySettlementAction.CustodySupplement, "Re-settle 400", cancelledSupp.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(400m, reSettledSupp.CustodySupplementAmount);
        Assert.Equal(1_100m, (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!.MainCashTreasury.CurrentBalance);

        // 2. Insufficient treasury rollback DURING SETTLEMENT supplement + Multi-hop carry-forward (C1 -> C2 -> C3) + CarryForward cancel before consumption
        var (vehChain, _) = await CreateAssignedVehicleAsync(client, "CHAIN-1", "REP-CH1", today.AddDays(-12));

        // Drain excess treasury so only 100m remains after disbursing C1 = 1,000m (Treasury: 1,100 -> 100)
        var c1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(vehChain.Id, today, 1_000m, "C1")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        var bigExp = await CreateVehicleExpenseAsync(client, vehChain.Id, today, 1_500m, approve: true, "Needs 500 supplement > 100 treasury");

        var failSettleResp = await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.CustodySupplement, "Should rollback", c1.RowVersion));
        Assert.Equal(HttpStatusCode.BadRequest, failSettleResp.StatusCode);

        // Custody MUST remain Active, Treasury MUST remain 100m, expense MUST remain unlinked
        var c1StillActive = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        Assert.Equal(WeeklyCustodyStatus.Active, c1StillActive.Status);
        Assert.Null(c1StillActive.SettledAtUtc);
        Assert.Null((await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{bigExp.Id}"))!.WeeklyCustodyId);
        Assert.Equal(100m, (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!.MainCashTreasury.CurrentBalance);

        // Cancel bigExp, add 700 -> Settle CarryForward (300m), then cancel settlement BEFORE consumption, re-settle CarryForward (300m)
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{bigExp.Id}/cancel",
            new CancelDocumentRequest(bigExp.RowVersion, "Remove excess"))).EnsureSuccessStatusCode();
        await CreateVehicleExpenseAsync(client, vehChain.Id, today, 700m, approve: true, "C1 valid 700");

        var c1CfSettled = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.CarryForward, "Carry 300", c1StillActive.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(300m, c1CfSettled.CarriedForwardToNextWeekAmount);

        // Cancel CarryForward BEFORE next custody consumes it -> ALLOWED!
        var c1CancelledBeforeConsume = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/cancel-settlement",
            new CancelWeeklyCustodySettlementRequest(c1.Id, "Unconsumed cancel OK", c1CfSettled.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(WeeklyCustodyStatus.Active, c1CancelledBeforeConsume.Status);
        Assert.Equal(0m, c1CancelledBeforeConsume.CarriedForwardToNextWeekAmount);

        // Re-settle CarryForward 300 -> open zero-cash C2 (300) -> spend 100 -> CarryForward 200 -> open zero-cash C3 (200)!
        var c1Final = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.CarryForward, "Final C1 carry 300", c1CancelledBeforeConsume.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;

        var c2 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(vehChain.Id, today, 0m, "C2 carry 300")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(300m, c2.TotalAvailableFunds);
        Assert.Equal(c1.Id, c2.CarriedForwardFromCustodyId);

        await CreateVehicleExpenseAsync(client, vehChain.Id, today, 100m, approve: true, "C2 spend 100");
        c2 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c2.Id}"))!;
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c2.Id, CustodySettlementAction.CarryForward, "Carry 200 to C3", c2.RowVersion))).EnsureSuccessStatusCode();

        var c3 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(vehChain.Id, today, 0m, "C3 carry 200")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(200m, c3.CarriedForwardFromPreviousWeek);
        Assert.Equal(200m, c3.TotalAvailableFunds);
        Assert.Equal(c2.Id, c3.CarriedForwardFromCustodyId);
        Assert.Equal(c2.Id, (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!.ConsumedByCustodyId);
        Assert.Equal(c3.Id, (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c2.Id}"))!.ConsumedByCustodyId);
        Assert.Equal(100m, (await client.GetFromJsonAsync<FinancialSummaryDto>("api/v1/financial/summary"))!.MainCashTreasury.CurrentBalance);

        // 3. Draft expense date editing recalculates ResponsiblePersonType/Id against historical assignments!
        var (vehDraft, repOld) = await CreateAssignedVehicleAsync(client, "DRFT-1", "REP-DO1", today.AddDays(-10));
        var repNew = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-DO2", "مندوب جديد", "Rep DO2", "0103000002", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        (await client.PostAsJsonAsync("api/v1/vehicles/assignments", new AssignVehicleRequest(
            vehDraft.Id, ResponsiblePersonType.SalesRepresentative, repNew.Id, today.AddDays(-5), 10_500m, "Reassign before Draft edit"))).EnsureSuccessStatusCode();

        // Create Draft dated -8 days -> attributed to repOld
        var draft = await CreateVehicleExpenseAsync(client, vehDraft.Id, today.AddDays(-8), 120m, approve: false, "Historical date draft");
        Assert.Equal(repOld.Id, draft.ResponsiblePersonId);

        // Update Draft date to today (repNew period) -> MUST recalculate ResponsiblePersonId = repNew.Id!
        var updToNew = (await (await client.PutAsJsonAsync($"api/v1/vehicle-expenses/{draft.Id}", new UpdateVehicleExpenseRequest(
            today, VehicleExpenseCategoryType.Fuel, 120m, 10_600m, 15m, 8m, "Station", "R1", "Moved to new date", null, draft.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        Assert.Equal(repNew.Id, updToNew.ResponsiblePersonId);

        // Update Draft date back to -7 days -> MUST recalculate ResponsiblePersonId = repOld.Id!
        var updToOld = (await (await client.PutAsJsonAsync($"api/v1/vehicle-expenses/{draft.Id}", new UpdateVehicleExpenseRequest(
            today.AddDays(-7), VehicleExpenseCategoryType.Fuel, 120m, 10_600m, 15m, 8m, "Station", "R1", "Moved back", null, updToNew.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        Assert.Equal(repOld.Id, updToOld.ResponsiblePersonId);
    }

    [Fact]
    public async Task Phase6B_DelayedPreHandoverReceipt_SameDayOverlapSelection_DraftAuditAndStaleReject_TimezoneAndConcurrency()
    {
        var client = await factory.CreateAuthenticatedClientAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await FundTreasuryAsync(client, 30_000m, today);

        // 1. M-1 Delayed Pre-Handover Receipt across custody C1 (A -> B on Day -1)
        var (veh1, repA) = await CreateAssignedVehicleAsync(client, "P6B-M1", "REP-6A", today.AddDays(-3));
        var repB = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-6B", "مندوب ب٦", "Rep 6B", "0105000002", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;
        var repC = (await (await client.PostAsJsonAsync("api/v1/sales-representatives",
            new CreateSalesRepresentativeRequest("REP-6C", "مندوب ج٦", "Rep 6C", "0105000003", null, true))).Content.ReadFromJsonAsync<SalesRepresentativeDto>())!;

        var c1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh1.Id, today.AddDays(-3), 1_000m, "P6B C1"))).Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.NotNull(c1.InitialAssignmentId);
        var assign1Id = c1.InitialAssignmentId!.Value;

        // Simulate C1 having actually been disbursed 3 days ago (business date today.AddDays(-3))
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbC1 = await db.VehicleWeeklyCustodies.FirstAsync(x => x.Id == c1.Id);
            dbC1.DisbursedAtUtc = dbC1.DisbursedAtUtc.AddDays(-3);
            await db.SaveChangesAsync();
        }
        c1 = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;

        var ho1 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            c1.Id, ResponsiblePersonType.SalesRepresentative, repB.Id, today.AddDays(-1), 10_200m, "Shift", "H1 Day-1", c1.RowVersion)))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        var assign2Id = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{veh1.Id}"))!.CurrentAssignment!.Id;

        // Delayed receipt from Day -2 (Rep A period) entered & approved AFTER H1 -> resolves Rep A / Assignment1 automatically & counts in C1!
        var delayedExp = await CreateVehicleExpenseAsync(client, veh1.Id, today.AddDays(-2), 250m, approve: true, "Delayed Day-2");
        Assert.Equal(repA.Id, delayedExp.ResponsiblePersonId);
        Assert.Equal(assign1Id, delayedExp.VehicleAssignmentId);

        var c1Live = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        Assert.Equal(250m, c1Live.LiveApprovedExpenses);
        Assert.Equal(750m, c1Live.LiveRemainingBalance);

        // 2. Same-Day Overlap & Multi-Hop Handover Selection (B -> C on today)
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/handover", new HandoverCustodyRequest(
            c1Live.Id, ResponsiblePersonType.SalesRepresentative, repC.Id, today, 10_300m, "Shift", "Same-day B->C", c1Live.RowVersion)))
            .EnsureSuccessStatusCode();
        var assign3Id = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{veh1.Id}"))!.CurrentAssignment!.Id;

        // Missing VehicleAssignmentId on overlapping today MUST return 422
        var missingSelResp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh1.Id, today, VehicleExpenseCategoryType.Fuel, 50m, 10_310m, 5m, null, "St", "R-MISS", "Ambiguous today"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, missingSelResp.StatusCode);
        Assert.Contains("AssignmentSelectionRequired", await missingSelResp.Content.ReadAsStringAsync());

        // Passing non-covering Assignment1 on today (ended Day -1) MUST return 422 InvalidAssignmentForDate
        var badSelResp = await client.PostAsJsonAsync("api/v1/vehicle-expenses", new CreateVehicleExpenseRequest(
            veh1.Id, today, VehicleExpenseCategoryType.Fuel, 50m, 10_310m, 5m, null, "St", "R-BAD", "Wrong holder", null, assign1Id));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badSelResp.StatusCode);
        Assert.Contains("InvalidAssignmentForDate", await badSelResp.Content.ReadAsStringAsync());

        // Explicit Assignment2 (Rep B) & Assignment3 (Rep C) on today both succeed and attribute deterministically!
        var expTodayB = await CreateVehicleExpenseAsync(client, veh1.Id, today, 100m, approve: true, "Today Rep B", assign2Id);
        var expTodayC = await CreateVehicleExpenseAsync(client, veh1.Id, today, 150m, approve: true, "Today Rep C", assign3Id);
        Assert.Equal(repB.Id, expTodayB.ResponsiblePersonId);
        Assert.Equal(assign2Id, expTodayB.VehicleAssignmentId);
        Assert.Equal(repC.Id, expTodayC.ResponsiblePersonId);
        Assert.Equal(assign3Id, expTodayC.VehicleAssignmentId);

        // Settle C1 -> total 250 + 100 + 150 = 500; CarryForward 500 -> C2 (InitialAssignmentId == assign3Id), delayedExp MUST NOT be in C2!
        var c1BeforeSettle = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c1.Id}"))!;
        Assert.Equal(500m, c1BeforeSettle.LiveApprovedExpenses);
        (await client.PostAsJsonAsync("api/v1/vehicle-custodies/settle",
            new SettleWeeklyCustodyRequest(c1.Id, CustodySettlementAction.CarryForward, "Settle C1", c1BeforeSettle.RowVersion)))
            .EnsureSuccessStatusCode();

        var c2 = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(veh1.Id, today, 0m, "C2 post-settle")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        Assert.Equal(assign3Id, c2.InitialAssignmentId);
        Assert.Equal(0m, c2.LiveApprovedExpenses);

        // 3. M-2 Draft Update preserves CreatedAtUtc, writes AuditLog, pre-disbursement Draft stays excluded, and stale Approve returns 422
        var draftDayMinus2 = await CreateVehicleExpenseAsync(client, veh1.Id, today.AddDays(-2), 80m, approve: false, "Draft M2");
        var backdatedCreatedAt = c2.DisbursedAtUtc.AddMinutes(-10);

        // Backdate Draft's CreatedAtUtc before c2.DisbursedAtUtc to simulate pre-disbursement Draft edited forward across custody start
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbExp = await db.VehicleExpenses.FirstAsync(x => x.Id == draftDayMinus2.Id);
            dbExp.CreatedAtUtc = backdatedCreatedAt;
            await db.SaveChangesAsync();
        }
        draftDayMinus2 = (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{draftDayMinus2.Id}"))!;

        var movedForward = (await (await client.PutAsJsonAsync($"api/v1/vehicle-expenses/{draftDayMinus2.Id}", new UpdateVehicleExpenseRequest(
            today, VehicleExpenseCategoryType.Fuel, 80m, 10_400m, 10m, 8m, "St", "R-M2", "Moved to today", null, draftDayMinus2.RowVersion, assign3Id)))
            .Content.ReadFromJsonAsync<VehicleExpenseDto>())!;
        Assert.Equal(backdatedCreatedAt, movedForward.CreatedAtUtc);
        Assert.True(movedForward.CreatedAtUtc < c2.DisbursedAtUtc);
        Assert.Equal(assign3Id, movedForward.VehicleAssignmentId);
        Assert.Equal(repC.Id, movedForward.ResponsiblePersonId);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasAudit = await db.AuditLogs.AnyAsync(a => a.EntityName == nameof(VehicleExpense) && a.EntityId == movedForward.Id.ToString() && a.Action == "Update");
            Assert.True(hasAudit);
        }

        // Approving movedForward succeeds, yet stays EXCLUDED from C2 because immutable CreatedAtUtc < c2.DisbursedAtUtc!
        (await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{movedForward.Id}/approve", new ApproveDocumentRequest(movedForward.RowVersion)))
            .EnsureSuccessStatusCode();
        Assert.Equal(0m, (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{c2.Id}"))!.LiveApprovedExpenses);

        // Stale attribution on Draft at ApproveAsync -> 422 AttributionStale without mutating Draft
        var staleDraft = await CreateVehicleExpenseAsync(client, veh1.Id, today.AddDays(-2), 60m, approve: false, "Stale Draft");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbStale = await db.VehicleExpenses.FirstAsync(x => x.Id == staleDraft.Id);
            dbStale.VehicleAssignmentId = assign1Id; // Point to assign1Id (ended Day -1)
            dbStale.ExpenseDate = today;             // While date is today -> stale mismatch!
            await db.SaveChangesAsync();
        }
        staleDraft = (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{staleDraft.Id}"))!;
        var staleAppResp = await client.PostAsJsonAsync($"api/v1/vehicle-expenses/{staleDraft.Id}/approve", new ApproveDocumentRequest(staleDraft.RowVersion));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, staleAppResp.StatusCode);
        Assert.Contains("AttributionStale", await staleAppResp.Content.ReadAsStringAsync());
        Assert.Equal(DocumentStatus.Draft, (await client.GetFromJsonAsync<VehicleExpenseDto>($"api/v1/vehicle-expenses/{staleDraft.Id}"))!.Status);

        // 4. L-1 BusinessTimeZoneId Settings validation + Midnight boundary (Africa/Cairo UTC+2)
        var settings = (await client.GetFromJsonAsync<SystemSettingsDto>("api/v1/settings"))!;
        Assert.Equal("Africa/Cairo", settings.BusinessTimeZoneId);

        var badTzResp = await client.PutAsJsonAsync("api/v1/settings", ToUpdateRequest(settings) with { BusinessTimeZoneId = "Invalid/Timezone" });
        Assert.Equal(HttpStatusCode.BadRequest, badTzResp.StatusCode);

        // Adjust C2 DisbursedAtUtc to 2026-12-10 22:30 UTC (= 2026-12-11 00:30 Africa/Cairo) on a fresh vehicle
        var tzDate = new DateOnly(2026, 12, 11);
        var (vehTz, _) = await CreateAssignedVehicleAsync(client, "TZ-100", "REP-TZ1", new DateOnly(2026, 12, 9));
        var cTz = (await (await client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse",
            new DisburseWeeklyCustodyRequest(vehTz.Id, new DateOnly(2026, 12, 10), 400m, "TZ Custody")))
            .Content.ReadFromJsonAsync<VehicleWeeklyCustodyDto>())!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var dbC = await db.VehicleWeeklyCustodies.FirstAsync(x => x.Id == cTz.Id);
            dbC.DisbursedAtUtc = new DateTimeOffset(2026, 12, 10, 22, 30, 0, TimeSpan.Zero); // UTC Dec 10, Cairo Dec 11!
            await db.SaveChangesAsync();
        }
        await CreateVehicleExpenseAsync(client, vehTz.Id, new DateOnly(2026, 12, 10), 75m, approve: true, "UTC Date Before Cairo Midnight");
        await CreateVehicleExpenseAsync(client, vehTz.Id, tzDate, 125m, approve: true, "Cairo Business Date");
        var cTzLive = (await client.GetFromJsonAsync<VehicleWeeklyCustodyDto>($"api/v1/vehicle-custodies/{cTz.Id}"))!;
        Assert.Equal(125m, cTzLive.LiveApprovedExpenses);

        // 5. L-2 Concurrency Protection: EndAssignment vs Disburse on same vehicle MUST serialize via vehicle lock & leave zero orphan custodies
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var (vehRace, _) = await CreateAssignedVehicleAsync(client, $"RC-{attempt}", $"RRC-{attempt}", today.AddDays(-1));
            var detailRace = (await client.GetFromJsonAsync<VehicleDetailDto>($"api/v1/vehicles/{vehRace.Id}"))!;
            var endTask = client.PostAsJsonAsync("api/v1/vehicles/assignments/end", new EndVehicleAssignmentRequest(
                detailRace.CurrentAssignment!.Id, today, 10_050m, "Good", "Race end"));
            var disbTask = client.PostAsJsonAsync("api/v1/vehicle-custodies/disburse", new DisburseWeeklyCustodyRequest(
                vehRace.Id, today, 200m, "Race disburse"));
            await Task.WhenAll(endTask, disbTask);
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var orphanActiveCustodies = await db.VehicleWeeklyCustodies
                .Where(c => c.Status == WeeklyCustodyStatus.Active)
                .Join(db.Vehicles, c => c.VehicleId, v => v.Id, (c, v) => new { c.VehicleId, v.CurrentAssignmentId })
                .CountAsync(x => x.CurrentAssignmentId == null);
            Assert.Equal(0, orphanActiveCustodies);
        }
    }

    private static UpdateSystemSettingsRequest ToUpdateRequest(SystemSettingsDto s) => new(
        s.CompanyNameAr, s.CompanyNameEn, s.LogoBase64, s.LogoContentType, false,
        s.CompanyAddressAr, s.CompanyAddressEn, s.PrimaryPhone, s.SecondaryPhone, s.Email, s.Website, s.TaxRegistrationNumber,
        s.CurrencyCode, s.CurrencyNameAr, s.CurrencyNameEn, s.CurrencySymbol, s.CurrencyDecimalPlaces, s.CurrencySymbolPosition,
        s.FinancialYearMode, s.FinancialYearStartDate, s.FinancialYearEndDate,
        s.IsTaxEnabled, s.DefaultTaxRate, s.PricesIncludeTax,
        s.DefaultLanguage, s.DateFormat, s.NumberFormatMode, s.DocumentOutputLanguage,
        s.DefaultPageSize, s.CompactTables, s.ShowDashboardSummary,
        s.SalesInvoicePrefix, s.PurchaseInvoicePrefix, s.SalesReturnPrefix, s.PurchaseReturnPrefix,
        s.InventoryTransferPrefix, s.ReceiptPrefix, s.PaymentPrefix, s.DocumentSequenceDigits, s.IncludeYearInDocumentNumber,
        s.ShowCompanyLogoOnInvoices, s.ShowCompanyAddressOnInvoices, s.ShowCompanyPhoneOnInvoices, s.ShowTaxNumberOnInvoices, s.ShowBatchAndExpiryOnInvoices, s.InvoicePaperSize,
        s.InvoiceHeaderTextAr, s.InvoiceHeaderTextEn, s.InvoiceFooterTextAr, s.InvoiceFooterTextEn,
        s.AllowNegativeStock, s.EnableMinimumStockAlerts, s.DefaultMinimumStockThreshold, s.EnableExpiryNotifications, s.ExpiryWarningDays, s.ExpiryPolicy,
        s.NotifyLowStock, s.NotifyNearExpiry, s.NotifyOverdueCustomerBalance, s.NotifyOverdueSupplierPayable, s.NotifyPendingApprovals,
        s.NearExpiryReminderDays, s.OverdueBalanceReminderDays, s.NotificationRefreshMinutes, s.RowVersion, s.BusinessTimeZoneId);
}
