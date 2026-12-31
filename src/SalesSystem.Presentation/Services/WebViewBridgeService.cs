using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using SalesSystem.Contracts.Common;
using SalesSystem.Contracts.Enums;
using SalesSystem.Presentation.ViewModels;

namespace SalesSystem.Presentation.Services;

public sealed class WebViewBridgeService(
    BackendApiClient apiClient,
    TokenStore tokenStore,
    MainWindowViewModel viewModel,
    ILogger<WebViewBridgeService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private CoreWebView2? _webView;

    public void Attach(CoreWebView2 webView)
    {
        _webView = webView;
        _webView.WebMessageReceived += OnWebMessageReceived;
    }

    public void Detach()
    {
        if (_webView is not null)
        {
            _webView.WebMessageReceived -= OnWebMessageReceived;
            _webView = null;
        }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        BridgeRequest? request = null;
        try
        {
            request = JsonSerializer.Deserialize<BridgeRequest>(e.WebMessageAsJson, JsonOptions);
            if (request is null || string.IsNullOrWhiteSpace(request.Id))
                return;

            BridgeResponse response = request.Type switch
            {
                "api" => await HandleApiAsync(request),
                "export" => await HandleExportAsync(request),
                "session.restore" => await HandleSessionRestoreAsync(request),
                "session.clear" => await HandleSessionClearAsync(request),
                "ui.direction" => HandleDirectionChange(request),
                _ => BridgeResponse.Fail(request.Id, new ApiError("Bridge.UnknownType", LocalizedErrorCatalog.Resolve("Bridge.UnknownType", ResolveLang(request)), ErrorType.Validation))
            };

            PostResponse(response);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Bridge message handling failed.");
            if (request is not null)
            {
                PostResponse(BridgeResponse.Fail(request.Id, new ApiError(
                    "Bridge.Error",
                    LocalizedErrorCatalog.Resolve("Bridge.Error", ResolveLang(request)),
                    ErrorType.Unexpected)));
            }
        }
    }

    private string ResolveLang(BridgeRequest? request) =>
        LocalizedErrorCatalog.NormalizeLanguage(request?.Lang ?? (viewModel.IsRtl ? "ar" : "en"));

    private async Task<BridgeResponse> HandleApiAsync(BridgeRequest request)
    {
        var lang = ResolveLang(request);
        if (string.IsNullOrWhiteSpace(request.Method) || string.IsNullOrWhiteSpace(request.Path))
        {
            return BridgeResponse.Fail(request.Id, new ApiError("Bridge.InvalidRequest", LocalizedErrorCatalog.Resolve("Bridge.InvalidRequest", lang), ErrorType.Validation));
        }

        // Strict allowlist: only permit calls under api/v1/
        var normalizedPath = request.Path.TrimStart('/');
        if (!normalizedPath.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase))
        {
            return BridgeResponse.Fail(request.Id, new ApiError("Bridge.ForbiddenPath", LocalizedErrorCatalog.Resolve("Bridge.ForbiddenPath", lang), ErrorType.Forbidden));
        }

        var result = await apiClient.SendJsonAsync(request.Method, normalizedPath, request.Body, lang);
        return result.Success
            ? BridgeResponse.Ok(request.Id, result.Data)
            : BridgeResponse.Fail(request.Id, result.Error!);
    }

    private async Task<BridgeResponse> HandleExportAsync(BridgeRequest request)
    {
        var lang = ResolveLang(request);
        if (string.IsNullOrWhiteSpace(request.Path))
            return BridgeResponse.Fail(request.Id, new ApiError("Bridge.InvalidRequest", LocalizedErrorCatalog.Resolve("Bridge.InvalidRequest", lang), ErrorType.Validation));

        var normalizedPath = request.Path.TrimStart('/');
        if (!normalizedPath.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase))
            return BridgeResponse.Fail(request.Id, new ApiError("Bridge.ForbiddenPath", LocalizedErrorCatalog.Resolve("Bridge.ForbiddenPath", lang), ErrorType.Forbidden));

        var file = await apiClient.DownloadFileAsync(normalizedPath, lang);
        if (!file.Success || file.Bytes is null)
            return BridgeResponse.Fail(request.Id, file.Error ?? new ApiError("Export.Failed", LocalizedErrorCatalog.Resolve("Export.Failed", lang), ErrorType.Unexpected));

        var fileName = file.FileName ?? "export.bin";
        var ext = Path.GetExtension(fileName);
        var saved = await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var dialog = new SaveFileDialog
            {
                FileName = fileName,
                DefaultExt = ext,
                Filter = ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    ? "PDF Document (*.pdf)|*.pdf"
                    : "Excel Workbook (*.xlsx)|*.xlsx"
            };

            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FileName))
                return false;

            File.WriteAllBytes(dialog.FileName, file.Bytes);
            return true;
        });

        return BridgeResponse.Ok(request.Id, new { saved, fileName });
    }

    private async Task<BridgeResponse> HandleSessionRestoreAsync(BridgeRequest request)
    {
        var restored = await apiClient.TryRestoreSessionAsync();
        return BridgeResponse.Ok(request.Id, new
        {
            authenticated = restored,
            user = restored ? tokenStore.CurrentUser : null
        });
    }

    private async Task<BridgeResponse> HandleSessionClearAsync(BridgeRequest request)
    {
        var refresh = tokenStore.RefreshToken;
        if (!string.IsNullOrEmpty(refresh))
        {
            var body = JsonSerializer.SerializeToElement(new { refreshToken = refresh }, JsonOptions);
            await apiClient.SendJsonAsync("POST", "api/v1/auth/logout", body);
        }
        await tokenStore.ClearAsync();
        return BridgeResponse.Ok(request.Id, new { cleared = true });
    }

    private BridgeResponse HandleDirectionChange(BridgeRequest request)
    {
        var isRtl = request.Body.HasValue &&
                    request.Body.Value.TryGetProperty("isRtl", out var prop) &&
                    prop.GetBoolean();
        viewModel.IsRtl = isRtl;
        return BridgeResponse.Ok(request.Id, new { isRtl });
    }

    private void PostResponse(BridgeResponse response)
    {
        if (_webView is null) return;
        var json = JsonSerializer.Serialize(response, JsonOptions);
        Application.Current.Dispatcher.InvokeAsync(() => _webView?.PostWebMessageAsJson(json));
    }

    private sealed record BridgeRequest(
        string Id,
        string Type,
        string? Method,
        string? Path,
        JsonElement? Body,
        string? Lang = null);

    private sealed record BridgeResponse(
        string Id,
        bool Success,
        object? Data,
        ApiError? Error)
    {
        public static BridgeResponse Ok(string id, object? data) => new(id, true, data, null);
        public static BridgeResponse Fail(string id, ApiError error) => new(id, false, null, error);
    }
}
