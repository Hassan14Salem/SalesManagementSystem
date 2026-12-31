using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Api.Services;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Infrastructure.Persistence;

namespace SalesSystem.Api.Middleware;

/// <summary>
/// Hydrates authoritative role permissions and warehouse access from SQL Server per authenticated request,
/// ensuring role edits, permission revocations, warehouse assignments, and deactivations take effect immediately.
/// </summary>
public sealed class UserAuthorizationMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db)
    {
        if (context.User.Identity?.IsAuthenticated == true &&
            int.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            var userInfo = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new
                {
                    u.Id,
                    u.Username,
                    u.IsActive,
                    RoleNameEn = u.Role.NameEn,
                    RoleIsActive = u.Role.IsActive,
                    Permissions = u.Role.Permissions.Select(p => p.PermissionCode).ToList(),
                    ExplicitWarehouses = u.WarehouseAccesses.Select(w => w.WarehouseId).ToList(),
                    CarWarehouseId = u.SalesRepresentative != null && u.SalesRepresentative.DedicatedWarehouse != null
                        ? (int?)u.SalesRepresentative.DedicatedWarehouse.Id
                        : null
                })
                .FirstOrDefaultAsync(context.RequestAborted);

            if (userInfo is null || !userInfo.IsActive || !userInfo.RoleIsActive)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(JsonSerializer.Serialize(new ApiError(
                    "Auth.SessionRevoked",
                    "User account or role is inactive.",
                    ErrorType.Unauthorized,
                    context.TraceIdentifier), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
                return;
            }

            var warehouses = new HashSet<int>(userInfo.ExplicitWarehouses);
            if (userInfo.CarWarehouseId.HasValue)
                warehouses.Add(userInfo.CarWarehouseId.Value);

            context.Items[HttpCurrentUserService.ResolvedUserItemKey] = new ResolvedUserContext(
                userInfo.Id,
                userInfo.Username,
                userInfo.RoleNameEn,
                true,
                new HashSet<string>(userInfo.Permissions, StringComparer.OrdinalIgnoreCase),
                warehouses);
        }

        await next(context);
    }
}
