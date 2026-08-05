using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RoundLab.Desktop.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel(
        LibraryViewModel library,
        MatchViewerViewModel matchViewer,
        SettingsViewModel settings,
        CalibrationViewModel calibration)
    {
        Library = library;
        MatchViewer = matchViewer;
        Settings = settings;
        Calibration = calibration;

        Library.OpenMatchRequested += OnOpenMatchRequested;
        Library.ImportProgressChanged += OnImportProgressChanged;
        CurrentPage = Library;
        StatusText = "Ready";
    }

    public LibraryViewModel Library { get; }
    public MatchViewerViewModel MatchViewer { get; }
    public SettingsViewModel Settings { get; }
    public CalibrationViewModel Calibration { get; }

    [ObservableProperty] private ViewModelBase _currentPage = null!;
    [ObservableProperty] private string _statusText = "Ready";
    [ObservableProperty] private double _importProgress;
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private string _importStage = string.Empty;
    [ObservableProperty] private bool _isLibraryActive = true;
    [ObservableProperty] private bool _isMatchActive;
    [ObservableProperty] private bool _isSettingsActive;
    [ObservableProperty] private bool _isCalibrationActive;

    [RelayCommand]
    private void ShowLibrary()
    {
        MatchViewer.PausePlayback();
        CurrentPage = Library;
        SetNavFlags(library: true);
    }

    [RelayCommand]
    private void ShowMatch()
    {
        CurrentPage = MatchViewer;
        SetNavFlags(match: true);
    }

    [RelayCommand]
    private void ShowSettings()
    {
        MatchViewer.PausePlayback();
        CurrentPage = Settings;
        SetNavFlags(settings: true);
    }

    [RelayCommand]
    private void ShowCalibration()
    {
        MatchViewer.PausePlayback();
        CurrentPage = Calibration;
        SetNavFlags(calibration: true);
    }

    public async Task HandleDroppedDemoPathsAsync(IEnumerable<string> paths)
    {
        await Library.ImportFilesAsync(paths);
    }

    private async void OnOpenMatchRequested(Guid matchId)
    {
        try
        {
            StatusText = "Loading match…";
            await MatchViewer.LoadMatchAsync(matchId);
            CurrentPage = MatchViewer;
            SetNavFlags(match: true);
            StatusText = $"Loaded {MatchViewer.MapName}";
        }
        catch (Exception ex)
        {
            StatusText = $"Failed to open match: {ex.Message}";
        }
    }

    private void OnImportProgressChanged(double fraction, string stage, bool importing)
    {
        IsImporting = importing;
        ImportProgress = fraction;
        ImportStage = stage;
        StatusText = importing
            ? stage
            : string.IsNullOrEmpty(stage) ? "Ready" : stage;
    }

    private void SetNavFlags(bool library = false, bool match = false, bool settings = false, bool calibration = false)
    {
        IsLibraryActive = library;
        IsMatchActive = match;
        IsSettingsActive = settings;
        IsCalibrationActive = calibration;
    }
}
