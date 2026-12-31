using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Infrastructure.Services;

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

public sealed class AuditLogger(
    IApplicationDbContext db,
    ICurrentUserService currentUser,
    IDateTimeProvider dateTime) : IAuditLogger
{
    public async Task LogAsync(
        string action,
        string entityName,
        string entityId,
        object? oldValues,
        object? newValues,
        CancellationToken cancellationToken = default)
    {
        var entry = new AuditLog
        {
            UserId = currentUser.UserId,
            Username = currentUser.Username ?? "System",
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            OldValuesJson = oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            NewValuesJson = newValues is null ? null : JsonSerializer.Serialize(newValues),
            CorrelationId = currentUser.CorrelationId,
            TimestampUtc = dateTime.UtcNow
        };

        db.AuditLogs.Add(entry);
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class MasterDataUsageGuard(IApplicationDbContext db) : IMasterDataUsageGuard
{
    public async Task<bool> WarehouseHasTransactionsAsync(int warehouseId, CancellationToken cancellationToken = default) =>
        await db.StockTransactions.AnyAsync(t => t.WarehouseId == warehouseId, cancellationToken) ||
        await db.InventoryDocuments.AnyAsync(d => d.WarehouseId == warehouseId || d.DestinationWarehouseId == warehouseId, cancellationToken) ||
        await db.PurchaseInvoices.AnyAsync(i => i.WarehouseId == warehouseId, cancellationToken) ||
        await db.PurchaseReturns.AnyAsync(r => r.WarehouseId == warehouseId, cancellationToken) ||
        await db.SalesInvoices.AnyAsync(i => i.WarehouseId == warehouseId, cancellationToken) ||
        await db.SalesReturns.AnyAsync(r => r.WarehouseId == warehouseId, cancellationToken);

    public async Task<bool> ProductHasTransactionsAsync(int productId, CancellationToken cancellationToken = default) =>
        await db.StockTransactions.AnyAsync(t => t.ProductId == productId, cancellationToken) ||
        await db.InventoryDocumentLines.AnyAsync(l => l.ProductId == productId, cancellationToken) ||
        await db.PurchaseInvoiceLines.AnyAsync(l => l.ProductId == productId, cancellationToken) ||
        await db.PurchaseReturnLines.AnyAsync(l => l.ProductId == productId, cancellationToken) ||
        await db.SalesInvoiceLines.AnyAsync(l => l.ProductId == productId, cancellationToken) ||
        await db.SalesReturnLines.AnyAsync(l => l.ProductId == productId, cancellationToken);

    public async Task<bool> ProductBatchHasTransactionsAsync(int batchId, CancellationToken cancellationToken = default) =>
        await db.StockTransactions.AnyAsync(t => t.ProductBatchId == batchId, cancellationToken) ||
        await db.InventoryDocumentLines.AnyAsync(l => l.ProductBatchId == batchId, cancellationToken) ||
        await db.PurchaseInvoiceLines.AnyAsync(l => l.ProductBatchId == batchId, cancellationToken) ||
        await db.PurchaseReturnLines.AnyAsync(l => l.ProductBatchId == batchId, cancellationToken) ||
        await db.SalesInvoiceLines.AnyAsync(l => l.ProductBatchId == batchId, cancellationToken) ||
        await db.SalesReturnLines.AnyAsync(l => l.ProductBatchId == batchId, cancellationToken);

    public async Task<bool> CustomerHasTransactionsAsync(int customerId, CancellationToken cancellationToken = default) =>
        await db.SalesInvoices.AnyAsync(i => i.CustomerId == customerId, cancellationToken) ||
        await db.SalesReturns.AnyAsync(r => r.CustomerId == customerId, cancellationToken) ||
        await db.CustomerTransactions.AnyAsync(t => t.CustomerId == customerId, cancellationToken) ||
        await db.FinancialVouchers.AnyAsync(v => v.CustomerId == customerId, cancellationToken);

    public async Task<bool> SupplierHasTransactionsAsync(int supplierId, CancellationToken cancellationToken = default) =>
        await db.PurchaseInvoices.AnyAsync(i => i.SupplierId == supplierId, cancellationToken)
        || await db.PurchaseReturns.AnyAsync(r => r.SupplierId == supplierId, cancellationToken)
        || await db.SupplierPayments.AnyAsync(p => p.SupplierId == supplierId, cancellationToken)
        || await db.SupplierTransactions.AnyAsync(t => t.SupplierId == supplierId, cancellationToken)
        || await db.FinancialVouchers.AnyAsync(v => v.SupplierId == supplierId, cancellationToken);

    public async Task<bool> BankAccountHasTransactionsAsync(int bankAccountId, CancellationToken cancellationToken = default) =>
        await db.FinancialTransactions.AnyAsync(t => t.BankAccountId == bankAccountId, cancellationToken) ||
        await db.FinancialVouchers.AnyAsync(v => v.BankAccountId == bankAccountId || v.DestinationBankAccountId == bankAccountId, cancellationToken) ||
        await db.SalesInvoices.AnyAsync(i => i.BankAccountId == bankAccountId, cancellationToken) ||
        await db.PurchaseInvoices.AnyAsync(i => i.BankAccountId == bankAccountId, cancellationToken) ||
        await db.SupplierPayments.AnyAsync(p => p.BankAccountId == bankAccountId, cancellationToken) ||
        await db.Expenses.AnyAsync(e => e.BankAccountId == bankAccountId, cancellationToken);

    public async Task<bool> ExpenseCategoryHasTransactionsAsync(int categoryId, CancellationToken cancellationToken = default) =>
        await db.Expenses.AnyAsync(e => e.ExpenseCategoryId == categoryId, cancellationToken);
}
