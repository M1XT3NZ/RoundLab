using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;
using DomainV3 = RoundLab.Domain.Models.Vector3;
using PovViewControl = RoundLab.Desktop.Controls.PovViewControl;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// POV host — reliable 2D first-person reconstruction + yaw-aligned radar inset.
/// Fake 3D/map-mesh experiments were removed; real CS geometry needs BSP/VPK data we don't ship.
/// </summary>
public sealed class PovPanel : Panel
{
    public static readonly StyledProperty<InterpolatedPlayerState?> CameraPlayerProperty =
        AvaloniaProperty.Register<PovPanel, InterpolatedPlayerState?>(nameof(CameraPlayer));

    public static readonly StyledProperty<IReadOnlyList<InterpolatedPlayerState>?> PlayersProperty =
        AvaloniaProperty.Register<PovPanel, IReadOnlyList<InterpolatedPlayerState>?>(nameof(Players));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<PovPanel, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<PovPanel, string?>(nameof(Subtitle));

    public static readonly StyledProperty<DomainV3?> BombPositionProperty =
        AvaloniaProperty.Register<PovPanel, DomainV3?>(nameof(BombPosition));

    public static readonly StyledProperty<MapDefinition?> MapDefinitionProperty =
        AvaloniaProperty.Register<PovPanel, MapDefinition?>(nameof(MapDefinition));

    public static readonly StyledProperty<Bitmap?> MapImageProperty =
        AvaloniaProperty.Register<PovPanel, Bitmap?>(nameof(MapImage));

    private readonly PovViewControl _view;

    private PovGlControl? _geometryView;
    private MapDefinition? _loadedMap;

    private async void LoadGeometry(MapDefinition? map)
    {
        _loadedMap = map;
        if (_geometryView is { } previous) Children.Remove(previous);
        _geometryView = null;
        _view.IsVisible = true;
        if (map is null || Path.GetFileName(map.Id) != map.Id) return;
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "RoundLab", "maps", "geometry", map.Id + ".stl");

        try
        {
            var mesh = await Task.Run(() => InstalledMap.Load(map.Id == "fallback" ? map.DisplayName : map.Id)
                ?? (File.Exists(path) ? MapGeometry.Load(path) : null));
            if (mesh is null) return;
            if (_loadedMap != map || _geometryView != null) return;
            var control = new PovGlControl { Geometry = mesh };
            control.GlFailed += (_, _) =>
            {
                if (_geometryView != control) return;
                _view.IsVisible = true;
                control.IsVisible = false;
            };
            _geometryView = control;
            PushBindings();
            Children.Add(control);
            _view.IsVisible = false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    static PovPanel()
    {
        CameraPlayerProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
        PlayersProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
        TitleProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
        SubtitleProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
        BombPositionProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
        MapDefinitionProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
        MapImageProperty.Changed.AddClassHandler<PovPanel>((p, _) => p.PushBindings());
    }

    public PovPanel()
    {
        Background = new SolidColorBrush(Color.Parse("#0B0B0C"));
        _view = new PovViewControl
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };
        Children.Add(_view);
    }

    public InterpolatedPlayerState? CameraPlayer
    {
        get => GetValue(CameraPlayerProperty);
        set => SetValue(CameraPlayerProperty, value);
    }

    public IReadOnlyList<InterpolatedPlayerState>? Players
    {
        get => GetValue(PlayersProperty);
        set => SetValue(PlayersProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public DomainV3? BombPosition
    {
        get => GetValue(BombPositionProperty);
        set => SetValue(BombPositionProperty, value);
    }

    public MapDefinition? MapDefinition
    {
        get => GetValue(MapDefinitionProperty);
        set => SetValue(MapDefinitionProperty, value);
    }

    public Bitmap? MapImage
    {
        get => GetValue(MapImageProperty);
        set => SetValue(MapImageProperty, value);
    }

    private void PushBindings()
    {
        if (_loadedMap != MapDefinition) LoadGeometry(MapDefinition);
        if (_geometryView is { } gl)
        {
            gl.CameraPlayer = CameraPlayer;
            gl.Players = Players;
            gl.BombPosition = BombPosition;
        }
        _view.CameraPlayer = CameraPlayer;
        _view.Players = Players;
        _view.BombPosition = BombPosition;
        _view.MapDefinition = MapDefinition;
        _view.MapImage = MapImage;
        _view.Title = Title;
        _view.Subtitle = Subtitle;
        _view.InvalidateVisual();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rect = new Rect(finalSize);
        foreach (var child in Children)
            child.Arrange(rect);
        return finalSize;
    }
}
