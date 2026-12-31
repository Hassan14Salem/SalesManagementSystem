export var PartyType;
(function (PartyType) {
    PartyType[PartyType["Customer"] = 1] = "Customer";
    PartyType[PartyType["Supplier"] = 2] = "Supplier";
})(PartyType || (PartyType = {}));
export var MasterDataSummaryType;
(function (MasterDataSummaryType) {
    MasterDataSummaryType[MasterDataSummaryType["Customer"] = 1] = "Customer";
    MasterDataSummaryType[MasterDataSummaryType["Supplier"] = 2] = "Supplier";
    MasterDataSummaryType[MasterDataSummaryType["Representative"] = 3] = "Representative";
    MasterDataSummaryType[MasterDataSummaryType["Product"] = 4] = "Product";
    MasterDataSummaryType[MasterDataSummaryType["Warehouse"] = 5] = "Warehouse";
})(MasterDataSummaryType || (MasterDataSummaryType = {}));
export var NonSellingReportType;
(function (NonSellingReportType) {
    NonSellingReportType[NonSellingReportType["NotSoldDuringPeriod"] = 1] = "NotSoldDuringPeriod";
    NonSellingReportType[NonSellingReportType["NeverSold"] = 2] = "NeverSold";
})(NonSellingReportType || (NonSellingReportType = {}));
// ==========================================
// System Operations Interfaces (Prompt 14)
// ==========================================
export var SystemDocumentType;
(function (SystemDocumentType) {
    SystemDocumentType[SystemDocumentType["SalesInvoice"] = 1] = "SalesInvoice";
    SystemDocumentType[SystemDocumentType["PurchaseInvoice"] = 2] = "PurchaseInvoice";
    SystemDocumentType[SystemDocumentType["SalesReturn"] = 3] = "SalesReturn";
    SystemDocumentType[SystemDocumentType["PurchaseReturn"] = 4] = "PurchaseReturn";
    SystemDocumentType[SystemDocumentType["GoodsReceipt"] = 5] = "GoodsReceipt";
    SystemDocumentType[SystemDocumentType["GoodsIssue"] = 6] = "GoodsIssue";
    SystemDocumentType[SystemDocumentType["WarehouseTransfer"] = 7] = "WarehouseTransfer";
    SystemDocumentType[SystemDocumentType["StockAdjustment"] = 8] = "StockAdjustment";
    SystemDocumentType[SystemDocumentType["Expense"] = 9] = "Expense";
    SystemDocumentType[SystemDocumentType["ReceiptVoucher"] = 10] = "ReceiptVoucher";
    SystemDocumentType[SystemDocumentType["PaymentVoucher"] = 11] = "PaymentVoucher";
    SystemDocumentType[SystemDocumentType["InventoryOpening"] = 12] = "InventoryOpening";
    SystemDocumentType[SystemDocumentType["FinancialOpening"] = 13] = "FinancialOpening";
})(SystemDocumentType || (SystemDocumentType = {}));
export var BackupStatus;
(function (BackupStatus) {
    BackupStatus[BackupStatus["InProgress"] = 1] = "InProgress";
    BackupStatus[BackupStatus["Success"] = 2] = "Success";
    BackupStatus[BackupStatus["Failed"] = 3] = "Failed";
})(BackupStatus || (BackupStatus = {}));
export var FinancialPeriodStatus;
(function (FinancialPeriodStatus) {
    FinancialPeriodStatus[FinancialPeriodStatus["Open"] = 1] = "Open";
    FinancialPeriodStatus[FinancialPeriodStatus["Closed"] = 2] = "Closed";
})(FinancialPeriodStatus || (FinancialPeriodStatus = {}));
// --- Vehicles & Custody ---
export var VehicleStatus;
(function (VehicleStatus) {
    VehicleStatus[VehicleStatus["Active"] = 1] = "Active";
    VehicleStatus[VehicleStatus["Inactive"] = 2] = "Inactive";
    VehicleStatus[VehicleStatus["UnderMaintenance"] = 3] = "UnderMaintenance";
    VehicleStatus[VehicleStatus["OutOfService"] = 4] = "OutOfService";
    VehicleStatus[VehicleStatus["Sold"] = 5] = "Sold";
})(VehicleStatus || (VehicleStatus = {}));
export var ResponsiblePersonType;
(function (ResponsiblePersonType) {
    ResponsiblePersonType[ResponsiblePersonType["SalesRepresentative"] = 1] = "SalesRepresentative";
    ResponsiblePersonType[ResponsiblePersonType["Employee"] = 2] = "Employee";
})(ResponsiblePersonType || (ResponsiblePersonType = {}));
export var VehicleExpenseCategoryType;
(function (VehicleExpenseCategoryType) {
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["Fuel"] = 1] = "Fuel";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["OilsAndFilters"] = 2] = "OilsAndFilters";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["MaintenanceAndRepairs"] = 3] = "MaintenanceAndRepairs";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["Tires"] = 4] = "Tires";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["WashingAndCleaning"] = 5] = "WashingAndCleaning";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["LicensingAndInsurance"] = 6] = "LicensingAndInsurance";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["TrafficFines"] = 7] = "TrafficFines";
    VehicleExpenseCategoryType[VehicleExpenseCategoryType["Other"] = 8] = "Other";
})(VehicleExpenseCategoryType || (VehicleExpenseCategoryType = {}));
export var WeeklyCustodyStatus;
(function (WeeklyCustodyStatus) {
    WeeklyCustodyStatus[WeeklyCustodyStatus["Active"] = 1] = "Active";
    WeeklyCustodyStatus[WeeklyCustodyStatus["Settled"] = 2] = "Settled";
    WeeklyCustodyStatus[WeeklyCustodyStatus["Cancelled"] = 3] = "Cancelled";
})(WeeklyCustodyStatus || (WeeklyCustodyStatus = {}));
export var CustodySettlementAction;
(function (CustodySettlementAction) {
    CustodySettlementAction[CustodySettlementAction["Balanced"] = 0] = "Balanced";
    CustodySettlementAction[CustodySettlementAction["CustodySupplement"] = 1] = "CustodySupplement";
    CustodySettlementAction[CustodySettlementAction["CarryForward"] = 2] = "CarryForward";
    CustodySettlementAction[CustodySettlementAction["ReturnToTreasury"] = 3] = "ReturnToTreasury";
})(CustodySettlementAction || (CustodySettlementAction = {}));
export var OdometerReadingSource;
(function (OdometerReadingSource) {
    OdometerReadingSource[OdometerReadingSource["ManualReading"] = 1] = "ManualReading";
    OdometerReadingSource[OdometerReadingSource["Expense"] = 2] = "Expense";
    OdometerReadingSource[OdometerReadingSource["Handover"] = 3] = "Handover";
    OdometerReadingSource[OdometerReadingSource["Return"] = 4] = "Return";
    OdometerReadingSource[OdometerReadingSource["Correction"] = 5] = "Correction";
})(OdometerReadingSource || (OdometerReadingSource = {}));
