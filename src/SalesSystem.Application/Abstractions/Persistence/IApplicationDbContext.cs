using Microsoft.EntityFrameworkCore;
using SalesSystem.Domain.Entities.Expenses;
using SalesSystem.Domain.Entities.Financial;
using SalesSystem.Domain.Entities.Import;
using SalesSystem.Domain.Entities.Inventory;
using SalesSystem.Domain.Entities.MasterData;
using SalesSystem.Domain.Entities.Notifications;
using SalesSystem.Domain.Entities.Purchasing;
using SalesSystem.Domain.Entities.Sales;
using SalesSystem.Domain.Entities.Security;
using SalesSystem.Domain.Entities.Settings;
using SalesSystem.Domain.Entities.SystemOperations;
using SalesSystem.Domain.Entities.Vehicles;

namespace SalesSystem.Application.Abstractions.Persistence;

public interface IApplicationDbContext
{
    DbSet<SystemSetting> SystemSettings { get; }
    DbSet<Role> Roles { get; }
    DbSet<RolePermission> RolePermissions { get; }
    DbSet<AppUser> Users { get; }
    DbSet<UserWarehouseAccess> UserWarehouseAccesses { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<AuditLog> AuditLogs { get; }

    DbSet<Country> Countries { get; }
    DbSet<City> Cities { get; }
    DbSet<Area> Areas { get; }
    DbSet<SalesRepresentative> SalesRepresentatives { get; }
    DbSet<Warehouse> Warehouses { get; }
    DbSet<ProductCategory> ProductCategories { get; }
    DbSet<Unit> Units { get; }
    DbSet<Product> Products { get; }
    DbSet<ProductUnit> ProductUnits { get; }
    DbSet<ProductBatch> ProductBatches { get; }
    DbSet<Customer> Customers { get; }
    DbSet<CustomerSalesRepresentativeAssignment> CustomerSalesRepresentativeAssignments { get; }
    DbSet<Supplier> Suppliers { get; }

    DbSet<InventoryDocument> InventoryDocuments { get; }
    DbSet<InventoryDocumentLine> InventoryDocumentLines { get; }
    DbSet<StockBalance> StockBalances { get; }
    DbSet<ProductCost> ProductCosts { get; }
    DbSet<WarehouseProductCost> WarehouseProductCosts { get; }
    DbSet<StockTransaction> StockTransactions { get; }

    DbSet<PurchaseInvoice> PurchaseInvoices { get; }
    DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines { get; }
    DbSet<PurchaseInvoiceExpense> PurchaseInvoiceExpenses { get; }
    DbSet<PurchaseReturn> PurchaseReturns { get; }
    DbSet<PurchaseReturnLine> PurchaseReturnLines { get; }
    DbSet<SupplierPayment> SupplierPayments { get; }
    DbSet<SupplierBalance> SupplierBalances { get; }
    DbSet<SupplierTransaction> SupplierTransactions { get; }

    DbSet<SalesInvoice> SalesInvoices { get; }
    DbSet<SalesInvoiceLine> SalesInvoiceLines { get; }
    DbSet<SalesInvoiceExpense> SalesInvoiceExpenses { get; }
    DbSet<SalesReturn> SalesReturns { get; }
    DbSet<SalesReturnLine> SalesReturnLines { get; }
    DbSet<CustomerBalance> CustomerBalances { get; }
    DbSet<CustomerTransaction> CustomerTransactions { get; }

    DbSet<CashTreasury> CashTreasuries { get; }
    DbSet<BankAccount> BankAccounts { get; }
    DbSet<FinancialVoucher> FinancialVouchers { get; }
    DbSet<FinancialTransaction> FinancialTransactions { get; }

    DbSet<ExpenseCategory> ExpenseCategories { get; }
    DbSet<Expense> Expenses { get; }

    DbSet<DataImportJob> DataImportJobs { get; }

    DbSet<AppNotification> Notifications { get; }
    DbSet<NotificationUserRead> NotificationUserReads { get; }

    DbSet<DocumentSequence> DocumentSequences { get; }
    DbSet<DatabaseBackupRecord> DatabaseBackupRecords { get; }
    DbSet<FinancialPeriod> FinancialPeriods { get; }

    DbSet<Employee> Employees { get; }
    DbSet<Vehicle> Vehicles { get; }
    DbSet<VehicleAssignment> VehicleAssignments { get; }
    DbSet<VehicleExpense> VehicleExpenses { get; }
    DbSet<VehicleWeeklyCustody> VehicleWeeklyCustodies { get; }
    DbSet<VehicleCustodyHandover> VehicleCustodyHandovers { get; }
    DbSet<VehicleOdometerLog> VehicleOdometerLogs { get; }

    DbSet<SalesRepresentativeTarget> SalesRepresentativeTargets { get; }
    DbSet<SalesRepresentativeSalary> SalesRepresentativeSalaries { get; }
    DbSet<EmployeeSalary> EmployeeSalaries { get; }
    DbSet<SalesRepresentativeIncentive> SalesRepresentativeIncentives { get; }
    DbSet<EmployeeIncentive> EmployeeIncentives { get; }

    void SetOriginalRowVersion<TEntity>(TEntity entity, byte[] rowVersion) where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    Task AcquireVehicleLockAsync(int vehicleId, CancellationToken cancellationToken = default);

    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default);
}
