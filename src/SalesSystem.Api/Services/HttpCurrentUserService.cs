using System.Security.Claims;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;

namespace SalesSystem.Api.Services;

public sealed record ResolvedUserContext(
    int UserId,
    string Username,
    string RoleNameEn,
    bool IsActive,
    IReadOnlySet<string> Permissions,
    IReadOnlySet<int> AllowedWarehouseIds);

public sealed class HttpCurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    public const string ResolvedUserItemKey = "__ResolvedUserContext";

    private HttpContext? Context => httpContextAccessor.HttpContext;
    private ResolvedUserContext? Resolved => Context?.Items[ResolvedUserItemKey] as ResolvedUserContext;
    private ClaimsPrincipal? Principal => Context?.User;

    public bool IsAuthenticated => Resolved is { IsActive: true } || (Principal?.Identity?.IsAuthenticated == true && Resolved is null);

    public int? UserId => Resolved?.UserId ?? (int.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null);

    public string? Username => Resolved?.Username ?? Principal?.FindFirstValue(ClaimTypes.Name);

    public string? Role => Resolved?.RoleNameEn ?? Principal?.FindFirstValue(ClaimTypes.Role);

    public string? CorrelationId => Context?.TraceIdentifier;

    public bool IsAdmin => string.Equals(Role, "Admin", StringComparison.OrdinalIgnoreCase);

    public bool CanAccessAllWarehouses => IsAdmin || HasPermission(Permissions.MasterData.WarehousesAccessAll);

    public bool HasPermission(string permissionCode) =>
        IsAdmin || (Resolved?.Permissions.Contains(permissionCode)
                    ?? Principal?.Claims.Any(c => c.Type == "perm" && c.Value == permissionCode)
                    ?? false);

    public bool CanAccessWarehouse(int warehouseId) =>
        CanAccessAllWarehouses || (Resolved?.AllowedWarehouseIds.Contains(warehouseId)
                                   ?? Principal?.Claims.Any(c => c.Type == "wh" && int.TryParse(c.Value, out var id) && id == warehouseId)
                                   ?? false);

    public IReadOnlyCollection<int> AllowedWarehouseIds =>
        Resolved?.AllowedWarehouseIds.ToArray()
        ?? Principal?.Claims
            .Where(c => c.Type == "wh")
            .Select(c => int.TryParse(c.Value, out var id) ? id : (int?)null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToArray()
        ?? [];
}
