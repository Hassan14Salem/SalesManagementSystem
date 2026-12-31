namespace SalesSystem.Application.Abstractions.Security;

public interface ICurrentUserService
{
    int? UserId { get; }
    string? Username { get; }
    string? Role { get; }
    string? CorrelationId { get; }
    bool IsAuthenticated { get; }
    bool IsAdmin { get; }
    bool CanAccessAllWarehouses { get; }
    bool HasPermission(string permissionCode);
    bool CanAccessWarehouse(int warehouseId);
    IReadOnlyCollection<int> AllowedWarehouseIds { get; }
}

public interface IPasswordHasher
{
    string HashPassword(string password);
    bool VerifyPassword(string password, string passwordHash);
}

public interface IJwtTokenService
{
    (string Token, DateTimeOffset ExpiresAtUtc) GenerateAccessToken(
        int userId,
        string username,
        string role,
        IReadOnlyCollection<string> permissions,
        IReadOnlyCollection<int> allowedWarehouseIds);

    string GenerateRefreshToken();
    string HashRefreshToken(string refreshToken);
}

public interface IAuditLogger
{
    Task LogAsync(
        string action,
        string entityName,
        string entityId,
        object? oldValues,
        object? newValues,
        CancellationToken cancellationToken = default);
}

public interface IDateTimeProvider
{
    DateTimeOffset UtcNow { get; }

    DateOnly ToBusinessDate(DateTimeOffset utcTimestamp, string businessTimeZoneId) =>
        Common.BusinessTimeZoneResolver.ToBusinessDate(utcTimestamp, businessTimeZoneId);
}
