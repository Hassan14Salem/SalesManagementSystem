using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Abstractions.Inventory;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Application.Modules.Analytics;
using SalesSystem.Application.Modules.Auth;
using SalesSystem.Application.Modules.Expenses;
using SalesSystem.Application.Modules.Financial;
using SalesSystem.Application.Modules.Import;
using SalesSystem.Application.Modules.Inventory;
using SalesSystem.Application.Modules.MasterData.Catalog;
using SalesSystem.Application.Modules.MasterData.Employees;
using SalesSystem.Application.Modules.MasterData.Geography;
using SalesSystem.Application.Modules.MasterData.Partners;
using SalesSystem.Application.Modules.MasterData.Warehouses;
using SalesSystem.Application.Modules.Notifications;
using SalesSystem.Application.Modules.OpeningBalances;
using SalesSystem.Application.Modules.Purchasing;
using SalesSystem.Application.Modules.Reports;
using SalesSystem.Application.Modules.Sales;
using SalesSystem.Application.Modules.Security;
using SalesSystem.Application.Modules.Settings;
using SalesSystem.Application.Modules.SystemOperations;
using SalesSystem.Application.Modules.Vehicles;

namespace SalesSystem.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<SystemSettingsService>();
        services.AddScoped<ISystemSettingsService>(sp => sp.GetRequiredService<SystemSettingsService>());
        services.AddScoped<ISystemSettingsAccessor>(sp => sp.GetRequiredService<SystemSettingsService>());

        services.AddScoped<IStockMovementService, StockMovementService>();
        services.AddScoped<IInventoryDocumentService, InventoryDocumentService>();
        services.AddScoped<IInventoryQueryService, InventoryQueryService>();
        services.AddScoped<IHistoricalFractionalStockCorrectionService, HistoricalFractionalStockCorrectionService>();

        services.AddScoped<ISupplierLedgerService, SupplierLedgerService>();
        services.AddScoped<IPurchaseInvoiceService, PurchaseInvoiceService>();
        services.AddScoped<IPurchaseReturnService, PurchaseReturnService>();
        services.AddScoped<ISupplierPaymentService, SupplierPaymentService>();

        services.AddScoped<ICustomerLedgerService, CustomerLedgerService>();
        services.AddScoped<ISalesInvoiceService, SalesInvoiceService>();
        services.AddScoped<ISalesReturnService, SalesReturnService>();
        services.AddScoped<ISalesTargetService, SalesTargetService>();

        services.AddScoped<IFinancialAccountService, FinancialAccountService>();
        services.AddScoped<IAccountStatementService, AccountStatementService>();
        services.AddScoped<IFinancialPostingService, FinancialPostingService>();
        services.AddScoped<IFinancialVoucherService, FinancialVoucherService>();
        services.AddScoped<ICompensationReadService, CompensationReadService>();

        services.AddScoped<IExpenseCategoryService, ExpenseCategoryService>();
        services.AddScoped<IExpenseService, ExpenseService>();

        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<IVehicleService, VehicleService>();
        services.AddScoped<IVehicleExpenseService, VehicleExpenseService>();
        services.AddScoped<IVehicleCustodyService, VehicleCustodyService>();
        services.AddScoped<IVehicleReportService, VehicleReportService>();

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ICountryService, CountryService>();
        services.AddScoped<ICityService, CityService>();
        services.AddScoped<IAreaService, AreaService>();
        services.AddScoped<ISalesRepresentativeService, SalesRepresentativeService>();
        services.AddScoped<IWarehouseService, WarehouseService>();
        services.AddScoped<IProductCategoryService, ProductCategoryService>();
        services.AddScoped<IUnitService, UnitService>();
        services.AddScoped<IProductService, ProductService>();
        services.AddScoped<IProductBatchService, ProductBatchService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ISupplierService, SupplierService>();

        services.AddScoped<IDataImportService, DataImportService>();
        services.AddScoped<IOpeningBalanceService, OpeningBalanceService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<INotificationService, NotificationService>();

        services.AddScoped<IDocumentNumberingService, DocumentNumberingService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IDatabaseBackupService, DatabaseBackupService>();
        services.AddScoped<IFinancialClosingService, FinancialClosingService>();

        return services;
    }
}
