using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoundLab.Application.Interfaces;

namespace RoundLab.Desktop.ViewModels;

public partial class SettingsViewModel : ViewModelBase
{
    private readonly IAppSettings _settings;
    private readonly IStoragePaths _paths;

    public SettingsViewModel(IAppSettings settings, IStoragePaths paths)
    {
        _settings = settings;
        _paths = paths;
        ReloadFromSettings();
    }

    [ObservableProperty] private string _cs2InstallPath = string.Empty;
    [ObservableProperty] private string _mapImagesPath = string.Empty;
    [ObservableProperty] private string _storagePath = string.Empty;
    [ObservableProperty] private int _positionSampleRateHz = 16;
    [ObservableProperty] private double _tradeWindowSeconds = 2.0;
    [ObservableProperty] private double _defaultPlaybackSpeed = 1.0;
    [ObservableProperty] private bool _pauseOnImportantEvents = true;
    [ObservableProperty] private string _theme = "Dark";
    [ObservableProperty] private string _statusMessage = string.Empty;

    [RelayCommand]
    private void Save()
    {
        _settings.Cs2InstallPath = Cs2InstallPath.Trim();
        _settings.MapImagesPath = MapImagesPath.Trim();
        _settings.StoragePath = StoragePath.Trim();
        _settings.PositionSampleRateHz = Math.Clamp(PositionSampleRateHz, 1, 128);
        _settings.TradeWindowSeconds = Math.Clamp(TradeWindowSeconds, 0.1, 10);
        _settings.DefaultPlaybackSpeed = Math.Clamp(DefaultPlaybackSpeed, 0.25, 8);
        _settings.PauseOnImportantEvents = PauseOnImportantEvents;
        _settings.Theme = string.IsNullOrWhiteSpace(Theme) ? "Dark" : Theme.Trim();
        _settings.Save();
        StatusMessage = "Settings saved.";
    }

    [RelayCommand]
    private void Reload()
    {
        _settings.Load();
        ReloadFromSettings();
        StatusMessage = "Settings reloaded.";
    }

    [RelayCommand]
    private void ClearCache()
    {
        try
        {
            var cleared = 0;
            var matchesDir = _paths.MatchesDirectory;
            if (Directory.Exists(matchesDir))
            {
                foreach (var dir in Directory.EnumerateDirectories(matchesDir))
                {
                    // Only remove incomplete / temp parse folders that look empty of processed data
                    var hasProcessed = Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).Any()
                                       || Directory.EnumerateFiles(dir, "*.bin", SearchOption.AllDirectories).Any();
                    if (!hasProcessed)
                    {
                        Directory.Delete(dir, recursive: true);
                        cleared++;
                    }
                }
            }

            var logs = _paths.LogsDirectory;
            if (Directory.Exists(logs))
            {
                foreach (var file in Directory.EnumerateFiles(logs, "*.log"))
                {
                    try
                    {
                        File.Delete(file);
                        cleared++;
                    }
                    catch
                    {
                        // file may be locked by Serilog
                    }
                }
            }

            StatusMessage = cleared > 0
                ? $"Cleared {cleared} cache item(s)."
                : "Nothing to clear.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Clear cache failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task BrowseCs2PathAsync()
    {
        var path = await PickFolderAsync("Select CS2 install folder");
        if (path is not null)
            Cs2InstallPath = path;
    }

    [RelayCommand]
    private async Task BrowseMapImagesPathAsync()
    {
        var path = await PickFolderAsync("Select map images folder");
        if (path is not null)
            MapImagesPath = path;
    }

    private void ReloadFromSettings()
    {
        Cs2InstallPath = _settings.Cs2InstallPath;
        MapImagesPath = _settings.MapImagesPath;
        StoragePath = _settings.StoragePath;
        PositionSampleRateHz = _settings.PositionSampleRateHz;
        TradeWindowSeconds = _settings.TradeWindowSeconds;
        DefaultPlaybackSpeed = _settings.DefaultPlaybackSpeed;
        PauseOnImportantEvents = _settings.PauseOnImportantEvents;
        Theme = _settings.Theme;
    }

    private static async Task<string?> PickFolderAsync(string title)
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
            || desktop.MainWindow is null)
            return null;

        var folders = await desktop.MainWindow.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions
            {
                Title = title,
                AllowMultiple = false
            });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
