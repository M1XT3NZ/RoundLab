using System.Collections.ObjectModel;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoundLab.Application.Analysis;
using RoundLab.Application.Interfaces;
using RoundLab.Application.Playback;
using RoundLab.Application.Services;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.ViewModels;

public partial class MatchViewerViewModel : ViewModelBase, IDisposable
{
    private readonly IMatchRepository _matches;
    private readonly IProcessedMatchStore _processedStore;
    private readonly IPositionStreamStore _positionStore;
    private readonly IAnnotationRepository _annotations;
    private readonly IMapDefinitionProvider _mapProvider;
    private readonly IRoundExportService _exportService;
    private readonly IAppSettings _settings;
    private readonly PlaybackEngine _playback;
    private readonly EventFilterService _filterService;
    private readonly KillfeedService _killfeedService;
    private readonly EconomyProjection _economyProjection;
    private readonly DispatcherTimer _timer;
    private DateTime _lastTickUtc = DateTime.UtcNow;
    private IReadOnlyList<PositionSample> _roundSamples = [];
    private ProcessedMatchData? _match;
    private MatchInfo? _matchInfo;
    private bool _suppressSeek;
    private Dictionary<int, PlayerEconomyRow> _roundEconomyByPlayer = new();
    private IReadOnlyDictionary<int, PlayerInfo> _playerLookup = new Dictionary<int, PlayerInfo>();
    private int? _pendingPovPlayerId;

    public MatchViewerViewModel(
        IMatchRepository matches,
        IProcessedMatchStore processedStore,
        IPositionStreamStore positionStore,
        IAnnotationRepository annotations,
        IMapDefinitionProvider mapProvider,
        IRoundExportService exportService,
        IAppSettings settings,
        PlaybackEngine playback,
        EventFilterService filterService,
        KillfeedService killfeedService,
        EconomyProjection economyProjection)
    {
        _matches = matches;
        _processedStore = processedStore;
        _positionStore = positionStore;
        _annotations = annotations;
        _mapProvider = mapProvider;
        _exportService = exportService;
        _settings = settings;
        _playback = playback;
        _filterService = filterService;
        _killfeedService = killfeedService;
        _economyProjection = economyProjection;

        _playback.Speed = _settings.DefaultPlaybackSpeed;
        _playback.PauseOnImportantEvents = _settings.PauseOnImportantEvents;
        Speed = _playback.Speed;
        PauseOnImportantEvents = _playback.PauseOnImportantEvents;

        _playback.StateChanged += OnPlaybackStateChanged;
        _playback.ImportantEventReached += OnImportantEvent;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTimerTick;
    }

    public ObservableCollection<RoundListItemViewModel> Rounds { get; } = [];
    public ObservableCollection<PlayerListItemViewModel> Players { get; } = [];
    public ObservableCollection<Annotation> Annotations { get; } = [];

    [ObservableProperty] private IReadOnlyList<DemoEvent> _visibleEvents = [];
    [ObservableProperty] private IReadOnlyList<DemoEvent> _mapEvents = [];
    [ObservableProperty] private IReadOnlyList<KillfeedItemViewModel> _killfeedEntries = [];
    [ObservableProperty] private IReadOnlyList<TimelineMarkerViewModel> _timelineMarkers = [];
    [ObservableProperty] private string _economySummaryText = string.Empty;
    [ObservableProperty] private string _ctEconomyText = string.Empty;
    [ObservableProperty] private string _tEconomyText = string.Empty;
    [ObservableProperty] private bool _hasKillfeed;
    [ObservableProperty] private IReadOnlyList<InterpolatedPlayerState> _mapPlayers = [];
    [ObservableProperty] private IReadOnlyList<PositionSample> _trailSource = [];

    [ObservableProperty] private string _mapName = "No match loaded";
    [ObservableProperty] private string _scoreText = "0 : 0";
    [ObservableProperty] private string _ctName = "CT";
    [ObservableProperty] private string _tName = "T";
    [ObservableProperty] private string _timeText = "00:00";
    [ObservableProperty] private string _roundLabel = "—";
    [ObservableProperty] private string _playPauseLabel = "Play";
    [ObservableProperty] private RoundListItemViewModel? _selectedRound;
    [ObservableProperty] private PlayerListItemViewModel? _selectedPlayer;
    [ObservableProperty] private DemoEvent? _selectedEvent;
    [ObservableProperty] private Annotation? _selectedAnnotation;
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private double _speed = 1.0;
    [ObservableProperty] private float _progress;
    [ObservableProperty] private float _currentTick;
    [ObservableProperty] private bool _pauseOnImportantEvents = true;
    [ObservableProperty] private bool _showTrails = true;
    [ObservableProperty] private bool _showUtility = true;
    [ObservableProperty] private bool _showShots = true;
    [ObservableProperty] private bool _showViewCones = true;
    [ObservableProperty] private bool _showPov = true;
    [ObservableProperty] private int _trailSamples = 32;
    [ObservableProperty] private int _matchTickRate = 64;
    [ObservableProperty] private string _recordingKindText = string.Empty;
    [ObservableProperty] private string _povTitle = "POV";
    [ObservableProperty] private string _povSubtitle = string.Empty;
    [ObservableProperty] private InterpolatedPlayerState? _povCameraPlayer;
    [ObservableProperty] private IReadOnlyList<InterpolatedPlayerState> _povScenePlayers = [];
    [ObservableProperty] private bool _hasPovCamera;
    [ObservableProperty] private bool _filterKills = true;
    [ObservableProperty] private bool _filterUtility = true;
    [ObservableProperty] private bool _filterBomb = true;
    [ObservableProperty] private bool _filterDamage = true;
    [ObservableProperty] private bool _filterShots = true;
    [ObservableProperty] private bool _aliveOnly;
    [ObservableProperty] private TeamSide? _teamFilter;
    [ObservableProperty] private string _statusMessage = "Open a match from the Library.";
    [ObservableProperty] private bool _hasMatch;
    [ObservableProperty] private MapDefinition? _mapDefinition;
    [ObservableProperty] private Bitmap? _mapImage;
    private readonly Dictionary<string, Bitmap> _floorImages = new();

    public Bitmap? PovMapImage
    {
        get
        {
            if (PovCameraPlayer is { } camera && MapDefinition is { } map)
            {
                foreach (var floor in map.Floors)
                    if (camera.Position.Z >= floor.MinZ && camera.Position.Z < floor.MaxZ
                        && floor.ImageFileName is { } name && _floorImages.TryGetValue(name, out var image))
                        return image;
            }

            return MapImage;
        }
    }

    partial void OnPovCameraPlayerChanged(InterpolatedPlayerState? value) =>
        OnPropertyChanged(nameof(PovMapImage));

    partial void OnMapImageChanged(Bitmap? value) => OnPropertyChanged(nameof(PovMapImage));

    private void ClearFloorImages()
    {
        foreach (var image in _floorImages.Values)
            image.Dispose();
        _floorImages.Clear();
    }
    [ObservableProperty] private IMapCoordinateTransformer? _transformer;
    [ObservableProperty] private Vector3? _bombPosition;
    [ObservableProperty] private int? _bombCarrierPlayerId;
    [ObservableProperty] private string _annotationTitle = string.Empty;
    [ObservableProperty] private string _annotationDescription = string.Empty;
    [ObservableProperty] private AnnotationCategory _annotationCategory = AnnotationCategory.Question;
    [ObservableProperty] private string _eventDetailText = string.Empty;
    [ObservableProperty] private int? _selectedPlayerId;

    public IReadOnlyList<double> AvailableSpeeds => PlaybackEngine.AvailableSpeeds;
    public Array AnnotationCategories => Enum.GetValues(typeof(AnnotationCategory));

    public Func<Task>? RequestMapSnapshotAsync { get; set; }
    public Action? RequestFitMap { get; set; }

    public async Task LoadMatchAsync(Guid matchId)
    {
        PausePlayback();
        StatusMessage = "Loading…";

        _matchInfo = await _matches.GetByIdAsync(matchId)
                     ?? throw new InvalidOperationException("Match not found.");

        if (string.IsNullOrEmpty(_matchInfo.ProcessedDataPath)
            || !File.Exists(_matchInfo.ProcessedDataPath))
            throw new InvalidOperationException("Processed match data is missing.");

        _match = await _processedStore.LoadAsync(_matchInfo.ProcessedDataPath);

        var storedAnnotations = await _annotations.GetForMatchAsync(matchId);
        if (storedAnnotations.Count > 0)
        {
            _match.Annotations = storedAnnotations.ToList();
        }

        MapName = _match.MapName;
        CtName = _match.CounterTerroristName;
        TName = _match.TerroristName;
        ScoreText = $"{_match.CounterTerroristScore} : {_match.TerroristScore}";
        MatchTickRate = Math.Max(_match.TickRate, 64);
        _playerLookup = _match.Players.ToDictionary(p => p.PlayerId);
        RecordingKindText = _match.RecordingKind switch
        {
            DemoRecordingKind.Pov => string.IsNullOrWhiteSpace(_match.RecordingClientName)
                ? "POV demo"
                : $"POV · {_match.RecordingClientName}",
            DemoRecordingKind.Gotv => "GOTV",
            _ => string.Empty
        };
        HasMatch = true;

        await LoadMapAsync(_match.MapName);

        Rounds.Clear();
        foreach (var r in _match.Rounds.OrderBy(x => x.RoundNumber))
            Rounds.Add(new RoundListItemViewModel(r, CtName, TName));

        Annotations.Clear();
        foreach (var a in _match.Annotations.OrderBy(x => x.Tick ?? 0))
            Annotations.Add(a);

        SelectedRound = Rounds.FirstOrDefault();

        // Prefer the recorded POV player when present.
        if (_match.PovPlayerId is int povId)
        {
            ShowPov = true;
            // Selection applied after first RefreshMapPlayers in LoadRoundAsync.
            _pendingPovPlayerId = povId;
        }

        StatusMessage = string.IsNullOrEmpty(RecordingKindText)
            ? $"{MapName} — {Rounds.Count} rounds"
            : $"{MapName} — {Rounds.Count} rounds · {RecordingKindText}";
    }

    partial void OnSelectedRoundChanged(RoundListItemViewModel? value)
    {
        if (value is null || _match is null) return;
        _ = LoadRoundAsync(value.RoundNumber);
    }

    partial void OnSelectedPlayerChanged(PlayerListItemViewModel? value)
    {
        SelectedPlayerId = value?.PlayerId;
        foreach (var p in Players)
            p.IsSelected = value is not null && p.PlayerId == value.PlayerId;
        RefreshMapPlayers();
        if (value is not null)
            ShowPov = true;
    }

    partial void OnSelectedEventChanged(DemoEvent? value)
    {
        EventDetailText = value is null ? string.Empty : FormatEvent(value);
    }

    partial void OnSpeedChanged(double value)
    {
        _playback.Speed = value;
    }

    partial void OnPauseOnImportantEventsChanged(bool value)
    {
        _playback.PauseOnImportantEvents = value;
    }

    partial void OnFilterKillsChanged(bool value) => RefreshFilters();
    partial void OnFilterUtilityChanged(bool value) => RefreshFilters();
    partial void OnFilterBombChanged(bool value) => RefreshFilters();
    partial void OnFilterDamageChanged(bool value) => RefreshFilters();
    partial void OnFilterShotsChanged(bool value) => RefreshFilters();
    partial void OnShowShotsChanged(bool value) => RefreshFilters();
    partial void OnShowUtilityChanged(bool value) => RefreshFilters();
    partial void OnShowPovChanged(bool value)
    {
        HasPovCamera = value && PovCameraPlayer is not null;
    }
    partial void OnAliveOnlyChanged(bool value) => RefreshMapPlayers();
    partial void OnTeamFilterChanged(TeamSide? value) => RefreshMapPlayers();
    partial void OnShowTrailsChanged(bool value) => RefreshMapPlayers();
    partial void OnTrailSamplesChanged(int value) => RefreshMapPlayers();

    partial void OnProgressChanged(float value)
    {
        if (_suppressSeek || _playback.CurrentRound is null) return;
        var round = _playback.CurrentRound;
        var tick = round.StartTick + value * (round.EndTick - round.StartTick);
        _playback.SeekToTick(tick);
    }

    private async Task LoadRoundAsync(int roundNumber)
    {
        if (_match is null || _matchInfo is null) return;

        var round = _match.Rounds.FirstOrDefault(r => r.RoundNumber == roundNumber);
        if (round is null) return;

        PausePlayback();
        RoundLabel = $"Round {roundNumber}";

        if (string.IsNullOrEmpty(_matchInfo.PositionStreamPath)
            || !File.Exists(_matchInfo.PositionStreamPath))
        {
            _roundSamples = [];
            StatusMessage = "No movement data for this match. Remove it and re-import the demo.";
        }
        else
        {
            _roundSamples = await _positionStore.ReadRoundAsync(
                _matchInfo.PositionStreamPath,
                round.StartTick,
                round.EndTick);

            if (_roundSamples.Count == 0)
            {
                StatusMessage =
                    $"Round {roundNumber}: no position samples in range. Re-import the demo to rebuild movement data.";
            }
            else
            {
                StatusMessage = $"Round {roundNumber} — {_roundSamples.Count} samples, ready";
            }
        }

        _playback.LoadRound(_match, round, _roundSamples);
        TrailSource = _roundSamples;
        RefreshEconomy(round);
        RefreshFilters();
        RefreshMapPlayers();
        RebuildTimeline();
        SyncFromEngine();
    }

    private async Task LoadMapAsync(string mapName)
    {
        ClearFloorImages();
        MapImage?.Dispose();
        MapImage = null;
        Transformer = null;

        var def = await _mapProvider.GetByMapNameAsync(mapName)
                  ?? new MapDefinition
                  {
                      Id = "fallback",
                      DisplayName = mapName,
                      ImageFileName = "test_map.png",
                      OriginX = -2000,
                      OriginY = 2000,
                      Scale = 4f,
                      ImageWidth = 1024,
                      ImageHeight = 1024
                  };

        MapDefinition = def;
        Transformer = new MapCoordinateTransformer(def);

        foreach (var floor in def.Floors)
        {
            if (floor.ImageFileName is not { Length: > 0 } name || name == def.ImageFileName
                || _floorImages.ContainsKey(name))
                continue;

            var path = _mapProvider.ResolveImagePath(new MapDefinition { ImageFileName = name });
            if (File.Exists(path))
            {
                try
                {
                    _floorImages[name] = new Bitmap(path);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Could not load radar {name}: {ex.Message}");
                }
            }
        }

        var imagePath = _mapProvider.ResolveImagePath(def);
        var candidates = new[]
        {
            imagePath,
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "radars", def.ImageFileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", def.ImageFileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "test_map.png")
        };

        // Prefer file system copies synced from bundled assets.
        foreach (var path in candidates.Where(File.Exists))
        {
            try
            {
                await using var stream = File.OpenRead(path);
                MapImage = new Bitmap(stream);
                break;
            }
            catch
            {
                // try next
            }
        }

        if (MapImage is null)
        {
            try
            {
                var uri = new Uri($"avares://RoundLab.Desktop/Assets/Maps/radars/{def.ImageFileName}");
                if (Avalonia.Platform.AssetLoader.Exists(uri))
                {
                    await using var stream = Avalonia.Platform.AssetLoader.Open(uri);
                    MapImage = new Bitmap(stream);
                }
                else
                {
                    var fallback = new Uri("avares://RoundLab.Desktop/Assets/Maps/test_map.png");
                    if (Avalonia.Platform.AssetLoader.Exists(fallback))
                    {
                        await using var stream = Avalonia.Platform.AssetLoader.Open(fallback);
                        MapImage = new Bitmap(stream);
                    }
                }
            }
            catch
            {
                // Missing map assets are non-fatal.
            }
        }
    }

    [RelayCommand]
    private void TogglePlayPause()
    {
        if (!HasMatch) return;
        _playback.TogglePlayPause();
        if (_playback.IsPlaying)
        {
            _lastTickUtc = DateTime.UtcNow;
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }

        SyncFromEngine();
    }

    [RelayCommand]
    private void SeekBack() => SeekRelativeTicks(-(_match?.TickRate ?? 64));

    [RelayCommand]
    private void SeekForward() => SeekRelativeTicks(_match?.TickRate ?? 64);

    [RelayCommand]
    private void PrevEvent()
    {
        _playback.SeekToPreviousEvent();
        SyncFromEngine();
    }

    [RelayCommand]
    private void NextEvent()
    {
        _playback.SeekToNextEvent();
        SyncFromEngine();
    }

    [RelayCommand]
    private void PrevRound()
    {
        if (SelectedRound is null || Rounds.Count == 0) return;
        var idx = Rounds.IndexOf(SelectedRound);
        if (idx > 0) SelectedRound = Rounds[idx - 1];
    }

    [RelayCommand]
    private void NextRound()
    {
        if (SelectedRound is null || Rounds.Count == 0) return;
        var idx = Rounds.IndexOf(SelectedRound);
        if (idx < Rounds.Count - 1) SelectedRound = Rounds[idx + 1];
    }

    [RelayCommand]
    private void SetSpeed(string? speedText)
    {
        if (double.TryParse(speedText, out var s))
            Speed = s;
    }

    [RelayCommand]
    private void FitMap() => RequestFitMap?.Invoke();

    [RelayCommand]
    private void SeekToMarker(TimelineMarkerViewModel? marker)
    {
        if (marker is null) return;
        _playback.SeekToTick(marker.Tick);
        SyncFromEngine();
        if (marker.Event is not null)
            SelectedEvent = marker.Event;
    }

    [RelayCommand]
    private async Task AddAnnotationAsync()
    {
        if (_match is null || string.IsNullOrWhiteSpace(AnnotationTitle)) return;

        var annotation = new Annotation
        {
            MatchId = _match.MatchId,
            RoundNumber = _playback.CurrentRound?.RoundNumber,
            Tick = (int)_playback.CurrentTick,
            TimeSeconds = (float)_playback.CurrentTime.TotalSeconds,
            PlayerId = SelectedPlayerId,
            EventId = SelectedEvent?.Id,
            Title = AnnotationTitle.Trim(),
            Description = AnnotationDescription.Trim(),
            Category = AnnotationCategory
        };

        await _annotations.UpsertAsync(annotation);
        _match.Annotations.Add(annotation);
        Annotations.Add(annotation);
        AnnotationTitle = string.Empty;
        AnnotationDescription = string.Empty;
        RebuildTimeline();
        StatusMessage = "Annotation saved.";
    }

    [RelayCommand]
    private async Task DeleteAnnotationAsync()
    {
        if (SelectedAnnotation is null || _match is null) return;
        var id = SelectedAnnotation.Id;
        await _annotations.DeleteAsync(id);
        _match.Annotations.RemoveAll(a => a.Id == id);
        Annotations.Remove(SelectedAnnotation);
        SelectedAnnotation = null;
        RebuildTimeline();
        StatusMessage = "Annotation deleted.";
    }

    [RelayCommand]
    private async Task ExportRoundAsync()
    {
        if (_match is null || SelectedRound is null) return;
        var top = GetTopLevel();
        if (top is null) return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export round package",
            SuggestedFileName = $"{_match.MapName}_R{SelectedRound.RoundNumber}.roundlab",
            FileTypeChoices =
            [
                new FilePickerFileType("RoundLab package") { Patterns = ["*.roundlab"] }
            ]
        });

        if (file is null) return;
        var path = file.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;

        await _exportService.ExportRoundAsync(_match, SelectedRound.RoundNumber, path);
        StatusMessage = $"Exported {Path.GetFileName(path)}";
    }

    [RelayCommand]
    private async Task SnapshotMapAsync()
    {
        if (RequestMapSnapshotAsync is not null)
            await RequestMapSnapshotAsync();
    }

    public void PausePlayback()
    {
        _playback.Pause();
        _timer.Stop();
        IsPlaying = false;
    }

    public void SeekRelativeTicks(float delta)
    {
        _playback.SeekRelative(delta);
        SyncFromEngine();
    }

    public void HandleKey(string key, bool shift)
    {
        switch (key)
        {
            case "Space":
                TogglePlayPause();
                break;
            case "Left":
                if (shift) PrevEvent();
                else SeekBack();
                break;
            case "Right":
                if (shift) NextEvent();
                else SeekForward();
                break;
            case "Up":
                PrevRound();
                break;
            case "Down":
                NextRound();
                break;
            case "F":
                FitMap();
                break;
            case "D1":
                Speed = 0.25;
                break;
            case "D2":
                Speed = 0.5;
                break;
            case "D3":
                Speed = 1.0;
                break;
            case "D4":
                Speed = 2.0;
                break;
            case "D5":
                Speed = 4.0;
                break;
            case "D6":
                Speed = 8.0;
                break;
        }
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var delta = now - _lastTickUtc;
        _lastTickUtc = now;
        _playback.Advance(delta);
        SyncFromEngine();
    }

    private void OnPlaybackStateChanged()
    {
        Dispatcher.UIThread.Post(SyncFromEngine);
    }

    private void OnImportantEvent(DemoEvent evt)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SelectedEvent = evt;
            StatusMessage = $"Paused on {evt.Type}";
            SyncFromEngine();
        });
    }

    private void SyncFromEngine()
    {
        _suppressSeek = true;
        try
        {
        IsPlaying = _playback.IsPlaying;
        PlayPauseLabel = IsPlaying ? "Pause" : "Play";
        CurrentTick = _playback.CurrentTick;
        Progress = _playback.Progress;
        TimeText = _playback.CurrentTime.ToString(@"mm\:ss\.ff");
        if (!_playback.IsPlaying)
            _timer.Stop();
        RefreshMapPlayers();
        UpdateBombPosition();
        RefreshKillfeed();
        }
        finally
        {
            _suppressSeek = false;
        }
    }

    private void RefreshFilters()
    {
        if (_match is null || _playback.CurrentRound is null)
        {
            VisibleEvents = [];
            MapEvents = [];
            return;
        }

        var types = new HashSet<DemoEventType>();
        if (FilterKills)
        {
            types.Add(DemoEventType.Kill);
            types.Add(DemoEventType.PlayerDeath);
        }

        if (FilterUtility)
        {
            types.Add(DemoEventType.GrenadeThrow);
            types.Add(DemoEventType.GrenadeDetonate);
            types.Add(DemoEventType.Flash);
        }

        if (FilterBomb)
        {
            types.Add(DemoEventType.BombPlant);
            types.Add(DemoEventType.BombDefuse);
            types.Add(DemoEventType.BombExplosion);
            types.Add(DemoEventType.BombPickup);
            types.Add(DemoEventType.BombDrop);
            types.Add(DemoEventType.BombBeginPlant);
            types.Add(DemoEventType.BombBeginDefuse);
            types.Add(DemoEventType.BombAbortPlant);
            types.Add(DemoEventType.BombAbortDefuse);
        }

        if (FilterDamage)
            types.Add(DemoEventType.Damage);

        if (FilterShots)
            types.Add(DemoEventType.BulletImpact);

        var criteria = new EventFilterCriteria
        {
            EventTypes = types.Count > 0 ? types : null,
            Team = TeamFilter
        };

        var roundNum = _playback.CurrentRound.RoundNumber;
        var roundEvents = _match.Events.Where(e => e.RoundNumber == roundNum);
        VisibleEvents = _filterService.Filter(roundEvents, criteria);

        // Map overlays also need weapon-fire aim streaks and smoke detonates for occupancy.
        var mapTypes = new HashSet<DemoEventType>(types);
        if (ShowShots || FilterShots)
        {
            mapTypes.Add(DemoEventType.BulletImpact);
            mapTypes.Add(DemoEventType.WeaponFire);
            mapTypes.Add(DemoEventType.Damage);
        }

        if (ShowUtility || FilterUtility)
        {
            mapTypes.Add(DemoEventType.GrenadeThrow);
            mapTypes.Add(DemoEventType.GrenadeDetonate);
            mapTypes.Add(DemoEventType.Flash);
        }

        if (FilterBomb || ShowUtility)
        {
            mapTypes.Add(DemoEventType.BombBeginPlant);
            mapTypes.Add(DemoEventType.BombBeginDefuse);
            mapTypes.Add(DemoEventType.BombPlant);
            mapTypes.Add(DemoEventType.BombDefuse);
            mapTypes.Add(DemoEventType.BombExplosion);
            mapTypes.Add(DemoEventType.BombPickup);
            mapTypes.Add(DemoEventType.BombDrop);
        }

        MapEvents = mapTypes.Count == 0
            ? VisibleEvents
            : _filterService.Filter(roundEvents, new EventFilterCriteria
            {
                EventTypes = mapTypes,
                Team = TeamFilter
            });

        RebuildTimeline();
    }

    private void RefreshMapPlayers()
    {
        var states = _playback.GetPlayerStates();
        var criteria = new EventFilterCriteria
        {
            AliveOnly = AliveOnly,
            Team = TeamFilter
        };

        MapPlayers = _filterService.FilterPlayers(states, criteria);

        // Sync side list
        var byId = states.ToDictionary(s => s.PlayerId);
        foreach (var existing in Players.ToList())
        {
            if (!byId.ContainsKey(existing.PlayerId))
                Players.Remove(existing);
        }

        foreach (var state in states.OrderBy(s => s.Team).ThenBy(s => s.Name))
        {
            var item = Players.FirstOrDefault(p => p.PlayerId == state.PlayerId);
            if (item is null)
            {
                item = new PlayerListItemViewModel(state)
                {
                    IsSelected = SelectedPlayerId == state.PlayerId
                };
                Players.Add(item);
            }
            else
            {
                item.Update(state);
                item.IsSelected = SelectedPlayerId == state.PlayerId;
            }

            _roundEconomyByPlayer.TryGetValue(state.PlayerId, out var eco);
            item.ApplyEconomy(eco);
        }

        if (_pendingPovPlayerId is int pendingId)
        {
            var pending = Players.FirstOrDefault(p => p.PlayerId == pendingId);
            if (pending is not null)
            {
                SelectedPlayer = pending;
                _pendingPovPlayerId = null;
            }
        }

        UpdatePovCamera(states);
    }

    private void UpdatePovCamera(IReadOnlyList<InterpolatedPlayerState> states)
    {
        PovScenePlayers = states;
        if (SelectedPlayerId is int id)
        {
            PovCameraPlayer = states.FirstOrDefault(s => s.PlayerId == id);
            HasPovCamera = PovCameraPlayer is not null && ShowPov;
            if (PovCameraPlayer is not null)
            {
                PovTitle = $"POV · {PovCameraPlayer.Name}";
                PovSubtitle = string.IsNullOrEmpty(RecordingKindText)
                    ? $"{PovCameraPlayer.View.Yaw:0}° / {PovCameraPlayer.View.Pitch:0}°"
                    : $"{RecordingKindText}  ·  {PovCameraPlayer.View.Yaw:0}° / {PovCameraPlayer.View.Pitch:0}°";
            }
        }
        else
        {
            PovCameraPlayer = null;
            HasPovCamera = false;
            PovTitle = "POV";
            PovSubtitle = "Select a player";
        }
    }

    private void RefreshEconomy(RoundData round)
    {
        var snapshot = _economyProjection.Project(round, _playerLookup);
        _roundEconomyByPlayer = snapshot.Players.ToDictionary(p => p.PlayerId);
        EconomySummaryText = snapshot.SummaryText;
        CtEconomyText = $"CT  equip ${snapshot.CounterTerroristEquipValue:N0}  ·  cash ${snapshot.CounterTerroristMoney:N0}";
        TEconomyText = $"T  equip ${snapshot.TerroristEquipValue:N0}  ·  cash ${snapshot.TerroristMoney:N0}";
    }

    private void RefreshKillfeed()
    {
        if (_match is null || _playback.CurrentRound is null)
        {
            KillfeedEntries = [];
            HasKillfeed = false;
            return;
        }

        var entries = _killfeedService.GetEntries(
            _match.Events,
            _playerLookup,
            _playback.CurrentRound.RoundNumber,
            _playback.CurrentTick,
            MatchTickRate,
            roundSides: _playback.CurrentRound.PlayerSides);

        var existing = KillfeedEntries.ToDictionary(e => e.EventId);
        var next = new List<KillfeedItemViewModel>(entries.Count);
        foreach (var entry in entries)
        {
            if (existing.TryGetValue(entry.Event.Id, out var vm))
            {
                vm.Update(entry);
                next.Add(vm);
            }
            else
            {
                next.Add(new KillfeedItemViewModel(entry));
            }
        }

        KillfeedEntries = next;
        HasKillfeed = next.Count > 0;
    }

    private void UpdateBombPosition()
    {
        if (_match is null || _playback.CurrentRound is null)
        {
            BombPosition = null;
            BombCarrierPlayerId = null;
            return;
        }

        var round = _playback.CurrentRound.RoundNumber;
        var tick = _playback.CurrentTick;
        var plant = _match.Events
            .Where(e => e.RoundNumber == round
                        && e.Type == DemoEventType.BombPlant
                        && e.Tick <= tick
                        && e.Position is not null)
            .OrderByDescending(e => e.Tick)
            .FirstOrDefault();

        var cleared = _match.Events.Any(e =>
            e.RoundNumber == round
            && e.Tick <= tick
            && e.Type is DemoEventType.BombDefuse or DemoEventType.BombExplosion);

        BombPosition = plant is not null && !cleared ? plant.Position : null;

        // Carrier: last pickup before tick, without intervening drop/plant.
        if (plant is not null && !cleared)
        {
            BombCarrierPlayerId = null;
            return;
        }

        int? carrier = null;
        foreach (var e in _match.Events
                     .Where(e => e.RoundNumber == round && e.Tick <= tick)
                     .OrderBy(e => e.Tick))
        {
            switch (e.Type)
            {
                case DemoEventType.BombPickup:
                    carrier = e.ActorPlayerId;
                    break;
                case DemoEventType.BombDrop:
                case DemoEventType.BombPlant:
                case DemoEventType.BombExplosion:
                    carrier = null;
                    break;
            }
        }

        BombCarrierPlayerId = carrier;
    }

    private void RebuildTimeline()
    {
        if (_match is null || _playback.CurrentRound is null)
        {
            TimelineMarkers = [];
            return;
        }

        var round = _playback.CurrentRound;
        var span = Math.Max(1, round.EndTick - round.StartTick);
        float Prog(int tick) => (tick - round.StartTick) / (float)span;

        var markers = new List<TimelineMarkerViewModel>();
        foreach (var e in VisibleEvents)
        {
            var kind = e.Type switch
            {
                DemoEventType.Kill or DemoEventType.PlayerDeath => "kill",
                DemoEventType.GrenadeThrow or DemoEventType.GrenadeDetonate or DemoEventType.Flash => "utility",
                DemoEventType.BombPlant or DemoEventType.BombDefuse or DemoEventType.BombExplosion
                    or DemoEventType.BombPickup or DemoEventType.BombDrop
                    or DemoEventType.BombBeginPlant or DemoEventType.BombBeginDefuse
                    or DemoEventType.BombAbortPlant or DemoEventType.BombAbortDefuse => "bomb",
                DemoEventType.BulletImpact or DemoEventType.Damage or DemoEventType.WeaponFire => "shot",
                DemoEventType.RoundStart or DemoEventType.RoundEnd or DemoEventType.FreezeTimeEnd => "round",
                _ => "other"
            };
            markers.Add(new TimelineMarkerViewModel(e, Prog(e.Tick), e.Type.ToString(), kind));
        }

        foreach (var a in Annotations.Where(a =>
                     a.RoundNumber == round.RoundNumber
                     || (a.Tick is int t && t >= round.StartTick && t <= round.EndTick)))
        {
            var tick = a.Tick ?? round.StartTick;
            markers.Add(new TimelineMarkerViewModel(a, Prog(tick), a.Title));
        }

        TimelineMarkers = markers;
    }

    private static string FormatEvent(DemoEvent e)
    {
        return $"{e.Type} @ tick {e.Tick}\n" +
               $"Round {e.RoundNumber}  t={e.TimeSeconds:F1}s\n" +
               $"Actor={e.ActorPlayerId}  Target={e.TargetPlayerId}\n" +
               $"Weapon={e.Weapon}  Utility={e.UtilityType}\n" +
               $"HS={e.Headshot}  WB={e.Wallbang}  Trade={e.IsTraded}  Opening={e.IsOpeningKill}\n" +
               $"{e.Notes}";
    }

    private static Avalonia.Controls.TopLevel? GetTopLevel()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            return desktop.MainWindow;
        return null;
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _playback.StateChanged -= OnPlaybackStateChanged;
        _playback.ImportantEventReached -= OnImportantEvent;
        ClearFloorImages();
        MapImage?.Dispose();
    }
}
