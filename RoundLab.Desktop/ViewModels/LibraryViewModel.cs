using System.Collections.ObjectModel;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoundLab.Application.Import;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.ViewModels;

public partial class LibraryViewModel : ViewModelBase
{
    private readonly IMatchRepository _matches;
    private readonly DemoImportService _importService;
    private readonly IRoundExportService _exportService;
    private readonly IProcessedMatchStore _processedStore;
    private readonly IStoragePaths _paths;
    private readonly IMapDefinitionProvider _mapProvider;
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _importCts;

    public LibraryViewModel(
        IMatchRepository matches,
        DemoImportService importService,
        IRoundExportService exportService,
        IProcessedMatchStore processedStore,
        IStoragePaths paths,
        IMapDefinitionProvider mapProvider)
    {
        _matches = matches;
        _importService = importService;
        _exportService = exportService;
        _processedStore = processedStore;
        _paths = paths;
        _mapProvider = mapProvider;
        _ = RefreshAsync();
    }

    public event Action<Guid>? OpenMatchRequested;
    public event Action<double, string, bool>? ImportProgressChanged;

    public ObservableCollection<MatchListItemViewModel> Matches { get; } = [];

    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _mapFilter = string.Empty;
    [ObservableProperty] private MatchListItemViewModel? _selectedMatch;
    [ObservableProperty] private bool _isImporting;
    [ObservableProperty] private double _importProgress;
    [ObservableProperty] private string _importStage = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    partial void OnSearchQueryChanged(string value) => _ = RefreshAsync();
    partial void OnMapFilterChanged(string value) => _ = RefreshAsync();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            var list = await _matches.SearchAsync(
                string.IsNullOrWhiteSpace(SearchQuery) ? null : SearchQuery.Trim(),
                string.IsNullOrWhiteSpace(MapFilter) ? null : MapFilter.Trim());

            Matches.Clear();
            foreach (var m in list.OrderByDescending(x => x.ImportedAt))
                Matches.Add(new MatchListItemViewModel(m, GetMapIcon(m.MapName)));
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load matches: {ex.Message}";
        }
    }

    private Bitmap? GetMapIcon(string mapName)
    {
        if (string.IsNullOrWhiteSpace(mapName))
            return null;

        if (_iconCache.TryGetValue(mapName, out var cached))
            return cached;

        Bitmap? bitmap = null;
        try
        {
            var path = _mapProvider.ResolveIconPath(mapName);
            if (path is not null && File.Exists(path))
                bitmap = new Bitmap(path);
        }
        catch
        {
            bitmap = null;
        }

        _iconCache[mapName] = bitmap;
        return bitmap;
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var top = GetTopLevel();
        if (top is null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import CS2 demo",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("CS2 Demo") { Patterns = ["*.dem", "*.dem.bz2", "*.bz2", "*.dem.gz", "*.gz"] },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count == 0) return;

        var paths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrEmpty(p))
            .Cast<string>();

        await ImportFilesAsync(paths);
    }

    [RelayCommand]
    private void CancelImport()
    {
        _importCts?.Cancel();
    }

    [RelayCommand]
    private void OpenMatch()
    {
        if (SelectedMatch is { CanOpen: true })
            OpenMatchRequested?.Invoke(SelectedMatch.Id);
    }

    [RelayCommand]
    private void OpenMatchItem(MatchListItemViewModel? item)
    {
        if (item is { CanOpen: true })
            OpenMatchRequested?.Invoke(item.Id);
    }

    [RelayCommand]
    private async Task RemoveMatchAsync()
    {
        if (SelectedMatch is null) return;
        try
        {
            await _importService.RemoveMatchAsync(SelectedMatch.Id, deleteOriginalDemo: false);
            Matches.Remove(SelectedMatch);
            SelectedMatch = null;
            StatusMessage = "Match removed.";
            ImportProgressChanged?.Invoke(0, "Match removed.", false);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Remove failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportPackageAsync()
    {
        var top = GetTopLevel();
        if (top is null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import RoundLab package",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("RoundLab package") { Patterns = ["*.roundlab", "*.json"] }
            ]
        });

        if (files.Count == 0) return;
        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        try
        {
            var data = await _exportService.ImportPackageAsync(path);
            var matchId = data.MatchId == Guid.Empty ? Guid.NewGuid() : data.MatchId;
            data.MatchId = matchId;
            var dir = _paths.MatchDirectory(matchId);
            Directory.CreateDirectory(dir);
            var processedPath = Path.Combine(dir, "match.json");
            await _processedStore.SaveAsync(data, processedPath);

            var info = new MatchInfo
            {
                Id = matchId,
                MapName = data.MapName,
                DemoFileName = data.DemoFileName,
                Sha256Hash = $"package:{matchId:N}",
                TickRate = data.TickRate,
                Duration = data.Duration,
                TerroristName = data.TerroristName,
                CounterTerroristName = data.CounterTerroristName,
                TerroristScore = data.TerroristScore,
                CounterTerroristScore = data.CounterTerroristScore,
                Players = data.Players,
                RoundSummaries = data.Rounds.Select(r => new RoundSummary
                {
                    RoundNumber = r.RoundNumber,
                    Winner = r.Winner,
                    WinReason = r.WinReason,
                    BombSite = r.BombSite,
                    StartTick = r.StartTick,
                    FreezeEndTick = r.FreezeEndTick,
                    EndTick = r.EndTick,
                    TerroristEquipValue = r.TerroristEquipValue,
                    CounterTerroristEquipValue = r.CounterTerroristEquipValue
                }).ToList(),
                Status = ParseStatus.Completed,
                ProcessedDataPath = processedPath,
                ImportedAt = DateTimeOffset.UtcNow
            };

            await _matches.UpsertAsync(info);
            await RefreshAsync();
            StatusMessage = $"Imported package: {Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Package import failed: {ex.Message}";
        }
    }

    public async Task ImportFilesAsync(IEnumerable<string> paths)
    {
        var demos = paths
            .Where(p => DemoFileOpener.IsSupportedDemoPath(p) && File.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (demos.Count == 0)
        {
            StatusMessage = "No .dem / .bz2 demo files found.";
            return;
        }

        if (IsImporting)
        {
            StatusMessage = "Import already in progress.";
            return;
        }

        _importCts = new CancellationTokenSource();
        IsImporting = true;
        ImportProgressChanged?.Invoke(0, "Starting import…", true);

        try
        {
            foreach (var path in demos)
            {
                _importCts.Token.ThrowIfCancellationRequested();
                var fileName = Path.GetFileName(path);
                ImportStage = $"Importing {fileName}";
                StatusMessage = ImportStage;

                var progress = new Progress<DemoParseProgress>(p =>
                {
                    // Progress<T> already marshals to the UI sync context when created here.
                    ImportProgress = p.Fraction;
                    ImportStage = string.IsNullOrEmpty(p.Detail)
                        ? p.Stage
                        : $"{p.Stage}: {p.Detail}";
                    StatusMessage = ImportStage;
                    ImportProgressChanged?.Invoke(p.Fraction, ImportStage, true);
                });

                // Decompression/parsing already offload heavy work; await keeps Progress on UI sync context.
                var result = await _importService.ImportAsync(path, progress, _importCts.Token);

                if (result.WasCancelled)
                {
                    StatusMessage = "Import cancelled.";
                    break;
                }

                if (!result.Succeeded)
                {
                    StatusMessage = result.ErrorMessage ?? "Import failed.";
                    ImportProgressChanged?.Invoke(ImportProgress, StatusMessage, true);
                    continue;
                }

                StatusMessage = result.WasDuplicate
                    ? $"Already imported: {result.Match?.DemoFileName}"
                    : $"Imported: {result.Match?.DemoFileName}";
            }

            await RefreshAsync();
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Import cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import error: {ex.Message}";
        }
        finally
        {
            IsImporting = false;
            ImportProgress = 0;
            ImportStage = string.Empty;
            ImportProgressChanged?.Invoke(0, StatusMessage, false);
            _importCts?.Dispose();
            _importCts = null;
        }
    }

    private static Avalonia.Controls.TopLevel? GetTopLevel()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }
}
