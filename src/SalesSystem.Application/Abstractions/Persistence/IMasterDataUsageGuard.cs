namespace SalesSystem.Application.Abstractions.Persistence;

/// <summary>
/// Extension point for future transactional modules (Inventory, Sales, Purchasing)
/// to block deletion of Master Data records that have historical transactions.
/// </summary>
public interface IMasterDataUsageGuard
{
    Task<bool> WarehouseHasTransactionsAsync(int warehouseId, CancellationToken cancellationToken = default);
    Task<bool> ProductHasTransactionsAsync(int productId, CancellationToken cancellationToken = default);
    Task<bool> ProductBatchHasTransactionsAsync(int batchId, CancellationToken cancellationToken = default);
    Task<bool> CustomerHasTransactionsAsync(int customerId, CancellationToken cancellationToken = default);
    Task<bool> SupplierHasTransactionsAsync(int supplierId, CancellationToken cancellationToken = default);
    Task<bool> BankAccountHasTransactionsAsync(int bankAccountId, CancellationToken cancellationToken = default);
    Task<bool> ExpenseCategoryHasTransactionsAsync(int categoryId, CancellationToken cancellationToken = default);
}
