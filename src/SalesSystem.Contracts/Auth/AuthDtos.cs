namespace SalesSystem.Contracts.Auth;

public sealed record LoginRequest(string Username, string Password, string? DeviceName = null);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record CurrentUserDto(
    int Id,
    string Username,
    string FullNameAr,
    string FullNameEn,
    int RoleId,
    string RoleNameAr,
    string RoleNameEn,
    bool CanAccessAllWarehouses,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<int> AllowedWarehouseIds);

public sealed record LoginResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    CurrentUserDto User);
