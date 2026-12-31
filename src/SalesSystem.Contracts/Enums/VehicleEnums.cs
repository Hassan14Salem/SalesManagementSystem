namespace SalesSystem.Contracts.Enums;

public enum VehicleStatus
{
    Active = 1,
    Inactive = 2,
    UnderMaintenance = 3,
    OutOfService = 4,
    Sold = 5
}

public enum ResponsiblePersonType
{
    SalesRepresentative = 1,
    Employee = 2
}

public enum VehicleExpenseCategoryType
{
    Fuel = 1,
    OilsAndFilters = 2,
    MaintenanceAndRepairs = 3,
    Tires = 4,
    WashingAndCleaning = 5,
    LicensingAndInsurance = 6,
    TrafficFines = 7,
    Other = 8
}

public enum WeeklyCustodyStatus
{
    Active = 1,
    Settled = 2,
    Cancelled = 3
}

public enum CustodySettlementAction
{
    Balanced = 0,
    CustodySupplement = 1,
    CarryForward = 2,
    ReturnToTreasury = 3
}

public enum OdometerReadingSource
{
    ManualReading = 1,
    Expense = 2,
    Handover = 3,
    Return = 4,
    Correction = 5
}
