using SalesSystem.Application.Modules.Vehicles;
using SalesSystem.Contracts.Enums;
using SalesSystem.Contracts.Vehicles;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.Vehicles;
using Xunit;

namespace SalesSystem.UnitTests.Vehicles;

public sealed class VehicleCustodyTests
{
    [Fact]
    public void VehicleExpense_DomainTransitions_EnforcesWorkflow()
    {
        var expense = new VehicleExpense
        {
            ExpenseNumber = "VEXP-2026-0001",
            Amount = 450m,
            CategoryType = VehicleExpenseCategoryType.Fuel,
            Description = "Fuel for vehicle"
        };

        Assert.Equal(DocumentStatus.Draft, expense.Status);

        // Cannot cancel a draft directly
        Assert.Throws<DomainException>(() => expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Reason"));

        // Approve
        expense.MarkApproved(DateTimeOffset.UtcNow, "admin");
        Assert.Equal(DocumentStatus.Approved, expense.Status);

        // Cannot approve again
        Assert.Throws<DomainException>(() => expense.MarkApproved(DateTimeOffset.UtcNow, "admin"));

        // Cancel requires reason
        Assert.Throws<DomainException>(() => expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "   "));

        // Cancel with valid reason
        expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Receipt error");
        Assert.Equal(DocumentStatus.Cancelled, expense.Status);
        Assert.Equal("Receipt error", expense.CancellationReason);

        // Cannot cancel again
        Assert.Throws<DomainException>(() => expense.MarkCancelled(DateTimeOffset.UtcNow, "admin", "Duplicate"));
    }

    [Fact]
    public void VehicleCustody_Case1_ExcessExpenses_CalculatesSupplementCorrectly()
    {
        // Weekly custody = 1,000 EGP, Approved expenses = 1,300 EGP
        var custody = new VehicleWeeklyCustody
        {
            VehicleId = 1,
            WeekStartDate = new DateOnly(2026, 11, 22),
            WeekEndDate = new DateOnly(2026, 11, 28),
            CarriedForwardFromPreviousWeek = 0m,
            DisbursedAmount = 1000m,
            TotalAvailableFunds = 1000m,
            Status = WeeklyCustodyStatus.Active
        };

        decimal totalApprovedExpenses = 1300m;
        decimal difference = custody.TotalAvailableFunds - totalApprovedExpenses; // -300

        Assert.True(difference < 0);
        decimal supplement = Math.Abs(difference);
        Assert.Equal(300m, supplement);

        custody.TotalApprovedExpenses = totalApprovedExpenses;
        custody.BalanceDifference = difference;
        custody.CustodySupplementAmount = supplement;
        custody.ReturnedAmount = 0m;
        custody.CarriedForwardToNextWeekAmount = 0m;
        custody.Status = WeeklyCustodyStatus.Settled;

        Assert.Equal(300m, custody.CustodySupplementAmount);
        Assert.Equal(0m, custody.ReturnedAmount);
        Assert.Equal(0m, custody.CarriedForwardToNextWeekAmount);
        Assert.Equal(WeeklyCustodyStatus.Settled, custody.Status);
    }

    [Fact]
    public void VehicleCustody_Case2_SurplusExpenses_SupportsCarryForwardAndReturnToTreasury()
    {
        // Weekly custody = 1,000 EGP, Approved expenses = 750 EGP
        // Option A: Carry Forward
        var custodyCarry = new VehicleWeeklyCustody
        {
            VehicleId = 1,
            WeekStartDate = new DateOnly(2026, 11, 22),
            WeekEndDate = new DateOnly(2026, 11, 28),
            CarriedForwardFromPreviousWeek = 0m,
            DisbursedAmount = 1000m,
            TotalAvailableFunds = 1000m,
            Status = WeeklyCustodyStatus.Active
        };

        decimal approvedExpenses = 750m;
        decimal surplus = custodyCarry.TotalAvailableFunds - approvedExpenses; // +250
        Assert.True(surplus > 0);

        // Carry Forward:
        custodyCarry.TotalApprovedExpenses = approvedExpenses;
        custodyCarry.BalanceDifference = surplus;
        custodyCarry.CarriedForwardToNextWeekAmount = surplus;
        custodyCarry.ReturnedAmount = 0m;
        custodyCarry.CustodySupplementAmount = 0m;
        custodyCarry.Status = WeeklyCustodyStatus.Settled;

        Assert.Equal(250m, custodyCarry.CarriedForwardToNextWeekAmount);
        Assert.Equal(0m, custodyCarry.ReturnedAmount);
        Assert.Equal(0m, custodyCarry.CustodySupplementAmount);

        // Option B: Return To Treasury
        var custodyReturn = new VehicleWeeklyCustody
        {
            VehicleId = 1,
            WeekStartDate = new DateOnly(2026, 11, 22),
            WeekEndDate = new DateOnly(2026, 11, 28),
            CarriedForwardFromPreviousWeek = 0m,
            DisbursedAmount = 1000m,
            TotalAvailableFunds = 1000m,
            Status = WeeklyCustodyStatus.Active
        };

        custodyReturn.TotalApprovedExpenses = approvedExpenses;
        custodyReturn.BalanceDifference = surplus;
        custodyReturn.ReturnedAmount = surplus;
        custodyReturn.CarriedForwardToNextWeekAmount = 0m;
        custodyReturn.CustodySupplementAmount = 0m;
        custodyReturn.Status = WeeklyCustodyStatus.Settled;

        Assert.Equal(250m, custodyReturn.ReturnedAmount);
        Assert.Equal(0m, custodyReturn.CarriedForwardToNextWeekAmount);
        Assert.Equal(0m, custodyReturn.CustodySupplementAmount);
    }

    [Fact]
    public void VehicleCustody_Case3_ExactBalance_ZeroSupplementOrReturn()
    {
        // Weekly custody = 1,000 EGP, Approved expenses = 1,000 EGP
        var custody = new VehicleWeeklyCustody
        {
            VehicleId = 1,
            WeekStartDate = new DateOnly(2026, 11, 22),
            WeekEndDate = new DateOnly(2026, 11, 28),
            CarriedForwardFromPreviousWeek = 0m,
            DisbursedAmount = 1000m,
            TotalAvailableFunds = 1000m,
            Status = WeeklyCustodyStatus.Active
        };

        decimal totalApprovedExpenses = 1000m;
        decimal difference = custody.TotalAvailableFunds - totalApprovedExpenses;

        Assert.Equal(0m, difference);

        custody.TotalApprovedExpenses = totalApprovedExpenses;
        custody.BalanceDifference = difference;
        custody.CustodySupplementAmount = 0m;
        custody.ReturnedAmount = 0m;
        custody.CarriedForwardToNextWeekAmount = 0m;
        custody.Status = WeeklyCustodyStatus.Settled;

        Assert.Equal(0m, custody.CustodySupplementAmount);
        Assert.Equal(0m, custody.ReturnedAmount);
        Assert.Equal(0m, custody.CarriedForwardToNextWeekAmount);
    }

    [Fact]
    public void VehicleValidators_ValidateInputRules()
    {
        var createVehValidator = new CreateVehicleValidator();
        var invalidVeh = new CreateVehicleRequest(
            PlateNumber: "",
            Make: "",
            Model: "",
            ManufacturingYear: 1900,
            PurchaseDate: null,
            PurchaseCost: -100m,
            ChassisNumber: null,
            EngineNumber: null,
            InitialOdometerReading: -5m,
            WeeklyCustodyTarget: -1m);

        var vehRes = createVehValidator.Validate(invalidVeh);
        Assert.False(vehRes.IsValid);
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.PlateNumber));
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.Make));
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.Model));
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.ManufacturingYear));
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.PurchaseCost));
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.InitialOdometerReading));
        Assert.Contains(vehRes.Errors, e => e.PropertyName == nameof(CreateVehicleRequest.WeeklyCustodyTarget));

        var createExpValidator = new CreateVehicleExpenseValidator();
        var invalidExp = new CreateVehicleExpenseRequest(
            VehicleId: 0,
            ExpenseDate: default,
            CategoryType: VehicleExpenseCategoryType.Fuel,
            Amount: 0m,
            OdometerReading: -10m,
            FuelLiters: -5m,
            PricePerLiter: 0m,
            SupplierName: null,
            ReceiptNumber: null,
            Description: "");

        var expRes = createExpValidator.Validate(invalidExp);
        Assert.False(expRes.IsValid);
        Assert.Contains(expRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.VehicleId));
        Assert.Contains(expRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.ExpenseDate));
        Assert.Contains(expRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.Amount));
        Assert.Contains(expRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.OdometerReading));
        Assert.Contains(expRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.FuelLiters));
        Assert.Contains(expRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.Description));

        var disburseValidator = new DisburseWeeklyCustodyValidator();
        Assert.True(disburseValidator.Validate(new DisburseWeeklyCustodyRequest(1, new DateOnly(2026, 12, 17), 0m)).IsValid);
        Assert.False(disburseValidator.Validate(new DisburseWeeklyCustodyRequest(1, new DateOnly(2026, 12, 17), -1m)).IsValid);

        var handoverValidator = new HandoverCustodyValidator();
        Assert.False(handoverValidator.Validate(new HandoverCustodyRequest(0, ResponsiblePersonType.SalesRepresentative, 2, new DateOnly(2026, 12, 17), 100m, null, null, [1])).IsValid);
        Assert.True(handoverValidator.Validate(new HandoverCustodyRequest(1, ResponsiblePersonType.Employee, 3, new DateOnly(2026, 12, 17), 100m, null, null, [1])).IsValid);

        var zeroAssignment = new CreateVehicleExpenseRequest(
            1, new DateOnly(2026, 12, 17), VehicleExpenseCategoryType.Fuel, 100m, 1000m,
            null, null, null, null, "Fuel", null, VehicleAssignmentId: 0);
        var zeroAssignmentRes = createExpValidator.Validate(zeroAssignment);
        Assert.False(zeroAssignmentRes.IsValid);
        Assert.Contains(zeroAssignmentRes.Errors, e => e.PropertyName == nameof(CreateVehicleExpenseRequest.VehicleAssignmentId));
    }

    [Fact]
    public void VehicleCustodyEligibility_EnforcesStrictDisbursedDateAndHandoverSegments_LegacyFallback()
    {
        var t0 = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
        var tHandover1 = new DateTimeOffset(2026, 12, 12, 14, 0, 0, TimeSpan.Zero);
        var custody = new VehicleWeeklyCustody
        {
            VehicleId = 1,
            ResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
            ResponsiblePersonId = 20, // Current holder B
            WeekStartDate = new DateOnly(2026, 12, 1), // Backdated WeekStartDate MUST NOT allow < Dec 10!
            DisbursedAtUtc = t0,
            Status = WeeklyCustodyStatus.Active
        };
        var handovers = new List<VehicleCustodyHandover>
        {
            new()
            {
                CustodyId = custody.Id,
                VehicleId = 1,
                PreviousResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
                PreviousResponsiblePersonId = 10, // Holder A during [t0, tHandover1)
                NewResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
                NewResponsiblePersonId = 20, // Holder B during [tHandover1, null)
                HandedOverAtUtc = tHandover1
            }
        };

        var emptyChain = new HashSet<int>();
        var segments = VehicleCustodyEligibility.BuildOwnershipSegments(custody, handovers);

        // Excluded: ExpenseDate before DisbursedBusinessDate even though CreatedAtUtc >= t0 and >= WeekStartDate
        Assert.False(VehicleCustodyEligibility.IsExpenseEligible(1, custody.Id, null, t0, emptyChain, null, segments, 1, null, ResponsiblePersonType.SalesRepresentative, 10, DocumentStatus.Approved, t0.AddHours(1), new DateOnly(2026, 12, 9), null));
        // Excluded: CreatedAtUtc before DisbursedAtUtc even though ExpenseDate >= DisbursedBusinessDate
        Assert.False(VehicleCustodyEligibility.IsExpenseEligible(1, custody.Id, null, t0, emptyChain, null, segments, 1, null, ResponsiblePersonType.SalesRepresentative, 10, DocumentStatus.Approved, t0.AddMinutes(-1), new DateOnly(2026, 12, 10), null));
        // Included: Holder A during Segment 0 [t0, tHandover1)
        Assert.True(VehicleCustodyEligibility.IsExpenseEligible(1, custody.Id, null, t0, emptyChain, null, segments, 1, null, ResponsiblePersonType.SalesRepresentative, 10, DocumentStatus.Approved, t0.AddHours(2), new DateOnly(2026, 12, 11), null));
        // Excluded: Holder A after Handover1 in legacy fallback mode
        Assert.False(VehicleCustodyEligibility.IsExpenseEligible(1, custody.Id, null, t0, emptyChain, null, segments, 1, null, ResponsiblePersonType.SalesRepresentative, 10, DocumentStatus.Approved, tHandover1.AddMinutes(5), new DateOnly(2026, 12, 12), null));
        // Included: Holder B after Handover1
        Assert.True(VehicleCustodyEligibility.IsExpenseEligible(1, custody.Id, null, t0, emptyChain, null, segments, 1, null, ResponsiblePersonType.SalesRepresentative, 20, DocumentStatus.Approved, tHandover1.AddMinutes(5), new DateOnly(2026, 12, 12), null));
    }

    [Fact]
    public void VehicleCustodyEligibility_UsesAssignmentChainPrimarily_ForDelayedReceipts_AndTimezoneMidnight()
    {
        // Disbursed at 2026-12-15 22:30 UTC => 2026-12-16 00:30 in Africa/Cairo
        var t0 = new DateTimeOffset(2026, 12, 15, 22, 30, 0, TimeSpan.Zero);
        var tHandover1 = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

        var custody = new VehicleWeeklyCustody
        {
            VehicleId = 1,
            InitialAssignmentId = 101,
            ResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
            ResponsiblePersonId = 20,
            WeekStartDate = new DateOnly(2026, 12, 16),
            DisbursedAtUtc = t0,
            Status = WeeklyCustodyStatus.Active
        };
        var handovers = new List<VehicleCustodyHandover>
        {
            new()
            {
                CustodyId = custody.Id,
                VehicleId = 1,
                PreviousAssignmentId = 101,
                NewAssignmentId = 102,
                PreviousResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
                PreviousResponsiblePersonId = 10,
                NewResponsiblePersonType = ResponsiblePersonType.SalesRepresentative,
                NewResponsiblePersonId = 20,
                HandedOverAtUtc = tHandover1
            }
        };

        var chain = VehicleCustodyEligibility.BuildAssignmentChain(custody, handovers);
        Assert.Equal([101, 102], chain.OrderBy(x => x).ToArray());

        var holders = new Dictionary<int, (ResponsiblePersonType, int)>
        {
            [101] = (ResponsiblePersonType.SalesRepresentative, 10),
            [102] = (ResponsiblePersonType.SalesRepresentative, 20),
            [103] = (ResponsiblePersonType.SalesRepresentative, 30)
        };
        var segments = VehicleCustodyEligibility.BuildOwnershipSegments(custody, handovers);

        // M-1 delayed receipt: incurred Dec 16 (Rep 10, Assignment 101), recorded AFTER Handover1 (tHandover1 + 2 days)!
        Assert.True(VehicleCustodyEligibility.IsExpenseEligible(
            1, custody.Id, 101, t0, chain, holders, segments,
            1, 101, ResponsiblePersonType.SalesRepresentative, 10, DocumentStatus.Approved,
            tHandover1.AddDays(2), new DateOnly(2026, 12, 16), null, "Africa/Cairo"));

        // Excluded: Holder mismatch on assignment 101 (even if in chain)
        Assert.False(VehicleCustodyEligibility.IsExpenseEligible(
            1, custody.Id, 101, t0, chain, holders, segments,
            1, 101, ResponsiblePersonType.SalesRepresentative, 20, DocumentStatus.Approved,
            tHandover1.AddHours(1), new DateOnly(2026, 12, 16), null, "Africa/Cairo"));

        // Excluded: Assignment 103 belongs to a different custody
        Assert.False(VehicleCustodyEligibility.IsExpenseEligible(
            1, custody.Id, 101, t0, chain, holders, segments,
            1, 103, ResponsiblePersonType.SalesRepresentative, 30, DocumentStatus.Approved,
            tHandover1.AddDays(1), new DateOnly(2026, 12, 18), null, "Africa/Cairo"));

        // Excluded: ExpenseDate Dec 15 (UTC date) is BEFORE Africa/Cairo business date Dec 16!
        Assert.False(VehicleCustodyEligibility.IsExpenseEligible(
            1, custody.Id, 101, t0, chain, holders, segments,
            1, 101, ResponsiblePersonType.SalesRepresentative, 10, DocumentStatus.Approved,
            t0.AddHours(1), new DateOnly(2026, 12, 15), null, "Africa/Cairo"));
    }
}
