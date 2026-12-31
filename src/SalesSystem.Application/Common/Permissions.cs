using SalesSystem.Contracts.Security;

namespace SalesSystem.Application.Common;

public static class Permissions
{
    public static class Security
    {
        public const string UsersView = "Security.Users.View";
        public const string UsersCreate = "Security.Users.Create";
        public const string UsersUpdate = "Security.Users.Update";
        public const string UsersDelete = "Security.Users.Delete";

        public const string RolesView = "Security.Roles.View";
        public const string RolesCreate = "Security.Roles.Create";
        public const string RolesUpdate = "Security.Roles.Update";
        public const string RolesDelete = "Security.Roles.Delete";
    }

    public static class MasterData
    {
        public const string GeographyView = "MasterData.Geography.View";
        public const string GeographyCreate = "MasterData.Geography.Create";
        public const string GeographyUpdate = "MasterData.Geography.Update";
        public const string GeographyDelete = "MasterData.Geography.Delete";

        public const string WarehousesView = "MasterData.Warehouses.View";
        public const string WarehousesCreate = "MasterData.Warehouses.Create";
        public const string WarehousesUpdate = "MasterData.Warehouses.Update";
        public const string WarehousesDelete = "MasterData.Warehouses.Delete";
        public const string WarehousesAccessAll = "MasterData.Warehouses.AccessAll";

        public const string CatalogView = "MasterData.Catalog.View";
        public const string CatalogCreate = "MasterData.Catalog.Create";
        public const string CatalogUpdate = "MasterData.Catalog.Update";
        public const string CatalogDelete = "MasterData.Catalog.Delete";

        public const string PartnersView = "MasterData.Partners.View";
        public const string PartnersCreate = "MasterData.Partners.Create";
        public const string PartnersUpdate = "MasterData.Partners.Update";
        public const string PartnersDelete = "MasterData.Partners.Delete";

        public const string Export = "MasterData.Export";
        public const string Print = "MasterData.Print";
    }

    public static class Employees
    {
        public const string View = "MasterData.Employees.View";
        public const string Create = "MasterData.Employees.Create";
        public const string Update = "MasterData.Employees.Update";
        public const string Delete = "MasterData.Employees.Delete";
    }

    public static class Vehicles
    {
        public const string View = "Vehicles.View";
        public const string Create = "Vehicles.Create";
        public const string Update = "Vehicles.Update";
        public const string Delete = "Vehicles.Delete";
        public const string Approve = "Vehicles.Approve";
        public const string Cancel = "Vehicles.Cancel";
        public const string Print = "Vehicles.Print";
        public const string Export = "Vehicles.Export";
    }

    public static class Inventory
    {
        public const string View = "Inventory.View";
        public const string Create = "Inventory.Create";
        public const string Update = "Inventory.Update";
        public const string Delete = "Inventory.Delete";
        public const string Approve = "Inventory.Approve";
        public const string Cancel = "Inventory.Cancel";
        public const string Print = "Inventory.Print";
        public const string Export = "Inventory.Export";
    }

    public static class Purchasing
    {
        public const string View = "Purchasing.View";
        public const string Create = "Purchasing.Create";
        public const string Update = "Purchasing.Update";
        public const string Delete = "Purchasing.Delete";
        public const string Approve = "Purchasing.Approve";
        public const string Cancel = "Purchasing.Cancel";
        public const string Print = "Purchasing.Print";
        public const string Export = "Purchasing.Export";
    }

    public static class Sales
    {
        public const string View = "Sales.View";
        public const string Create = "Sales.Create";
        public const string Update = "Sales.Update";
        public const string Delete = "Sales.Delete";
        public const string Approve = "Sales.Approve";
        public const string Cancel = "Sales.Cancel";
        public const string Print = "Sales.Print";
        public const string Export = "Sales.Export";
    }

    public static class Treasury
    {
        public const string View = "Treasury.View";
        public const string Create = "Treasury.Create";
        public const string Update = "Treasury.Update";
        public const string Delete = "Treasury.Delete";
        public const string Approve = "Treasury.Approve";
        public const string Cancel = "Treasury.Cancel";
        public const string Print = "Treasury.Print";
        public const string Export = "Treasury.Export";
    }

    public static class Expenses
    {
        public const string View = "Expenses.View";
        public const string Create = "Expenses.Create";
        public const string Update = "Expenses.Update";
        public const string Delete = "Expenses.Delete";
        public const string Approve = "Expenses.Approve";
        public const string Cancel = "Expenses.Cancel";
        public const string Print = "Expenses.Print";
        public const string Export = "Expenses.Export";
    }

    public static class Reports
    {
        public const string View = "Reports.View";
        public const string Print = "Reports.Print";
        public const string Export = "Reports.Export";
    }

    public static class SystemAdmin
    {
        public const string SettingsManage = "System.Settings.Manage";
        public const string AuditLogView = "System.AuditLog.View";
        public const string BackupManage = "System.Backup.Manage";
        public const string BackupRestore = "System.Backup.Restore";
        public const string FiscalYearClose = "System.FiscalYear.Close";
        public const string DocumentNumberingManage = "System.DocumentNumbering.Manage";
    }

    public static class DataImport
    {
        public const string View = "Import.View";
        public const string Execute = "Import.Execute";
    }

    public static IReadOnlyList<PermissionDefinitionDto> Catalog { get; } = BuildCatalog();

    public static IReadOnlyList<string> All { get; } = Catalog.Select(p => p.Code).ToArray();

    public static IReadOnlySet<string> AllSet { get; } = new HashSet<string>(All, StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<PermissionDefinitionDto> BuildCatalog()
    {
        var list = new List<PermissionDefinitionDto>();

        void AddCrud(string modKey, string modAr, string modEn, string view, string create, string update, string delete)
        {
            list.Add(new(view, modKey, modAr, modEn, "view", "عرض", "View"));
            list.Add(new(create, modKey, modAr, modEn, "create", "إنشاء", "Create"));
            list.Add(new(update, modKey, modAr, modEn, "update", "تعديل", "Update"));
            list.Add(new(delete, modKey, modAr, modEn, "delete", "حذف", "Delete"));
        }

        void AddFullDoc(string modKey, string modAr, string modEn, string view, string create, string update, string delete, string approve, string cancel, string print, string export)
        {
            AddCrud(modKey, modAr, modEn, view, create, update, delete);
            list.Add(new(approve, modKey, modAr, modEn, "approve", "اعتماد", "Approve"));
            list.Add(new(cancel, modKey, modAr, modEn, "cancel", "إلغاء", "Cancel"));
            list.Add(new(print, modKey, modAr, modEn, "print", "طباعة", "Print"));
            list.Add(new(export, modKey, modAr, modEn, "export", "تصدير", "Export"));
        }

        AddCrud("users", "المستخدمون", "Users", Security.UsersView, Security.UsersCreate, Security.UsersUpdate, Security.UsersDelete);
        AddCrud("roles", "الأدوار والصلاحيات", "Roles & Permissions", Security.RolesView, Security.RolesCreate, Security.RolesUpdate, Security.RolesDelete);

        AddCrud("geography", "المناطق الجغرافية", "Geography", MasterData.GeographyView, MasterData.GeographyCreate, MasterData.GeographyUpdate, MasterData.GeographyDelete);

        AddCrud("warehouses", "المستودعات", "Warehouses", MasterData.WarehousesView, MasterData.WarehousesCreate, MasterData.WarehousesUpdate, MasterData.WarehousesDelete);
        list.Add(new(MasterData.WarehousesAccessAll, "warehouses", "المستودعات", "Warehouses", "accessAll", "الوصول لجميع المستودعات", "Access All Warehouses"));

        AddCrud("catalog", "الأصناف والمنتجات", "Catalog & Products", MasterData.CatalogView, MasterData.CatalogCreate, MasterData.CatalogUpdate, MasterData.CatalogDelete);
        AddCrud("partners", "العملاء والموردين", "Customers & Suppliers", MasterData.PartnersView, MasterData.PartnersCreate, MasterData.PartnersUpdate, MasterData.PartnersDelete);
        AddCrud("employees", "الموظفون", "Employees", Employees.View, Employees.Create, Employees.Update, Employees.Delete);

        list.Add(new(MasterData.Print, "masterExport", "تقارير البيانات الأساسية", "Master Data Output", "print", "طباعة", "Print"));
        list.Add(new(MasterData.Export, "masterExport", "تقارير البيانات الأساسية", "Master Data Output", "export", "تصدير", "Export"));

        AddFullDoc("inventory", "المخزون", "Inventory", Inventory.View, Inventory.Create, Inventory.Update, Inventory.Delete, Inventory.Approve, Inventory.Cancel, Inventory.Print, Inventory.Export);
        AddFullDoc("purchasing", "المشتريات", "Purchasing", Purchasing.View, Purchasing.Create, Purchasing.Update, Purchasing.Delete, Purchasing.Approve, Purchasing.Cancel, Purchasing.Print, Purchasing.Export);
        AddFullDoc("sales", "المبيعات", "Sales", Sales.View, Sales.Create, Sales.Update, Sales.Delete, Sales.Approve, Sales.Cancel, Sales.Print, Sales.Export);
        AddFullDoc("treasury", "الخزينة والبنوك", "Treasury & Banking", Treasury.View, Treasury.Create, Treasury.Update, Treasury.Delete, Treasury.Approve, Treasury.Cancel, Treasury.Print, Treasury.Export);
        AddFullDoc("expenses", "إدارة المصروفات", "Expense Management", Expenses.View, Expenses.Create, Expenses.Update, Expenses.Delete, Expenses.Approve, Expenses.Cancel, Expenses.Print, Expenses.Export);
        AddFullDoc("vehicles", "إدارة المركبات والعهد الأسبوعية", "Vehicles & Custody", Vehicles.View, Vehicles.Create, Vehicles.Update, Vehicles.Delete, Vehicles.Approve, Vehicles.Cancel, Vehicles.Print, Vehicles.Export);

        list.Add(new(Reports.View, "reports", "التقارير والتحليلات", "Reports & Analytics", "view", "عرض", "View"));
        list.Add(new(Reports.Print, "reports", "التقارير والتحليلات", "Reports & Analytics", "print", "طباعة", "Print"));
        list.Add(new(Reports.Export, "reports", "التقارير والتحليلات", "Reports & Analytics", "export", "تصدير", "Export"));

        list.Add(new(SystemAdmin.SettingsManage, "system", "إدارة النظام", "System Administration", "manage", "إدارة الإعدادات", "Manage Settings"));
        list.Add(new(SystemAdmin.AuditLogView, "system", "إدارة النظام", "System Administration", "audit", "سجل التدقيق", "View Audit Log"));
        list.Add(new(SystemAdmin.BackupManage, "system", "إدارة النظام", "System Administration", "backup", "النسخ الاحتياطي", "Backup Database"));
        list.Add(new(SystemAdmin.BackupRestore, "system", "إدارة النظام", "System Administration", "restore", "استعادة النسخة الاحتياطية", "Restore Database"));
        list.Add(new(SystemAdmin.FiscalYearClose, "system", "إدارة النظام", "System Administration", "fiscalClose", "إغلاق السنة المالية", "Close Financial Year"));
        list.Add(new(SystemAdmin.DocumentNumberingManage, "system", "إدارة النظام", "System Administration", "numbering", "إدارة تسلسل المستندات", "Document Numbering"));

        list.Add(new(DataImport.View, "import", "استيراد البيانات والأرصدة", "Data Import & Balances", "view", "عرض", "View"));
        list.Add(new(DataImport.Execute, "import", "استيراد البيانات والأرصدة", "Data Import & Balances", "execute", "تنفيذ الاستيراد", "Execute Import"));

        return list;
    }
}
