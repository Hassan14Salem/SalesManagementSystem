using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SalesSystem.Application.Abstractions.Persistence;
using SalesSystem.Application.Abstractions.Security;
using SalesSystem.Application.Common;
using SalesSystem.Contracts.Auth;
using SalesSystem.Contracts.Enums;
using SalesSystem.Domain.Entities.Security;

namespace SalesSystem.Application.Modules.Auth;

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Username).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DeviceName).MaximumLength(150);
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
    }
}

public interface IAuthService
{
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<Result<LoginResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
    Task<Result> LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default);
    Task<Result<CurrentUserDto>> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}

public sealed class AuthService(
    IApplicationDbContext db,
    IPasswordHasher passwordHasher,
    IJwtTokenService jwtTokenService,
    ICurrentUserService currentUser,
    IAuditLogger auditLogger,
    IDateTimeProvider dateTime,
    IValidator<LoginRequest> loginValidator,
    IValidator<RefreshTokenRequest> refreshValidator) : IAuthService
{
    private static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);

    public Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default) =>
        loginValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var normalizedUsername = request.Username.Trim();
            var user = await LoadUserForAuthQuery()
                .FirstOrDefaultAsync(u => u.Username == normalizedUsername, cancellationToken);

            if (user is null || !passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
            {
                return Result<LoginResponse>.Failure(
                    "Auth.InvalidCredentials",
                    "Invalid username or password.",
                    ErrorType.Unauthorized);
            }

            if (!user.IsActive || !user.Role.IsActive)
            {
                return Result<LoginResponse>.Failure(
                    "Auth.UserInactive",
                    "User account or assigned role is inactive.",
                    ErrorType.Forbidden);
            }

            return await IssueTokenPairAsync(user, request.DeviceName, cancellationToken);
        }, cancellationToken);

    public Task<Result<LoginResponse>> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default) =>
        refreshValidator.ValidateAndExecuteAsync(request, async () =>
        {
            var tokenHash = jwtTokenService.HashRefreshToken(request.RefreshToken);
            var existingToken = await db.RefreshTokens
                .Include(t => t.User)
                    .ThenInclude(u => u.Role)
                        .ThenInclude(r => r.Permissions)
                .Include(t => t.User)
                    .ThenInclude(u => u.WarehouseAccesses)
                .Include(t => t.User)
                    .ThenInclude(u => u.SalesRepresentative)
                        .ThenInclude(sr => sr!.DedicatedWarehouse)
                .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

            var now = dateTime.UtcNow;
            if (existingToken is null || existingToken.RevokedAtUtc is not null || existingToken.ExpiresAtUtc <= now)
            {
                return Result<LoginResponse>.Failure(
                    "Auth.InvalidRefreshToken",
                    "Session expired or refresh token is invalid.",
                    ErrorType.Unauthorized);
            }

            if (!existingToken.User.IsActive || !existingToken.User.Role.IsActive)
            {
                return Result<LoginResponse>.Failure(
                    "Auth.UserInactive",
                    "User account or assigned role is inactive.",
                    ErrorType.Forbidden);
            }

            existingToken.RevokedAtUtc = now;
            return await IssueTokenPairAsync(existingToken.User, existingToken.DeviceName, cancellationToken);
        }, cancellationToken);

    public async Task<Result> LogoutAsync(LogoutRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Result.Success();

        var tokenHash = jwtTokenService.HashRefreshToken(request.RefreshToken);
        var existingToken = await db.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash && t.RevokedAtUtc == null, cancellationToken);

        if (existingToken is not null)
        {
            existingToken.RevokedAtUtc = dateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result<CurrentUserDto>> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Result<CurrentUserDto>.Failure("Auth.Unauthorized", "Authentication required.", ErrorType.Unauthorized);

        var user = await LoadUserForAuthQuery()
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == currentUser.UserId.Value && u.IsActive && u.Role.IsActive, cancellationToken);

        if (user is null)
            return Result<CurrentUserDto>.Failure("Auth.UserNotFound", "Authenticated user not found.", ErrorType.Unauthorized);

        return Result<CurrentUserDto>.Success(BuildUserDto(user));
    }

    private IQueryable<AppUser> LoadUserForAuthQuery() =>
        db.Users
            .Include(u => u.Role)
                .ThenInclude(r => r.Permissions)
            .Include(u => u.WarehouseAccesses)
            .Include(u => u.SalesRepresentative)
                .ThenInclude(sr => sr!.DedicatedWarehouse);

    private static CurrentUserDto BuildUserDto(AppUser user)
    {
        var isAdmin = user.Role.NameEn.Equals("Admin", StringComparison.OrdinalIgnoreCase);
        var permissions = isAdmin
            ? Permissions.All
            : user.Role.Permissions.Select(p => p.PermissionCode).Distinct().ToList();

        var allowedWarehouses = user.WarehouseAccesses
            .Select(w => w.WarehouseId)
            .Concat(user.SalesRepresentative?.DedicatedWarehouse is { } carWh ? [carWh.Id] : Array.Empty<int>())
            .Distinct()
            .ToList();

        var canAccessAll = isAdmin || permissions.Contains(Permissions.MasterData.WarehousesAccessAll);

        return new CurrentUserDto(
            user.Id,
            user.Username,
            user.FullNameAr,
            user.FullNameEn,
            user.RoleId,
            user.Role.NameAr,
            user.Role.NameEn,
            canAccessAll,
            permissions,
            allowedWarehouses);
    }

    private async Task<Result<LoginResponse>> IssueTokenPairAsync(
        AppUser user,
        string? deviceName,
        CancellationToken cancellationToken)
    {
        var dto = BuildUserDto(user);

        var (accessToken, accessExp) = jwtTokenService.GenerateAccessToken(
            user.Id,
            user.Username,
            user.Role.NameEn,
            dto.Permissions,
            dto.AllowedWarehouseIds);

        var rawRefreshToken = jwtTokenService.GenerateRefreshToken();
        var now = dateTime.UtcNow;
        var refreshExp = now.Add(RefreshTokenLifetime);

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = jwtTokenService.HashRefreshToken(rawRefreshToken),
            DeviceName = deviceName?.Trim(),
            CreatedAtUtc = now,
            ExpiresAtUtc = refreshExp
        });

        await db.SaveChangesAsync(cancellationToken);

        await auditLogger.LogAsync(
            "Login",
            nameof(AppUser),
            user.Id.ToString(),
            null,
            new { user.Username, Device = deviceName },
            cancellationToken);

        return Result<LoginResponse>.Success(
            new LoginResponse(accessToken, accessExp, rawRefreshToken, refreshExp, dto));
    }
}
