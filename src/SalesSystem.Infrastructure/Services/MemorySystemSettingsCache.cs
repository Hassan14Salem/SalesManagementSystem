using Microsoft.Extensions.Caching.Memory;
using SalesSystem.Application.Abstractions.Settings;
using SalesSystem.Contracts.Settings;

namespace SalesSystem.Infrastructure.Services;

public sealed class MemorySystemSettingsCache(IMemoryCache memoryCache) : ISystemSettingsCache
{
    private const string CacheKey = "SystemSettings:RuntimeSnapshot";

    public RuntimeSettingsDto? Get() =>
        memoryCache.TryGetValue(CacheKey, out RuntimeSettingsDto? cached) ? cached : null;

    public void Set(RuntimeSettingsDto settings)
    {
        memoryCache.Set(CacheKey, settings, TimeSpan.FromMinutes(10));
    }

    public void Invalidate()
    {
        memoryCache.Remove(CacheKey);
    }
}
