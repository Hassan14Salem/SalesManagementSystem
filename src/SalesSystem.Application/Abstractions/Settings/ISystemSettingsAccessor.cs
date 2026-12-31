using SalesSystem.Contracts.Settings;

namespace SalesSystem.Application.Abstractions.Settings;

/// <summary>
/// Centralized read-only settings provider shared across all business modules (Sales, Purchasing, Inventory, Reports, Exports).
/// Eliminates duplicate settings storage and guarantees consistent tax, currency, financial year, and inventory policies.
/// </summary>
public interface ISystemSettingsAccessor
{
    Task<RuntimeSettingsDto> GetRuntimeSettingsAsync(CancellationToken ct = default);

    Task<FinancialYearPeriodDto> GetActiveFinancialYearPeriodAsync(CancellationToken ct = default);
}

/// <summary>
/// Abstraction for caching centralized runtime settings with explicit invalidation on settings update.
/// </summary>
public interface ISystemSettingsCache
{
    RuntimeSettingsDto? Get();
    void Set(RuntimeSettingsDto settings);
    void Invalidate();
}
