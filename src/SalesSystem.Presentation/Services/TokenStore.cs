using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SalesSystem.Contracts.Auth;

namespace SalesSystem.Presentation.Services;

public sealed class ApiClientOptions
{
    public const string SectionName = "Api";

    [Required, Url]
    public string BaseUrl { get; init; } = "https://localhost:5001";

    [Range(5, 300)]
    public int TimeoutSeconds { get; init; } = 30;
}

public sealed class TokenStore
{
    private readonly string _sessionFilePath;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private string? _accessToken;
    private DateTimeOffset _accessExpiresAtUtc;
    private string? _refreshToken;
    private CurrentUserDto? _currentUser;

    public TokenStore()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SalesSystem");
        Directory.CreateDirectory(dir);
        _sessionFilePath = Path.Combine(dir, "session.dat");
    }

    public string? AccessToken => _accessToken;
    public string? RefreshToken => _refreshToken;
    public CurrentUserDto? CurrentUser => _currentUser;
    public bool HasValidAccessToken =>
        !string.IsNullOrEmpty(_accessToken) && _accessExpiresAtUtc > DateTimeOffset.UtcNow.AddSeconds(30);

    public async Task SaveSessionAsync(LoginResponse response, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            _accessToken = response.AccessToken;
            _accessExpiresAtUtc = response.AccessTokenExpiresAtUtc;
            _refreshToken = response.RefreshToken;
            _currentUser = response.User;

            var payload = JsonSerializer.SerializeToUtf8Bytes(new StoredRefreshPayload(response.RefreshToken, response.User));
            var protectedBytes = ProtectedData.Protect(payload, null, DataProtectionScope.CurrentUser);
            await File.WriteAllBytesAsync(_sessionFilePath, protectedBytes, ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<string?> LoadPersistedRefreshTokenAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrEmpty(_refreshToken))
                return _refreshToken;

            if (!File.Exists(_sessionFilePath))
                return null;

            var protectedBytes = await File.ReadAllBytesAsync(_sessionFilePath, ct);
            var payload = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            var stored = JsonSerializer.Deserialize<StoredRefreshPayload>(payload);
            if (stored is null || string.IsNullOrWhiteSpace(stored.RefreshToken))
                return null;

            _refreshToken = stored.RefreshToken;
            _currentUser = stored.User;
            return _refreshToken;
        }
        catch
        {
            ClearSync();
            return null;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            ClearSync();
        }
        finally
        {
            _lock.Release();
        }
    }

    private void ClearSync()
    {
        _accessToken = null;
        _accessExpiresAtUtc = default;
        _refreshToken = null;
        _currentUser = null;
        if (File.Exists(_sessionFilePath))
            File.Delete(_sessionFilePath);
    }

    private sealed record StoredRefreshPayload(string RefreshToken, CurrentUserDto? User);
}
