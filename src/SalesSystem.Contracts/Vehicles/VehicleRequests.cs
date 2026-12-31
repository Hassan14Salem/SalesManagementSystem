using SalesSystem.Contracts.Enums;

namespace SalesSystem.Contracts.Vehicles;

// --- Vehicle Filter & Mutation Requests ---
public sealed record VehicleFilterRequest
{
    public string? Search { get; init; }
    public VehicleStatus? Status { get; init; }
    public ResponsiblePersonType? ResponsiblePersonType { get; init; }
    public int? ResponsiblePersonId { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? SortBy { get; init; }
    public bool SortDescending { get; init; }
}

public sealed record CreateVehicleRequest(
    string PlateNumber,
    string Make,
    string Model,
    int ManufacturingYear,
    DateOnly? PurchaseDate,
    decimal PurchaseCost,
    string? ChassisNumber,
    string? EngineNumber,
    decimal InitialOdometerReading,
    decimal WeeklyCustodyTarget = 1000m,
    string? Notes = null);

public sealed record UpdateVehicleRequest(
    string PlateNumber,
    string Make,
    string Model,
    int ManufacturingYear,
    DateOnly? PurchaseDate,
    decimal PurchaseCost,
    string? ChassisNumber,
    string? EngineNumber,
    VehicleStatus Status,
    decimal WeeklyCustodyTarget,
    string? Notes,
    byte[] RowVersion);

// --- Assignment Requests ---
public sealed record AssignVehicleRequest(
    int VehicleId,
    ResponsiblePersonType ResponsiblePersonType,
    int ResponsiblePersonId,
    DateOnly AssignmentStartDate,
    decimal OdometerAtHandover,
    string? VehicleConditionAtHandover,
    string? Notes = null);

public sealed record EndVehicleAssignmentRequest(
    int AssignmentId,
    DateOnly EndDate,
    decimal OdometerAtReturn,
    string? VehicleConditionAtReturn,
    string? Notes = null);

// --- Expense Requests ---
public sealed record VehicleExpenseFilterRequest
{
    public int? VehicleId { get; init; }
    public ResponsiblePersonType? ResponsiblePersonType { get; init; }
    public int? ResponsiblePersonId { get; init; }
    public VehicleExpenseCategoryType? CategoryType { get; init; }
    public DocumentStatus? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int? WeeklyCustodyId { get; init; }
    public string? Search { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? SortBy { get; init; }
    public bool SortDescending { get; init; }
}

public sealed record CreateVehicleExpenseRequest(
    int VehicleId,
    DateOnly ExpenseDate,
    VehicleExpenseCategoryType CategoryType,
    decimal Amount,
    decimal OdometerReading,
    decimal? FuelLiters,
    decimal? PricePerLiter,
    string? SupplierName,
    string? ReceiptNumber,
    string Description,
    string? Notes = null,
    int? VehicleAssignmentId = null);

public sealed record UpdateVehicleExpenseRequest(
    DateOnly ExpenseDate,
    VehicleExpenseCategoryType CategoryType,
    decimal Amount,
    decimal OdometerReading,
    decimal? FuelLiters,
    decimal? PricePerLiter,
    string? SupplierName,
    string? ReceiptNumber,
    string Description,
    string? Notes,
    byte[] RowVersion,
    int? VehicleAssignmentId = null);

// --- Weekly Custody Requests ---
public sealed record VehicleWeeklyCustodyFilterRequest
{
    public int? VehicleId { get; init; }
    public ResponsiblePersonType? ResponsiblePersonType { get; init; }
    public int? ResponsiblePersonId { get; init; }
    public WeeklyCustodyStatus? Status { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? SortBy { get; init; }
    public bool SortDescending { get; init; }
}

public sealed record DisburseWeeklyCustodyRequest(
    int VehicleId,
    DateOnly WeekStartDate,
    decimal DisbursedAmount,
    string? Notes = null);

public sealed record SettleWeeklyCustodyRequest(
    int WeeklyCustodyId,
    CustodySettlementAction Action, // CustodySupplement, CarryForward, ReturnToTreasury, Balanced
    string? Notes,
    byte[] RowVersion);

public sealed record CancelWeeklyCustodySettlementRequest(
    int WeeklyCustodyId,
    string Reason,
    byte[] RowVersion);

public sealed record HandoverCustodyRequest(
    int WeeklyCustodyId,
    ResponsiblePersonType NewResponsiblePersonType,
    int NewResponsiblePersonId,
    DateOnly HandoverDate,
    decimal OdometerAtHandover,
    string? VehicleConditionAtHandover,
    string? Notes,
    byte[] RowVersion);

// --- Odometer Log Requests ---
public sealed record RecordOdometerReadingRequest(
    int VehicleId,
    DateOnly ReadingDate,
    decimal Reading,
    string? Notes = null);

public sealed record CorrectOdometerReadingRequest(
    int LogId,
    decimal CorrectedReading,
    string CorrectionReason);

// --- Report Requests ---
public sealed record VehicleReportFilterRequest
{
    public int? VehicleId { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
}
