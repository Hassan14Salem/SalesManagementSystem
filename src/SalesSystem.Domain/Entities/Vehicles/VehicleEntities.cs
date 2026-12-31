using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Common;
using SalesSystem.Domain.Entities.MasterData;

namespace SalesSystem.Domain.Entities.Vehicles;

public class Vehicle : AuditableEntity
{
    public string PlateNumber { get; set; } = string.Empty;
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public int ManufacturingYear { get; set; }
    public DateOnly? PurchaseDate { get; set; }
    public decimal PurchaseCost { get; set; }
    public string? ChassisNumber { get; set; }
    public string? EngineNumber { get; set; }
    public decimal CurrentOdometerReading { get; set; }
    public VehicleStatus Status { get; set; } = VehicleStatus.Active;
    public decimal WeeklyCustodyTarget { get; set; } = 1000m;
    public int? CurrentAssignmentId { get; set; }
    public VehicleAssignment? CurrentAssignment { get; set; }
    public string? Notes { get; set; }

    public ICollection<VehicleAssignment> Assignments { get; set; } = new List<VehicleAssignment>();
    public ICollection<VehicleExpense> Expenses { get; set; } = new List<VehicleExpense>();
    public ICollection<VehicleWeeklyCustody> WeeklyCustodies { get; set; } = new List<VehicleWeeklyCustody>();
    public ICollection<VehicleOdometerLog> OdometerLogs { get; set; } = new List<VehicleOdometerLog>();
}

public class VehicleAssignment : AuditableEntity
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public ResponsiblePersonType ResponsiblePersonType { get; set; }
    public int? SalesRepresentativeId { get; set; }
    public SalesRepresentative? SalesRepresentative { get; set; }
    public int? EmployeeId { get; set; }
    public Employee? Employee { get; set; }

    public DateOnly AssignmentStartDate { get; set; }
    public DateOnly? AssignmentEndDate { get; set; }
    public decimal OdometerAtHandover { get; set; }
    public decimal? OdometerAtReturn { get; set; }
    public string? VehicleConditionAtHandover { get; set; }
    public string? VehicleConditionAtReturn { get; set; }
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
}

public class VehicleExpense : AuditableEntity
{
    public string ExpenseNumber { get; set; } = string.Empty;
    public DateOnly ExpenseDate { get; set; }
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public ResponsiblePersonType ResponsiblePersonType { get; set; }
    public int ResponsiblePersonId { get; set; }

    public VehicleExpenseCategoryType CategoryType { get; set; }
    public decimal Amount { get; set; }
    public decimal OdometerReading { get; set; }
    public decimal? FuelLiters { get; set; }
    public decimal? PricePerLiter { get; set; }
    public string? SupplierName { get; set; }
    public string? ReceiptNumber { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? Notes { get; set; }

    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;
    public int? WeeklyCustodyId { get; set; }
    public VehicleWeeklyCustody? WeeklyCustody { get; set; }
    public int? VehicleAssignmentId { get; set; }
    public VehicleAssignment? VehicleAssignment { get; set; }

    public DateTimeOffset? ApprovedAtUtc { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public void MarkApproved(DateTimeOffset approvedAtUtc, string approvedBy)
    {
        if (Status != DocumentStatus.Draft)
            throw new DomainException($"Vehicle expense '{ExpenseNumber}' is {Status} and cannot be approved.");

        Status = DocumentStatus.Approved;
        ApprovedAtUtc = approvedAtUtc;
        ApprovedBy = approvedBy;
    }

    public void MarkCancelled(DateTimeOffset cancelledAtUtc, string cancelledBy, string reason)
    {
        if (Status != DocumentStatus.Approved)
            throw new DomainException($"Only approved vehicle expenses can be cancelled. Current status is {Status}.");

        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("Cancellation reason is required.");

        Status = DocumentStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledBy = cancelledBy;
        CancellationReason = reason.Trim();
    }
}

public class VehicleWeeklyCustody : AuditableEntity
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public ResponsiblePersonType ResponsiblePersonType { get; set; }
    public int ResponsiblePersonId { get; set; }

    public DateOnly WeekStartDate { get; set; }
    public DateOnly WeekEndDate { get; set; }

    public decimal CarriedForwardFromPreviousWeek { get; set; }
    public decimal DisbursedAmount { get; set; }
    public decimal TotalAvailableFunds { get; set; }
    public decimal TotalApprovedExpenses { get; set; }
    public decimal BalanceDifference { get; set; }

    public decimal CustodySupplementAmount { get; set; }
    public decimal ReturnedAmount { get; set; }
    public decimal CarriedForwardToNextWeekAmount { get; set; }

    public int? CarriedForwardFromCustodyId { get; set; }
    public VehicleWeeklyCustody? CarriedForwardFromCustody { get; set; }
    public int? ConsumedByCustodyId { get; set; }
    public int? InitialAssignmentId { get; set; }
    public VehicleAssignment? InitialAssignment { get; set; }

    public WeeklyCustodyStatus Status { get; set; } = WeeklyCustodyStatus.Active;

    public DateTimeOffset DisbursedAtUtc { get; set; }
    public string DisbursedBy { get; set; } = string.Empty;
    public DateTimeOffset? SettledAtUtc { get; set; }
    public string? SettledBy { get; set; }
    public DateTimeOffset? CancelledAtUtc { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancellationReason { get; set; }

    public int? DisbursementTransactionId { get; set; }
    public int? SupplementTransactionId { get; set; }
    public int? ReturnTransactionId { get; set; }
    public string? Notes { get; set; }

    public ICollection<VehicleExpense> Expenses { get; set; } = new List<VehicleExpense>();
    public ICollection<VehicleCustodyHandover> Handovers { get; set; } = new List<VehicleCustodyHandover>();
}

public class VehicleCustodyHandover : AuditableEntity
{
    public int CustodyId { get; set; }
    public VehicleWeeklyCustody Custody { get; set; } = null!;

    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public ResponsiblePersonType PreviousResponsiblePersonType { get; set; }
    public int PreviousResponsiblePersonId { get; set; }
    public ResponsiblePersonType NewResponsiblePersonType { get; set; }
    public int NewResponsiblePersonId { get; set; }

    public DateOnly HandoverDate { get; set; }
    public DateTimeOffset HandedOverAtUtc { get; set; }
    public string HandedOverBy { get; set; } = string.Empty;

    public int? PreviousAssignmentId { get; set; }
    public int NewAssignmentId { get; set; }
    public decimal BalanceAtHandover { get; set; }
    public string? Notes { get; set; }
}

public class VehicleOdometerLog : AuditableEntity
{
    public int VehicleId { get; set; }
    public Vehicle Vehicle { get; set; } = null!;

    public DateOnly ReadingDate { get; set; }
    public decimal Reading { get; set; }
    public OdometerReadingSource ReadingSource { get; set; } = OdometerReadingSource.ManualReading;
    public string? ReferenceType { get; set; }
    public int? ReferenceId { get; set; }
    public string? Notes { get; set; }

    public bool IsCorrection { get; set; }
    public string? CorrectionReason { get; set; }
    public DateTimeOffset? CorrectedAtUtc { get; set; }
    public string? CorrectedBy { get; set; }
}
