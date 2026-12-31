using CommunityToolkit.Mvvm.ComponentModel;

namespace SalesSystem.Presentation.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isLoading = true;

    [ObservableProperty]
    private string _statusMessage = "Initializing application...";

    [ObservableProperty]
    private bool _hasStartupError;

    [ObservableProperty]
    private string? _startupErrorMessage;

    [ObservableProperty]
    private bool _isRtl;

    public void SetReady()
    {
        IsLoading = false;
        HasStartupError = false;
        StartupErrorMessage = null;
        StatusMessage = "Ready";
    }

    public void SetError(string message)
    {
        IsLoading = false;
        HasStartupError = true;
        StartupErrorMessage = message;
        StatusMessage = message;
    }
}
