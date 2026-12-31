using SalesSystem.Contracts.Common;

namespace SalesSystem.Contracts.Security;

public sealed record PermissionDefinitionDto(
    string Code,
    string ModuleKey,
    string ModuleNameAr,
    string ModuleNameEn,
    string ActionKey,
    string ActionNameAr,
    string ActionNameEn);

public sealed record RoleDto(
    int Id,
    string NameAr,
    string NameEn,
    string? Description,
    bool IsSystemRole,
    bool IsActive,
    int UsersCount,
    int PermissionsCount,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed record RoleDetailDto(
    int Id,
    string NameAr,
    string NameEn,
    string? Description,
    bool IsSystemRole,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion,
    IReadOnlyList<string> PermissionCodes);

public sealed class RoleFilterRequest : PagedRequest
{
    public bool? IsActive { get; init; }
}

public sealed record CreateRoleRequest(
    string NameAr,
    string NameEn,
    string? Description,
    bool IsActive,
    IReadOnlyList<string> PermissionCodes);

public sealed record UpdateRoleRequest(
    string NameAr,
    string NameEn,
    string? Description,
    bool IsActive,
    byte[] RowVersion,
    IReadOnlyList<string> PermissionCodes);

public sealed record UserDto(
    int Id,
    string Username,
    string FullNameAr,
    string FullNameEn,
    int RoleId,
    string RoleNameAr,
    string RoleNameEn,
    bool IsActive,
    int? SalesRepresentativeId,
    string? SalesRepresentativeNameAr,
    string? SalesRepresentativeNameEn,
    IReadOnlyList<int> AssignedWarehouseIds,
    DateTimeOffset CreatedAtUtc,
    byte[] RowVersion);

public sealed class UserFilterRequest : PagedRequest
{
    public int? RoleId { get; init; }
    public bool? IsActive { get; init; }
}

public sealed record CreateUserRequest(
    string Username,
    string FullNameAr,
    string FullNameEn,
    string Password,
    int RoleId,
    bool IsActive,
    IReadOnlyList<int> AssignedWarehouseIds,
    int? SalesRepresentativeId);

public sealed record UpdateUserRequest(
    string Username,
    string FullNameAr,
    string FullNameEn,
    int RoleId,
    bool IsActive,
    IReadOnlyList<int> AssignedWarehouseIds,
    int? SalesRepresentativeId,
    byte[] RowVersion);

public sealed record ResetUserPasswordRequest(string NewPassword);
