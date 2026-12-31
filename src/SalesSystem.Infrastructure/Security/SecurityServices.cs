using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SalesSystem.Application.Abstractions.Security;

namespace SalesSystem.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; init; } = string.Empty;

    [Required]
    public string Audience { get; init; } = string.Empty;

    [Required, MinLength(32)]
    public string SigningKey { get; init; } = string.Empty;

    [Range(1, 1440)]
    public int AccessTokenMinutes { get; init; } = 15;
}

public static class JwtSigningKeyValidator
{
    public const int MinimumKeyLengthBytes = 32;
    private const int MinimumDistinctCharacters = 8;

    private static readonly string[] DisallowedPlaceholderMarkers =
    [
        "CHANGE_THIS",
        "CHANGEME",
        "REPLACE_WITH",
        "REPLACE_ME",
        "YOUR_SECRET",
        "YOUR_SIGNING_KEY",
        "ENTER_YOUR",
        "PUT_YOUR",
        "PLACEHOLDER",
        "DUMMY_KEY",
        "SAMPLE_KEY",
        "INSECURE_KEY",
        "SECRET_KEY_HERE",
        "<SIGNING_KEY>",
        "<SECRET>"
    ];

    public static bool TryValidate(string? signingKey, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            errorMessage = "Jwt:SigningKey is missing. Configure a cryptographically strong signing key (>= 32 bytes) via environment variable 'Jwt__SigningKey', secret provider, or User Secrets.";
            return false;
        }

        if (signingKey.Length < MinimumKeyLengthBytes ||
            Encoding.UTF8.GetByteCount(signingKey) < MinimumKeyLengthBytes)
        {
            errorMessage = $"Jwt:SigningKey is too short. It must be at least {MinimumKeyLengthBytes} characters and {MinimumKeyLengthBytes} UTF-8 bytes.";
            return false;
        }

        var upper = signingKey.ToUpperInvariant();
        foreach (var marker in DisallowedPlaceholderMarkers)
        {
            if (upper.Contains(marker, StringComparison.Ordinal))
            {
                errorMessage = "Jwt:SigningKey uses a disallowed placeholder or default pattern. Supply a dedicated cryptographically random secret.";
                return false;
            }
        }

        if (signingKey.Distinct().Count() < MinimumDistinctCharacters ||
            HasRepeatingPattern(signingKey) ||
            IsPureSequentialRun(signingKey))
        {
            errorMessage = "Jwt:SigningKey has insufficient entropy. Supply a cryptographically random secret.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    private static bool HasRepeatingPattern(string key)
    {
        var maxPeriod = Math.Min(16, key.Length / 2);
        for (var period = 1; period <= maxPeriod; period++)
        {
            var repeats = true;
            for (var i = period; i < key.Length; i++)
            {
                if (key[i] != key[i % period])
                {
                    repeats = false;
                    break;
                }
            }

            if (repeats)
                return true;
        }

        return false;
    }

    private static bool IsPureSequentialRun(string key)
    {
        var sequentialSteps = 0;
        for (var i = 1; i < key.Length; i++)
        {
            var diff = key[i] - key[i - 1];
            if (diff is 1 or -1)
                sequentialSteps++;
        }

        return sequentialSteps >= key.Length - 2;
    }
}

public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        if (options is null)
            return ValidateOptionsResult.Fail("Jwt configuration section is missing.");

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.Issuer))
            failures.Add("Jwt:Issuer is required.");

        if (string.IsNullOrWhiteSpace(options.Audience))
            failures.Add("Jwt:Audience is required.");

        if (options.AccessTokenMinutes < 1 || options.AccessTokenMinutes > 1440)
            failures.Add("Jwt:AccessTokenMinutes must be between 1 and 1440.");

        if (!JwtSigningKeyValidator.TryValidate(options.SigningKey, out var keyError))
            failures.Add(keyError);

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }

    public static void ValidateAndThrow(JwtOptions options)
    {
        var result = new JwtOptionsValidator().Validate(Options.DefaultName, options);
        if (result.Failed)
            throw new OptionsValidationException(Options.DefaultName, typeof(JwtOptions), result.Failures);
    }
}

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 100_000;

    public string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(key)}";
    }

    public bool VerifyPassword(string password, string passwordHash)
    {
        var parts = passwordHash.Split('.', 3);
        if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations))
            return false;

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var expectedKey = Convert.FromBase64String(parts[2]);
            var actualKey = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expectedKey.Length);
            return CryptographicOperations.FixedTimeEquals(actualKey, expectedKey);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

public sealed class JwtTokenService(
    IOptions<JwtOptions> options,
    IDateTimeProvider dateTime) : IJwtTokenService
{
    public (string Token, DateTimeOffset ExpiresAtUtc) GenerateAccessToken(
        int userId,
        string username,
        string role,
        IReadOnlyCollection<string> permissions,
        IReadOnlyCollection<int> allowedWarehouseIds)
    {
        var jwt = options.Value;
        var now = dateTime.UtcNow;
        var expires = now.AddMinutes(jwt.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, username),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        foreach (var permission in permissions)
            claims.Add(new Claim("perm", permission));

        foreach (var warehouseId in allowedWarehouseIds)
            claims.Add(new Claim("wh", warehouseId.ToString()));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: creds);

        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public string GenerateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    public string HashRefreshToken(string refreshToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(refreshToken));
        return Convert.ToHexString(bytes);
    }
}
