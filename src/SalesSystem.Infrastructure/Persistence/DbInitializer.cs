using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Domain.Entities.Expenses;
using SalesSystem.Domain.Entities.Financial;
using SalesSystem.Domain.Entities.Security;
using SalesSystem.Domain.Entities.Settings;

namespace SalesSystem.Infrastructure.Persistence;

public static class DbInitializer
{
    public static async Task InitializeAsync(
        IServiceProvider serviceProvider,
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        await db.Database.MigrateAsync(cancellationToken);

        if (!await db.SystemSettings.AnyAsync(cancellationToken))
        {
            db.SystemSettings.Add(SystemSetting.CreateDefault(DateTime.UtcNow.Year));
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.CashTreasuries.AnyAsync(cancellationToken))
        {
            db.CashTreasuries.Add(CashTreasury.CreateDefault());
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.ExpenseCategories.AnyAsync(cancellationToken))
        {
            db.ExpenseCategories.AddRange(
                new ExpenseCategory { Code = "EXP-RENT", NameAr = "إيجارات", NameEn = "Rent", IsActive = true },
                new ExpenseCategory { Code = "EXP-SAL", NameAr = "رواتب وأجور", NameEn = "Salaries", IsActive = true },
                new ExpenseCategory { Code = "EXP-ELEC", NameAr = "كهرباء", NameEn = "Electricity", IsActive = true },
                new ExpenseCategory { Code = "EXP-WAT", NameAr = "مياه", NameEn = "Water", IsActive = true },
                new ExpenseCategory { Code = "EXP-FUEL", NameAr = "وقود", NameEn = "Fuel", IsActive = true },
                new ExpenseCategory { Code = "EXP-VEH", NameAr = "صيانة سيارات", NameEn = "Vehicle Maintenance", IsActive = true },
                new ExpenseCategory { Code = "EXP-ADM", NameAr = "مصروفات إدارية", NameEn = "Administrative Expenses", IsActive = true });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.Roles.AnyAsync(cancellationToken))
        {
            var adminRole = new Role
            {
                NameAr = "مدير النظام",
                NameEn = "Admin",
                Description = "Full unrestricted access to all system modules and warehouses.",
                IsSystemRole = true,
                IsActive = true,
                Permissions = Permissions.All.Select(p => new RolePermission { PermissionCode = p }).ToList()
            };

            var keeperRole = new Role
            {
                NameAr = "أمين مستودع",
                NameEn = "Warehouse Keeper",
                Description = "Manages stock operations for assigned warehouses.",
                IsSystemRole = false,
                IsActive = true,
                Permissions =
                [
                    new() { PermissionCode = Permissions.MasterData.CatalogView },
                    new() { PermissionCode = Permissions.MasterData.WarehousesView },
                    new() { PermissionCode = Permissions.Inventory.View },
                    new() { PermissionCode = Permissions.Inventory.Create },
                    new() { PermissionCode = Permissions.Inventory.Update },
                    new() { PermissionCode = Permissions.Inventory.Approve },
                    new() { PermissionCode = Permissions.Inventory.Print },
                    new() { PermissionCode = Permissions.Inventory.Export }
                ]
            };

            var salesRepRole = new Role
            {
                NameAr = "مندوب مبيعات",
                NameEn = "Sales Representative",
                Description = "Issues sales invoices and views assigned car or main warehouse.",
                IsSystemRole = false,
                IsActive = true,
                Permissions =
                [
                    new() { PermissionCode = Permissions.MasterData.CatalogView },
                    new() { PermissionCode = Permissions.MasterData.WarehousesView },
                    new() { PermissionCode = Permissions.MasterData.PartnersView },
                    new() { PermissionCode = Permissions.MasterData.PartnersCreate },
                    new() { PermissionCode = Permissions.Sales.View },
                    new() { PermissionCode = Permissions.Sales.Create },
                    new() { PermissionCode = Permissions.Sales.Print }
                ]
            };

            var accountantRole = new Role
            {
                NameAr = "محاسب",
                NameEn = "Accountant",
                Description = "Manages financial operations, approvals, and reports.",
                IsSystemRole = false,
                IsActive = true,
                Permissions =
                [
                    new() { PermissionCode = Permissions.MasterData.CatalogView },
                    new() { PermissionCode = Permissions.MasterData.PartnersView },
                    new() { PermissionCode = Permissions.MasterData.WarehousesView },
                    new() { PermissionCode = Permissions.MasterData.WarehousesAccessAll },
                    new() { PermissionCode = Permissions.MasterData.Export },
                    new() { PermissionCode = Permissions.Purchasing.View },
                    new() { PermissionCode = Permissions.Purchasing.Approve },
                    new() { PermissionCode = Permissions.Sales.View },
                    new() { PermissionCode = Permissions.Sales.Approve },
                    new() { PermissionCode = Permissions.Treasury.View },
                    new() { PermissionCode = Permissions.Treasury.Create },
                    new() { PermissionCode = Permissions.Treasury.Approve },
                    new() { PermissionCode = Permissions.Treasury.Print },
                    new() { PermissionCode = Permissions.Treasury.Export },
                    new() { PermissionCode = Permissions.Expenses.View },
                    new() { PermissionCode = Permissions.Expenses.Create },
                    new() { PermissionCode = Permissions.Expenses.Update },
                    new() { PermissionCode = Permissions.Expenses.Approve },
                    new() { PermissionCode = Permissions.Expenses.Print },
                    new() { PermissionCode = Permissions.Expenses.Export },
                    new() { PermissionCode = Permissions.Employees.View },
                    new() { PermissionCode = Permissions.Vehicles.View },
                    new() { PermissionCode = Permissions.Vehicles.Create },
                    new() { PermissionCode = Permissions.Vehicles.Update },
                    new() { PermissionCode = Permissions.Vehicles.Approve },
                    new() { PermissionCode = Permissions.Vehicles.Print },
                    new() { PermissionCode = Permissions.Vehicles.Export },
                    new() { PermissionCode = Permissions.Reports.View },
                    new() { PermissionCode = Permissions.Reports.Print },
                    new() { PermissionCode = Permissions.Reports.Export }
                ]
            };

            db.Roles.AddRange(adminRole, keeperRole, salesRepRole, accountantRole);
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            var adminRole = await db.Roles
                .Include(r => r.Permissions)
                .FirstOrDefaultAsync(r => r.IsSystemRole || r.NameEn == "Admin", cancellationToken);

            if (adminRole != null)
            {
                var existingCodes = adminRole.Permissions.Select(p => p.PermissionCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var missingCodes = Permissions.All.Where(code => !existingCodes.Contains(code)).ToList();
                if (missingCodes.Count > 0)
                {
                    foreach (var code in missingCodes)
                    {
                        adminRole.Permissions.Add(new RolePermission { RoleId = adminRole.Id, PermissionCode = code });
                    }
                    await db.SaveChangesAsync(cancellationToken);
                }
            }
        }

        if (!await db.Users.AnyAsync(cancellationToken))
        {
            var adminRoleId = await db.Roles
                .Where(r => r.NameEn == "Admin")
                .Select(r => r.Id)
                .FirstAsync(cancellationToken);

            var adminUsername = configuration["BootstrapAdmin:Username"] ?? "admin";
            var adminPassword = configuration["BootstrapAdmin:Password"] ?? "Admin@12345";

            var admin = new AppUser
            {
                Username = adminUsername,
                FullNameAr = "مدير النظام",
                FullNameEn = "System Administrator",
                PasswordHash = passwordHasher.HashPassword(adminPassword),
                RoleId = adminRoleId,
                IsActive = true
            };

            db.Users.Add(admin);
            await db.SaveChangesAsync(cancellationToken);
        }

        // Initialize company-wide ProductCost records for any existing products that do not have one yet
        var existingProducts = await db.Products.Select(p => p.Id).ToListAsync(cancellationToken);
        if (existingProducts.Count > 0)
        {
            var existingCostProductIds = (await db.ProductCosts.Select(c => c.ProductId).ToListAsync(cancellationToken)).ToHashSet();
            var missingProductIds = existingProducts.Where(id => !existingCostProductIds.Contains(id)).ToList();

            if (missingProductIds.Count > 0)
            {
                var warehouseCosts = await db.WarehouseProductCosts
                    .Where(c => missingProductIds.Contains(c.ProductId))
                    .ToListAsync(cancellationToken);

                foreach (var productId in missingProductIds)
                {
                    var whItems = warehouseCosts.Where(c => c.ProductId == productId).ToList();
                    var totalQty = whItems.Sum(c => c.TotalQuantityOnHand);
                    var totalVal = whItems.Sum(c => c.TotalQuantityOnHand * c.AverageCost);
                    var avgCost = totalQty > 0m
                        ? decimal.Round(totalVal / totalQty, 4, MidpointRounding.AwayFromZero)
                        : (whItems.FirstOrDefault(c => c.AverageCost > 0m)?.AverageCost ?? 0m);

                    db.ProductCosts.Add(new Domain.Entities.Inventory.ProductCost
                    {
                        ProductId = productId,
                        TotalQuantityOnHand = totalQty,
                        AverageCost = avgCost
                    });

                    // Synchronize warehouse product costs with company average cost
                    foreach (var whItem in whItems)
                    {
                        whItem.AverageCost = avgCost;
                    }
                }

                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
