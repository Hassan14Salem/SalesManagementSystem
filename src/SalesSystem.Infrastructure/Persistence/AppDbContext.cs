using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Domain.Common;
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

namespace SalesSystem.Infrastructure.Persistence;

public sealed class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime) : DbContext(options), IApplicationDbContext
{
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<UserWarehouseAccess> UserWarehouseAccesses => Set<UserWarehouseAccess>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<Country> Countries => Set<Country>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<SalesRepresentative> SalesRepresentatives => Set<SalesRepresentative>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
    public DbSet<ProductBatch> ProductBatches => Set<ProductBatch>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerSalesRepresentativeAssignment> CustomerSalesRepresentativeAssignments => Set<CustomerSalesRepresentativeAssignment>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<InventoryDocument> InventoryDocuments => Set<InventoryDocument>();
    public DbSet<InventoryDocumentLine> InventoryDocumentLines => Set<InventoryDocumentLine>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<ProductCost> ProductCosts => Set<ProductCost>();
    public DbSet<WarehouseProductCost> WarehouseProductCosts => Set<WarehouseProductCost>();
    public DbSet<StockTransaction> StockTransactions => Set<StockTransaction>();

    public DbSet<PurchaseInvoice> PurchaseInvoices => Set<PurchaseInvoice>();
    public DbSet<PurchaseInvoiceLine> PurchaseInvoiceLines => Set<PurchaseInvoiceLine>();
    public DbSet<PurchaseInvoiceExpense> PurchaseInvoiceExpenses => Set<PurchaseInvoiceExpense>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<SupplierBalance> SupplierBalances => Set<SupplierBalance>();
    public DbSet<SupplierTransaction> SupplierTransactions => Set<SupplierTransaction>();

    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();
    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();
    public DbSet<SalesInvoiceExpense> SalesInvoiceExpenses => Set<SalesInvoiceExpense>();
    public DbSet<SalesReturn> SalesReturns => Set<SalesReturn>();
    public DbSet<SalesReturnLine> SalesReturnLines => Set<SalesReturnLine>();
    public DbSet<CustomerBalance> CustomerBalances => Set<CustomerBalance>();
    public DbSet<CustomerTransaction> CustomerTransactions => Set<CustomerTransaction>();

    public DbSet<CashTreasury> CashTreasuries => Set<CashTreasury>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<FinancialVoucher> FinancialVouchers => Set<FinancialVoucher>();
    public DbSet<FinancialTransaction> FinancialTransactions => Set<FinancialTransaction>();

    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<DataImportJob> DataImportJobs => Set<DataImportJob>();

    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<NotificationUserRead> NotificationUserReads => Set<NotificationUserRead>();

    public DbSet<DocumentSequence> DocumentSequences => Set<DocumentSequence>();
    public DbSet<DatabaseBackupRecord> DatabaseBackupRecords => Set<DatabaseBackupRecord>();
    public DbSet<FinancialPeriod> FinancialPeriods => Set<FinancialPeriod>();

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleAssignment> VehicleAssignments => Set<VehicleAssignment>();
    public DbSet<VehicleExpense> VehicleExpenses => Set<VehicleExpense>();
    public DbSet<VehicleWeeklyCustody> VehicleWeeklyCustodies => Set<VehicleWeeklyCustody>();
    public DbSet<VehicleCustodyHandover> VehicleCustodyHandovers => Set<VehicleCustodyHandover>();
    public DbSet<VehicleOdometerLog> VehicleOdometerLogs => Set<VehicleOdometerLog>();

    public DbSet<SalesRepresentativeTarget> SalesRepresentativeTargets => Set<SalesRepresentativeTarget>();
    public DbSet<SalesRepresentativeSalary> SalesRepresentativeSalaries => Set<SalesRepresentativeSalary>();
    public DbSet<EmployeeSalary> EmployeeSalaries => Set<EmployeeSalary>();
    public DbSet<SalesRepresentativeIncentive> SalesRepresentativeIncentives => Set<SalesRepresentativeIncentive>();
    public DbSet<EmployeeIncentive> EmployeeIncentives => Set<EmployeeIncentive>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public void SetOriginalRowVersion<TEntity>(TEntity entity, byte[] rowVersion) where TEntity : class
    {
        Entry(entity).Property(nameof(BaseEntity.RowVersion)).OriginalValue = rowVersion;
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = dateTime.UtcNow;
        var actor = currentUser.Username ?? "System";

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAtUtc = now;
                entry.Entity.CreatedBy = actor;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.UpdatedBy = actor;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    public async Task AcquireVehicleLockAsync(int vehicleId, CancellationToken cancellationToken = default)
    {
        if (Database.IsSqlServer() && Database.CurrentTransaction is not null)
        {
            await Database.ExecuteSqlInterpolatedAsync(
                $"SELECT Id FROM dbo.Vehicles WITH (UPDLOCK, ROWLOCK) WHERE Id = {vehicleId}",
                cancellationToken);
        }
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        var strategy = Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await Database.BeginTransactionAsync(cancellationToken);
            await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }
}
