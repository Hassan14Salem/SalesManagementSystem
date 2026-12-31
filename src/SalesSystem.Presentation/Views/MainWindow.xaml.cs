using System.IO;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using SalesSystem.Presentation.Services;
using SalesSystem.Presentation.ViewModels;

namespace SalesSystem.Presentation.Views;

public partial class MainWindow : Window
{
    private const string VirtualHostName = "app.salessystem.local";

    private readonly MainWindowViewModel _viewModel;
    private readonly WebViewBridgeService _bridge;
    private readonly ILogger<MainWindow> _logger;

    public MainWindow(
        MainWindowViewModel viewModel,
        WebViewBridgeService bridge,
        ILogger<MainWindow> logger)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _bridge = bridge;
        _logger = logger;
        DataContext = _viewModel;

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SalesSystem",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await AppWebView.EnsureCoreWebView2Async(env);

            var core = AppWebView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
#if !DEBUG
            core.Settings.AreDevToolsEnabled = false;
#endif

            var wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (!Directory.Exists(wwwroot))
            {
                _viewModel.SetError($"Frontend assets folder not found at '{wwwroot}'. Run frontend build before launching.");
                return;
            }

            core.SetVirtualHostNameToFolderMapping(
                VirtualHostName,
                wwwroot,
                CoreWebView2HostResourceAccessKind.DenyCors);

            core.NavigationStarting += (_, args) =>
            {
                if (!args.Uri.StartsWith($"https://{VirtualHostName}/", StringComparison.OrdinalIgnoreCase))
                {
                    args.Cancel = true;
                }
            };

            _bridge.Attach(core);
            core.Navigate($"https://{VirtualHostName}/index.html");
            _viewModel.SetReady();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize WebView2 host.");
            _viewModel.SetError("Microsoft Edge WebView2 Runtime is required to run this application.");
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _bridge.Detach();
        AppWebView.Dispose();
    }
}
