export const navGroups = [
    {
        groupKey: "navGroupMain",
        items: [
            { key: "dashboard", labelKey: "navDashboard", icon: "📊", requiredPerms: ["Reports.View", "Sales.View"] },
            { key: "notifications", labelKey: "navNotifications", icon: "🔔", requiredPerms: [] }
        ]
    },
    {
        groupKey: "navGroupOperations",
        items: [
            { key: "sales", labelKey: "navSales", icon: "💼", requiredPerms: ["Sales.View"] },
            { key: "purchasing", labelKey: "navPurchasing", icon: "🛒", requiredPerms: ["Purchasing.View"] },
            { key: "inventory", labelKey: "navInventory", icon: "📦", requiredPerms: ["Inventory.View"] },
            { key: "financial", labelKey: "navFinancial", icon: "🏦", requiredPerms: ["Treasury.View"] },
            { key: "expenses", labelKey: "navExpenses", icon: "🧾", requiredPerms: ["Expenses.View", "Reports.View"] },
            { key: "vehicles", labelKey: "navVehicles", icon: "🚗", requiredPerms: ["Vehicles.View"] }
        ]
    },
    {
        groupKey: "navGroupIntelligence",
        items: [
            { key: "reports", labelKey: "navReports", icon: "📈", requiredPerms: ["Reports.View"] }
        ]
    },
    {
        groupKey: "navGroupMasterData",
        items: [
            { key: "partners", labelKey: "navPartners", icon: "👥", requiredPerms: ["MasterData.Partners.View"] },
            { key: "employees", labelKey: "navEmployees", icon: "👔", requiredPerms: ["MasterData.Employees.View"] },
            { key: "catalog", labelKey: "navCatalog", icon: "🏷️", requiredPerms: ["MasterData.Catalog.View"] },
            { key: "warehouses", labelKey: "navWarehouses", icon: "🏬", requiredPerms: ["MasterData.Warehouses.View"] },
            { key: "geography", labelKey: "navGeography", icon: "🌍", requiredPerms: ["MasterData.Geography.View"] }
        ]
    },
    {
        groupKey: "navGroupAdmin",
        items: [
            { key: "openingBalances", labelKey: "navOpeningBalances", icon: "📥", requiredPerms: ["MasterData.Catalog.View", "Inventory.View", "Treasury.View", "Import.View"] },
            { key: "security", labelKey: "navSecurity", icon: "🔐", requiredPerms: ["Security.Users.View", "Security.Roles.View"] },
            { key: "systemOperations", labelKey: "navSystemOperations", icon: "⚙️", requiredPerms: ["System.Settings.Manage", "System.AuditLog.View", "System.Backup.Manage", "System.Backup.Restore", "System.FiscalYear.Close", "System.DocumentNumbering.Manage"] },
            { key: "settings", labelKey: "navSettings", icon: "🔧", requiredPerms: ["System.Settings.Manage"] }
        ]
    }
];
export const allNavItems = navGroups.flatMap((g) => g.items);
export function canAccess(item, user) {
    if (item.requiredPerms.length === 0)
        return true;
    return item.requiredPerms.some((p) => user.permissions.includes(p));
}
export function getVisibleGroups(user) {
    return navGroups
        .map((g) => ({
        groupKey: g.groupKey,
        items: g.items.filter((i) => canAccess(i, user))
    }))
        .filter((g) => g.items.length > 0);
}
