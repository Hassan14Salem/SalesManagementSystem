using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SalesSystem.Contracts.Auth;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;

namespace SalesSystem.Presentation.Services;

public sealed class BackendApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly TokenStore _tokenStore;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public BackendApiClient(HttpClient httpClient, TokenStore tokenStore, IOptions<ApiClientOptions> options)
    {
        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri(options.Value.BaseUrl.TrimEnd('/') + "/");
        _httpClient.Timeout = TimeSpan.FromSeconds(options.Value.TimeoutSeconds);
        _tokenStore = tokenStore;
    }

    public async Task<BridgeApiResult> SendJsonAsync(
        string method,
        string path,
        JsonElement? body,
        string? lang = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedLang = LocalizedErrorCatalog.NormalizeLanguage(lang);
        var response = await SendAuthorizedAsync(() =>
        {
            var req = new HttpRequestMessage(new HttpMethod(method), path.TrimStart('/'));
            req.Headers.AcceptLanguage.ParseAdd(normalizedLang);
            if (body.HasValue && body.Value.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null)
            {
                req.Content = new StringContent(body.Value.GetRawText(), Encoding.UTF8, "application/json");
            }
            return req;
        }, cancellationToken);

        var contentText = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            if (path.Equals("api/v1/auth/login", StringComparison.OrdinalIgnoreCase) ||
                path.Equals("api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase))
            {
                var login = JsonSerializer.Deserialize<LoginResponse>(contentText, JsonOptions);
                if (login is not null)
                    await _tokenStore.SaveSessionAsync(login, cancellationToken);
            }
            else if (path.Equals("api/v1/auth/logout", StringComparison.OrdinalIgnoreCase))
            {
                await _tokenStore.ClearAsync(cancellationToken);
            }

            object? parsed = string.IsNullOrWhiteSpace(contentText)
                ? null
                : JsonSerializer.Deserialize<JsonElement>(contentText, JsonOptions);
            return new BridgeApiResult(true, (int)response.StatusCode, parsed, null);
        }

        ApiError? error = null;
        if (!string.IsNullOrWhiteSpace(contentText))
        {
            try
            {
                error = JsonSerializer.Deserialize<ApiError>(contentText, JsonOptions);
            }
            catch
            {
                error = null;
            }
        }

        error ??= new ApiError(
            "Http.Error",
            LocalizedErrorCatalog.Resolve("Http.Error", normalizedLang),
            response.StatusCode == HttpStatusCode.Unauthorized ? ErrorType.Unauthorized : ErrorType.Unexpected);

        return new BridgeApiResult(false, (int)response.StatusCode, null, error);
    }

    public async Task<BridgeFileResult> DownloadFileAsync(string path, string? lang = null, CancellationToken cancellationToken = default)
    {
        var normalizedLang = LocalizedErrorCatalog.NormalizeLanguage(lang);
        var response = await SendAuthorizedAsync(() =>
        {
            var req = new HttpRequestMessage(HttpMethod.Get, path.TrimStart('/'));
            req.Headers.AcceptLanguage.ParseAdd(normalizedLang);
            return req;
        }, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errText = await response.Content.ReadAsStringAsync(cancellationToken);
            ApiError? apiError = null;
            try { apiError = JsonSerializer.Deserialize<ApiError>(errText, JsonOptions); } catch { }
            return new BridgeFileResult(false, null, null, null,
                apiError ?? new ApiError("Export.Failed", LocalizedErrorCatalog.Resolve("Export.Failed", normalizedLang), ErrorType.Unexpected));
        }

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                       ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                       ?? "export.bin";
        var contentType = response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";

        return new BridgeFileResult(true, fileName, contentType, bytes, null);
    }

    public async Task<bool> TryRestoreSessionAsync(CancellationToken cancellationToken = default)
    {
        var refreshToken = await _tokenStore.LoadPersistedRefreshTokenAsync(cancellationToken);
        if (string.IsNullOrEmpty(refreshToken))
            return false;

        return await RefreshAccessTokenAsync(refreshToken, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(
        Func<HttpRequestMessage> requestFactory,
        CancellationToken cancellationToken)
    {
        if (!_tokenStore.HasValidAccessToken)
        {
            var storedRefresh = await _tokenStore.LoadPersistedRefreshTokenAsync(cancellationToken);
            if (!string.IsNullOrEmpty(storedRefresh))
                await RefreshAccessTokenAsync(storedRefresh, cancellationToken);
        }

        using var request = requestFactory();
        if (!string.IsNullOrEmpty(_tokenStore.AccessToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokenStore.AccessToken);

        var response = await _httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        var refresh = await _tokenStore.LoadPersistedRefreshTokenAsync(cancellationToken);
        if (string.IsNullOrEmpty(refresh))
            return response;

        if (!await RefreshAccessTokenAsync(refresh, cancellationToken))
            return response;

        response.Dispose();
        using var retry = requestFactory();
        if (!string.IsNullOrEmpty(_tokenStore.AccessToken))
            retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokenStore.AccessToken);

        return await _httpClient.SendAsync(retry, cancellationToken);
    }

    private async Task<bool> RefreshAccessTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_tokenStore.HasValidAccessToken)
                return true;

            using var req = new HttpRequestMessage(HttpMethod.Post, "api/v1/auth/refresh")
            {
                Content = JsonContent.Create(new RefreshTokenRequest(refreshToken))
            };
            using var resp = await _httpClient.SendAsync(req, cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                await _tokenStore.ClearAsync(cancellationToken);
                return false;
            }

            var login = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions, cancellationToken);
            if (login is null)
            {
                await _tokenStore.ClearAsync(cancellationToken);
                return false;
            }

            await _tokenStore.SaveSessionAsync(login, cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }
}

public sealed record BridgeApiResult(bool Success, int StatusCode, object? Data, ApiError? Error);

public sealed record BridgeFileResult(bool Success, string? FileName, string? ContentType, byte[]? Bytes, ApiError? Error);
