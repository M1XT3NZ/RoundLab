using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoundLab.Application.Analysis;
using RoundLab.Application.Services;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.Controls;

public sealed class TacticalMapControl : Control
{
    public static readonly StyledProperty<MapDefinition?> MapDefinitionProperty =
        AvaloniaProperty.Register<TacticalMapControl, MapDefinition?>(nameof(MapDefinition));

    public static readonly StyledProperty<Bitmap?> MapImageProperty =
        AvaloniaProperty.Register<TacticalMapControl, Bitmap?>(nameof(MapImage));

    public static readonly StyledProperty<IReadOnlyList<InterpolatedPlayerState>?> PlayersProperty =
        AvaloniaProperty.Register<TacticalMapControl, IReadOnlyList<InterpolatedPlayerState>?>(nameof(Players));

    public static readonly StyledProperty<IReadOnlyList<DemoEvent>?> EventsProperty =
        AvaloniaProperty.Register<TacticalMapControl, IReadOnlyList<DemoEvent>?>(nameof(Events));

    public static readonly StyledProperty<IReadOnlyList<Annotation>?> AnnotationsProperty =
        AvaloniaProperty.Register<TacticalMapControl, IReadOnlyList<Annotation>?>(nameof(Annotations));

    public static readonly StyledProperty<IReadOnlyList<PositionSample>?> TrailSourceProperty =
        AvaloniaProperty.Register<TacticalMapControl, IReadOnlyList<PositionSample>?>(nameof(TrailSource));

    public static readonly StyledProperty<IMapCoordinateTransformer?> TransformerProperty =
        AvaloniaProperty.Register<TacticalMapControl, IMapCoordinateTransformer?>(nameof(Transformer));

    public static readonly StyledProperty<int?> SelectedPlayerIdProperty =
        AvaloniaProperty.Register<TacticalMapControl, int?>(nameof(SelectedPlayerId));

    public static readonly StyledProperty<bool> ShowTrailsProperty =
        AvaloniaProperty.Register<TacticalMapControl, bool>(nameof(ShowTrails), true);

    public static readonly StyledProperty<int> TrailSamplesProperty =
        AvaloniaProperty.Register<TacticalMapControl, int>(nameof(TrailSamples), 32);

    public static readonly StyledProperty<Vector3?> BombPositionProperty =
        AvaloniaProperty.Register<TacticalMapControl, Vector3?>(nameof(BombPosition));

    public static readonly StyledProperty<float> CurrentTickProperty =
        AvaloniaProperty.Register<TacticalMapControl, float>(nameof(CurrentTick));

    public static readonly StyledProperty<bool> ShowUtilityProperty =
        AvaloniaProperty.Register<TacticalMapControl, bool>(nameof(ShowUtility), true);

    public static readonly StyledProperty<int> TickRateProperty =
        AvaloniaProperty.Register<TacticalMapControl, int>(nameof(TickRate), 64);

    public static readonly StyledProperty<bool> ShowShotsProperty =
        AvaloniaProperty.Register<TacticalMapControl, bool>(nameof(ShowShots), true);

    public static readonly StyledProperty<bool> ShowViewConesProperty =
        AvaloniaProperty.Register<TacticalMapControl, bool>(nameof(ShowViewCones), true);

    public static readonly StyledProperty<int?> BombCarrierPlayerIdProperty =
        AvaloniaProperty.Register<TacticalMapControl, int?>(nameof(BombCarrierPlayerId));

    private static readonly Color CtColor = Color.Parse("#5E98D9");
    private static readonly Color TColor = Color.Parse("#DE9B35");
    private static readonly Color DangerColor = Color.Parse("#C44B4B");
    private static readonly Color TextColor = Color.Parse("#E8E8EA");
    private static readonly Color MutedColor = Color.Parse("#9A9AA0");
    private static readonly Color PanelColor = Color.Parse("#141416");
    private static readonly Color BorderColor = Color.Parse("#2A2A2E");
    private static readonly Color SmokeColor = Color.Parse("#A8B0B8");
    private static readonly Color FlashColor = Color.Parse("#F2F2F0");
    private static readonly Color HeColor = Color.Parse("#C44B4B");
    private static readonly Color FireColor = Color.Parse("#E07A2F");
    private static readonly Color DecoyColor = Color.Parse("#7A8A6A");
    private static readonly Color BombYellow = Color.Parse("#D4C24A");

    // Approximate CS2 world-unit radii for tactical overlays.
    private const float SmokeWorldRadius = 144f;
    private const float HeBlastWorldRadius = 175f;
    private const float FlashWorldRadius = 110f;
    private const float FireWorldRadius = 100f;
    private const float SmokeDurationSeconds = 18f;
    private const float FireDurationSeconds = 7f;
    private const float HeFlashDurationSeconds = 1.2f;

    private double _zoom = 1.0;
    private double _panX;
    private double _panY;
    private bool _panning;
    private Point _lastPointer;
    private bool _fitted;

    static TacticalMapControl()
    {
        AffectsRender<TacticalMapControl>(
            MapDefinitionProperty, MapImageProperty, PlayersProperty, EventsProperty,
            AnnotationsProperty, TrailSourceProperty, TransformerProperty, SelectedPlayerIdProperty,
            ShowTrailsProperty, TrailSamplesProperty, BombPositionProperty, CurrentTickProperty,
            ShowUtilityProperty, TickRateProperty, ShowShotsProperty, ShowViewConesProperty,
            BombCarrierPlayerIdProperty);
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

    public IReadOnlyList<InterpolatedPlayerState>? Players
    {
        get => GetValue(PlayersProperty);
        set => SetValue(PlayersProperty, value);
    }

    public IReadOnlyList<DemoEvent>? Events
    {
        get => GetValue(EventsProperty);
        set => SetValue(EventsProperty, value);
    }

    public IReadOnlyList<Annotation>? Annotations
    {
        get => GetValue(AnnotationsProperty);
        set => SetValue(AnnotationsProperty, value);
    }

    public IReadOnlyList<PositionSample>? TrailSource
    {
        get => GetValue(TrailSourceProperty);
        set => SetValue(TrailSourceProperty, value);
    }

    public IMapCoordinateTransformer? Transformer
    {
        get => GetValue(TransformerProperty);
        set => SetValue(TransformerProperty, value);
    }

    public int? SelectedPlayerId
    {
        get => GetValue(SelectedPlayerIdProperty);
        set => SetValue(SelectedPlayerIdProperty, value);
    }

    public bool ShowTrails
    {
        get => GetValue(ShowTrailsProperty);
        set => SetValue(ShowTrailsProperty, value);
    }

    public int TrailSamples
    {
        get => GetValue(TrailSamplesProperty);
        set => SetValue(TrailSamplesProperty, value);
    }

    public Vector3? BombPosition
    {
        get => GetValue(BombPositionProperty);
        set => SetValue(BombPositionProperty, value);
    }

    public float CurrentTick
    {
        get => GetValue(CurrentTickProperty);
        set => SetValue(CurrentTickProperty, value);
    }

    public bool ShowUtility
    {
        get => GetValue(ShowUtilityProperty);
        set => SetValue(ShowUtilityProperty, value);
    }

    public int TickRate
    {
        get => GetValue(TickRateProperty);
        set => SetValue(TickRateProperty, value);
    }

    public bool ShowShots
    {
        get => GetValue(ShowShotsProperty);
        set => SetValue(ShowShotsProperty, value);
    }

    public bool ShowViewCones
    {
        get => GetValue(ShowViewConesProperty);
        set => SetValue(ShowViewConesProperty, value);
    }

    public int? BombCarrierPlayerId
    {
        get => GetValue(BombCarrierPlayerIdProperty);
        set => SetValue(BombCarrierPlayerIdProperty, value);
    }

    public void FitToWindow()
    {
        var (mapW, mapH) = GetMapSize();
        if (mapW <= 0 || mapH <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        var scaleX = Bounds.Width / mapW;
        var scaleY = Bounds.Height / mapH;
        _zoom = Math.Min(scaleX, scaleY);
        _panX = (Bounds.Width - mapW * _zoom) * 0.5;
        _panY = (Bounds.Height - mapH * _zoom) * 0.5;
        _fitted = true;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var pos = e.GetPosition(this);
        var factor = e.Delta.Y > 0 ? 1.12 : 1 / 1.12;
        ZoomAt(pos, factor);
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _panning = true;
            _lastPointer = e.GetPosition(this);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_panning) return;
        var pos = e.GetPosition(this);
        _panX += pos.X - _lastPointer.X;
        _panY += pos.Y - _lastPointer.Y;
        _lastPointer = pos;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panning)
        {
            _panning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!_fitted && e.NewSize.Width > 0 && e.NewSize.Height > 0)
            FitToWindow();
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(new SolidColorBrush(PanelColor), bounds);

        if (!_fitted && bounds.Width > 0 && bounds.Height > 0)
            FitToWindow();

        using var transform = context.PushTransform(
            Matrix.CreateScale(_zoom, _zoom) * Matrix.CreateTranslation(_panX, _panY));

        var (mapW, mapH) = GetMapSize();
        var mapRect = new Rect(0, 0, mapW, mapH);

        if (MapImage is not null)
        {
            context.DrawImage(MapImage, mapRect);
        }
        else
        {
            DrawFallbackGrid(context, mapRect);
        }

        context.DrawRectangle(null, new Pen(new SolidColorBrush(BorderColor), 1 / Math.Max(_zoom, 0.01)), mapRect);

        var transformer = Transformer ?? (MapDefinition is not null
            ? new MapCoordinateTransformer(MapDefinition)
            : null);

        if (transformer is null)
            return;

        if (ShowTrails && TrailSource is { Count: > 0 } && Players is not null)
            DrawTrails(context, transformer, mapW, mapH);

        if (Events is not null && ShowUtility)
            DrawUtilityOverlays(context, transformer, mapW, mapH);

        if (Events is not null && ShowShots)
            DrawShotLines(context, transformer, mapW, mapH);

        if (Events is not null)
        {
            DrawBombActions(context, transformer, mapW, mapH);
            DrawDamageFloats(context, transformer, mapW, mapH);
            DrawEvents(context, transformer, mapW, mapH);
        }

        if (BombPosition is { } bomb)
        {
            var pt = WorldToPixel(transformer, bomb, mapW, mapH);
            DrawBomb(context, pt, planted: true);
        }

        if (Annotations is not null)
            DrawAnnotations(context, transformer, mapW, mapH);

        if (Players is not null)
            DrawPlayers(context, transformer, mapW, mapH);
    }

    private void ZoomAt(Point screenPoint, double factor)
    {
        var newZoom = Math.Clamp(_zoom * factor, 0.15, 12);
        var wx = (screenPoint.X - _panX) / _zoom;
        var wy = (screenPoint.Y - _panY) / _zoom;
        _zoom = newZoom;
        _panX = screenPoint.X - wx * _zoom;
        _panY = screenPoint.Y - wy * _zoom;
        InvalidateVisual();
    }

    private (double W, double H) GetMapSize()
    {
        if (MapImage is not null)
            return (MapImage.PixelSize.Width, MapImage.PixelSize.Height);
        if (MapDefinition is not null)
            return (MapDefinition.ImageWidth, MapDefinition.ImageHeight);
        return (1024, 1024);
    }

    private static Point WorldToPixel(
        IMapCoordinateTransformer transformer,
        Vector3 world,
        double mapW,
        double mapH)
    {
        var mp = transformer.WorldToMap(world);
        // MapPoint is in image pixel space relative to origin after scale.
        // Clamp lightly for drawing.
        return new Point(mp.X, mp.Y);
    }

    private static void DrawFallbackGrid(DrawingContext context, Rect mapRect)
    {
        context.FillRectangle(new SolidColorBrush(PanelColor), mapRect);
        var pen = new Pen(new SolidColorBrush(BorderColor), 1);
        const int step = 64;
        for (var x = 0.0; x <= mapRect.Width; x += step)
            context.DrawLine(pen, new Point(x, 0), new Point(x, mapRect.Height));
        for (var y = 0.0; y <= mapRect.Height; y += step)
            context.DrawLine(pen, new Point(0, y), new Point(mapRect.Width, y));

        var midPen = new Pen(new SolidColorBrush(MutedColor), 1);
        context.DrawLine(midPen, new Point(mapRect.Width / 2, 0), new Point(mapRect.Width / 2, mapRect.Height));
        context.DrawLine(midPen, new Point(0, mapRect.Height / 2), new Point(mapRect.Width, mapRect.Height / 2));
    }

    private void DrawTrails(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var samples = TrailSource!;
        var maxSamples = Math.Max(4, TrailSamples);
        var currentTick = CurrentTick;
        var smokes = Events is not null
            ? SmokeOccupancy.GetActiveSmokes(Events, currentTick, TickRate)
            : Array.Empty<ActiveSmoke>();

        foreach (var player in Players!)
        {
            var recent = samples
                .Where(s => s.PlayerId == player.PlayerId && s.Tick <= currentTick)
                .OrderByDescending(s => s.Tick)
                .Take(maxSamples)
                .OrderBy(s => s.Tick)
                .ToList();

            if (recent.Count < 2) continue;

            // Draw trail segments with reduced alpha while inside smoke.
            for (var i = 1; i < recent.Count; i++)
            {
                var a = recent[i - 1];
                var b = recent[i];
                var inside = SmokeOccupancy.IsInsideAny(b.Position, smokes)
                             || SmokeOccupancy.IsInsideAny(a.Position, smokes);
                var alpha = inside ? 0.18 : 0.55;
                var pen = new Pen(TeamBrush(player.Team, alpha), inside ? 1.1 : 1.5)
                {
                    DashStyle = inside ? new DashStyle([2, 3], 0) : null
                };
                context.DrawLine(
                    pen,
                    WorldToPixel(transformer, a.Position, mapW, mapH),
                    WorldToPixel(transformer, b.Position, mapW, mapH));
            }
        }
    }

    private void DrawUtilityOverlays(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var currentTick = CurrentTick;
        var tickRate = Math.Max(TickRate, 1);
        var scale = Math.Max(MapDefinition?.Scale ?? 5f, 0.1f);

        var throws = Events!
            .Where(e => e.Type == DemoEventType.GrenadeThrow && e.Tick <= currentTick && e.Position is not null)
            .OrderBy(e => e.Tick)
            .ToList();
        var detonates = Events!
            .Where(e => e.Type == DemoEventType.GrenadeDetonate && e.Position is not null)
            .OrderBy(e => e.Tick)
            .ToList();

        var pairedDetonates = new HashSet<long>();

        foreach (var throwEvt in throws)
        {
            var util = throwEvt.UtilityType ?? InferUtilityFromWeapon(throwEvt.Weapon);
            var color = UtilityAccent(util);
            var fromPt = WorldToPixel(transformer, throwEvt.Position!.Value, mapW, mapH);
            var detonate = FindMatchingDetonate(throwEvt, detonates, pairedDetonates);
            var endTick = detonate?.Tick ?? (throwEvt.Tick + (int)(tickRate * 3.5));
            var ageAfterLand = detonate is null
                ? (currentTick - throwEvt.Tick) / tickRate
                : (currentTick - detonate.Tick) / tickRate;

            if (detonate is not null && ageAfterLand > 10)
                continue;
            if (detonate is null && (currentTick - throwEvt.Tick) / tickRate > 4)
                continue;

            if (detonate is not null)
                pairedDetonates.Add(detonate.Id);

            var opacity = detonate is null || currentTick < detonate.Tick
                ? 0.85
                : Math.Clamp(1.0 - ageAfterLand / 10.0, 0.25, 0.75);

            var angles = throwEvt.ThrowAngles ?? InferThrowAngles(throwEvt);
            if (angles is { } view)
                DrawThrowDirection(context, fromPt, view, color, opacity);

            var path = BuildVisibleTrajectory(throwEvt, detonate, transformer, mapW, mapH, currentTick);
            if (path.Count >= 2)
            {
                DrawTrajectoryPolyline(context, path, color, opacity, dashed: currentTick < endTick);
                if (currentTick < endTick)
                    DrawProjectile(context, path[^1], util);
            }
            else if (detonate is not null)
            {
                var toPt = WorldToPixel(transformer, detonate.Position!.Value, mapW, mapH);
                if (currentTick < detonate.Tick)
                {
                    var t = (currentTick - throwEvt.Tick) / Math.Max(1f, detonate.Tick - throwEvt.Tick);
                    t = Math.Clamp(t, 0f, 1f);
                    DrawDashedArc(context, fromPt, toPt, color, opacity);
                    var mid = LerpPoint(fromPt, toPt, t);
                    mid = new Point(mid.X, mid.Y - Math.Sin(t * Math.PI) * (14 / Math.Max(_zoom, 0.5)));
                    DrawProjectile(context, mid, util);
                }
                else
                {
                    DrawDashedArc(
                        context,
                        fromPt,
                        toPt,
                        Color.FromArgb((byte)(opacity * 255), color.R, color.G, color.B),
                        opacity);
                }
            }

            if (throwEvt.BouncePositions is { Count: > 0 })
            {
                foreach (var bounce in throwEvt.BouncePositions)
                    DrawBounceMarker(context, WorldToPixel(transformer, bounce, mapW, mapH), color, opacity);
            }

            if (throwEvt.ThrowStrength is float strength && strength > 0)
                DrawThrowStrength(context, fromPt, strength, color, opacity);
        }

        foreach (var det in detonates)
        {
            if (det.Tick > currentTick) continue;
            var utility = det.UtilityType ?? InferUtilityFromWeapon(det.Weapon);
            var ageSeconds = (currentTick - det.Tick) / tickRate;
            var duration = utility switch
            {
                UtilityType.Smoke => SmokeDurationSeconds,
                UtilityType.Molotov or UtilityType.Incendiary => FireDurationSeconds,
                UtilityType.HeGrenade or UtilityType.Flashbang => HeFlashDurationSeconds,
                UtilityType.Decoy => 5f,
                _ => 2f
            };

            double life;
            if (det.EndTick is int expireTick && expireTick > det.Tick)
            {
                if (currentTick > expireTick) continue;
                var total = (expireTick - det.Tick) / (double)tickRate;
                var remaining = (expireTick - currentTick) / (double)tickRate;
                life = total > 0 ? remaining / total : 0;
                if (remaining < 1.2)
                    life = Math.Min(life, remaining / 1.2);
            }
            else
            {
                if (ageSeconds > duration) continue;
                life = 1.0 - ageSeconds / duration;
            }

            var pt = WorldToPixel(transformer, det.Position!.Value, mapW, mapH);

            switch (utility)
            {
                case UtilityType.Smoke:
                    DrawSmokeCloud(context, pt, WorldToPixels(SmokeWorldRadius, scale), life);
                    break;
                case UtilityType.Molotov:
                case UtilityType.Incendiary:
                    if (det.AreaPoints is { Count: > 0 })
                        DrawFireCells(context, transformer, det.AreaPoints, mapW, mapH, scale, life);
                    else
                        DrawFirePool(context, pt, WorldToPixels(FireWorldRadius, scale), life);
                    break;
                case UtilityType.HeGrenade:
                    DrawHeBlast(context, pt, WorldToPixels(HeBlastWorldRadius, scale), life);
                    break;
                case UtilityType.Flashbang:
                    DrawFlashBurst(context, pt, WorldToPixels(FlashWorldRadius, scale), life);
                    if (det.AffectedPlayerCount > 0 && ageSeconds <= 3)
                        DrawFlashBadge(context, pt, det.AffectedPlayerCount, det.MaxEffectDuration);
                    break;
                case UtilityType.Decoy:
                    DrawDecoyPulse(context, pt, WorldToPixels(40f, scale), life);
                    break;
            }
        }
    }

    private ViewAngles? InferThrowAngles(DemoEvent throwEvt)
    {
        if (throwEvt.InitialVelocity is { } vel && (vel.X != 0 || vel.Y != 0))
        {
            var yaw = MathF.Atan2(vel.Y, vel.X) * (180f / MathF.PI);
            var horiz = MathF.Sqrt(vel.X * vel.X + vel.Y * vel.Y);
            var pitch = horiz > 0.001f ? -MathF.Atan2(vel.Z, horiz) * (180f / MathF.PI) : 0f;
            return new ViewAngles(pitch, yaw);
        }

        if (throwEvt.ActorPlayerId is not int pid || TrailSource is null)
            return null;

        PositionSample? best = null;
        var bestDelta = int.MaxValue;
        foreach (var s in TrailSource)
        {
            if (s.PlayerId != pid) continue;
            var delta = Math.Abs(s.Tick - throwEvt.Tick);
            if (delta < bestDelta)
            {
                bestDelta = delta;
                best = s;
            }

            if (s.Tick > throwEvt.Tick + 64)
                break;
        }

        return bestDelta <= 48 ? best?.View : null;
    }

    private static List<Point> BuildVisibleTrajectory(
        DemoEvent throwEvt,
        DemoEvent? detonate,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH,
        float currentTick)
    {
        var points = new List<Point>();
        if (throwEvt.Trajectory is not { Count: > 0 })
            return points;

        var all = throwEvt.Trajectory;
        var visibleCount = all.Count;
        if (detonate is not null && currentTick < detonate.Tick)
        {
            var t = (currentTick - throwEvt.Tick) / Math.Max(1f, detonate.Tick - throwEvt.Tick);
            visibleCount = Math.Max(2, (int)Math.Ceiling(Math.Clamp(t, 0, 1) * all.Count));
        }
        else if (detonate is null)
        {
            var t = (currentTick - throwEvt.Tick) / Math.Max(1f, 64 * 2.5f);
            visibleCount = Math.Max(2, (int)Math.Ceiling(Math.Clamp(t, 0, 1) * all.Count));
        }

        visibleCount = Math.Min(visibleCount, all.Count);
        for (var i = 0; i < visibleCount; i++)
            points.Add(WorldToPixel(transformer, all[i], mapW, mapH));

        return points;
    }

    private static void DrawTrajectoryPolyline(
        DrawingContext context,
        IReadOnlyList<Point> points,
        Color color,
        double opacity,
        bool dashed)
    {
        if (points.Count < 2) return;
        var a = (byte)Math.Clamp((int)(opacity * 220), 40, 220);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)), dashed ? 1.6 : 1.8)
        {
            DashStyle = dashed ? new DashStyle([5, 3], 0) : null,
            LineJoin = PenLineJoin.Round
        };

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(points[0], false);
            for (var i = 1; i < points.Count; i++)
                ctx.LineTo(points[i]);
            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geo);
    }

    private void DrawThrowDirection(
        DrawingContext context,
        Point from,
        ViewAngles angles,
        Color color,
        double opacity)
    {
        var yawRad = angles.Yaw * (Math.PI / 180.0);
        var pitchRad = angles.Pitch * (Math.PI / 180.0);
        var length = (28 + Math.Clamp(12 - Math.Abs(angles.Pitch) * 0.15, 0, 12)) / Math.Max(_zoom, 0.5);
        var flatten = Math.Cos(pitchRad);
        var dx = Math.Cos(yawRad) * length * flatten;
        var dy = -Math.Sin(yawRad) * length * flatten;
        DrawArrow(context, from, new Point(from.X + dx, from.Y + dy), color, opacity);
    }

    private static void DrawArrow(DrawingContext context, Point from, Point tip, Color color, double opacity)
    {
        var a = (byte)Math.Clamp((int)(opacity * 255), 50, 255);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)), 2)
        {
            LineCap = PenLineCap.Round
        };
        context.DrawLine(pen, from, tip);

        var angle = Math.Atan2(tip.Y - from.Y, tip.X - from.X);
        const double head = 7;
        var left = new Point(
            tip.X - head * Math.Cos(angle - Math.PI / 6),
            tip.Y - head * Math.Sin(angle - Math.PI / 6));
        var right = new Point(
            tip.X - head * Math.Cos(angle + Math.PI / 6),
            tip.Y - head * Math.Sin(angle + Math.PI / 6));
        context.DrawLine(pen, tip, left);
        context.DrawLine(pen, tip, right);
    }

    private static void DrawBounceMarker(DrawingContext context, Point pt, Color color, double opacity)
    {
        var a = (byte)Math.Clamp((int)(opacity * 200), 40, 200);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)),
            new Pen(new SolidColorBrush(Colors.Black), 1),
            pt, 3, 3);
        context.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(a, 230, 230, 230)), 1), pt, 5.5, 5.5);
    }

    private static void DrawThrowStrength(DrawingContext context, Point from, float strength, Color color, double opacity)
    {
        strength = Math.Clamp(strength, 0, 1);
        var a = (byte)Math.Clamp((int)(opacity * 200), 40, 200);
        const double w = 10.0;
        const double h = 3.0;
        var rect = new Rect(from.X - w / 2, from.Y + 7, w, h);
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(a, 40, 40, 44)), 1), rect);
        context.FillRectangle(
            new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)),
            new Rect(rect.X, rect.Y, w * strength, h));
    }

    private static void DrawFireCells(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        IReadOnlyList<Vector3> cells,
        double mapW,
        double mapH,
        float scale,
        double life)
    {
        var cellR = Math.Max(WorldToPixels(40f, scale), 4);
        var alpha = (byte)Math.Clamp((int)(160 * life), 40, 200);
        foreach (var cell in cells)
        {
            var pt = WorldToPixel(transformer, cell, mapW, mapH);
            context.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(alpha, FireColor.R, FireColor.G, FireColor.B)),
                null,
                pt, cellR, cellR * 0.75);
        }
    }

    private static void DrawFlashBadge(DrawingContext context, Point pt, int count, float maxDuration)
    {
        var label = maxDuration > 0.05f ? $"{count}× {maxDuration:0.0}s" : $"{count}×";
        var text = new FormattedText(
            label,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            10,
            new SolidColorBrush(FlashColor));
        var bg = new Rect(pt.X + 8, pt.Y - 14, text.Width + 8, text.Height + 4);
        context.FillRectangle(new SolidColorBrush(Color.FromArgb(180, 20, 20, 22)), bg);
        context.DrawText(text, new Point(bg.X + 4, bg.Y + 2));
    }

    private void DrawEvents(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var currentTick = CurrentTick;
        var tickRate = Math.Max(TickRate, 1);

        foreach (var evt in Events!)
        {
            if (evt.Tick > currentTick) continue;
            if (evt.Position is null) continue;

            var pt = WorldToPixel(transformer, evt.Position.Value, mapW, mapH);
            var ageSeconds = (currentTick - evt.Tick) / tickRate;

            switch (evt.Type)
            {
                case DemoEventType.Kill:
                    if (ageSeconds <= 45)
                        DrawKillMarker(context, pt, Math.Clamp(1.2 - ageSeconds / 45.0, 0.35, 1));
                    break;
                case DemoEventType.PlayerDeath:
                    // Skip — kill marker already covers deaths.
                    break;
                case DemoEventType.GrenadeThrow:
                    if (ShowUtility && ageSeconds <= 20)
                        DrawThrowMarker(context, pt, evt.UtilityType ?? InferUtilityFromWeapon(evt.Weapon));
                    break;
                case DemoEventType.GrenadeDetonate:
                case DemoEventType.Flash:
                    // Area overlays handle the effect; keep a small center pin briefly.
                    if (ShowUtility && ageSeconds <= 2.5)
                        DrawImpactPin(context, pt, evt.UtilityType ?? InferUtilityFromWeapon(evt.Weapon));
                    break;
                case DemoEventType.BombPlant:
                    DrawBomb(context, pt, planted: true);
                    break;
                case DemoEventType.BombDefuse:
                    DrawBomb(context, pt, planted: false);
                    break;
                case DemoEventType.BombExplosion:
                    DrawBombExplosion(context, pt, Math.Clamp(1.0 - ageSeconds / 2.0, 0, 1));
                    break;
                case DemoEventType.BombDrop:
                case DemoEventType.BombPickup:
                    if (ageSeconds <= 8)
                        DrawBomb(context, pt, planted: false);
                    break;
            }
        }
    }

    private static DemoEvent? FindMatchingDetonate(
        DemoEvent throwEvt,
        List<DemoEvent> detonates,
        HashSet<long> used)
    {
        DemoEvent? best = null;
        var bestDelta = int.MaxValue;
        foreach (var d in detonates)
        {
            if (used.Contains(d.Id)) continue;
            if (d.Tick < throwEvt.Tick) continue;
            if (d.Tick - throwEvt.Tick > 64 * 8) continue; // >8s unlikely for a nade flight
            if (throwEvt.ActorPlayerId is int actor && d.ActorPlayerId is int dActor && actor != dActor)
                continue;
            if (throwEvt.UtilityType is { } ut && d.UtilityType is { } dut && ut != dut)
                continue;

            var delta = d.Tick - throwEvt.Tick;
            if (delta < bestDelta)
            {
                bestDelta = delta;
                best = d;
            }
        }

        return best;
    }

    private static double WorldToPixels(float worldRadius, float scale) =>
        worldRadius / scale;

    private static Color UtilityAccent(UtilityType type) => type switch
    {
        UtilityType.Smoke => SmokeColor,
        UtilityType.Flashbang => FlashColor,
        UtilityType.HeGrenade => HeColor,
        UtilityType.Molotov or UtilityType.Incendiary => FireColor,
        UtilityType.Decoy => DecoyColor,
        _ => MutedColor
    };

    private static UtilityType InferUtilityFromWeapon(string? weapon)
    {
        if (string.IsNullOrWhiteSpace(weapon)) return UtilityType.Unknown;
        var w = weapon.ToLowerInvariant();
        if (w.Contains("smoke")) return UtilityType.Smoke;
        if (w.Contains("flash")) return UtilityType.Flashbang;
        if (w.Contains("hegrenade") || w.Contains("he_grenade")) return UtilityType.HeGrenade;
        if (w.Contains("molotov")) return UtilityType.Molotov;
        if (w.Contains("incendiary") || w.Contains("incgrenade")) return UtilityType.Incendiary;
        if (w.Contains("decoy")) return UtilityType.Decoy;
        return UtilityType.Unknown;
    }

    private static Point LerpPoint(Point a, Point b, double t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static void DrawDashedArc(DrawingContext context, Point from, Point to, Color color, double opacity)
    {
        var a = (byte)Math.Clamp((int)(opacity * 255), 0, 255);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)), 1.5)
        {
            DashStyle = new DashStyle([4, 3], 0)
        };

        var mid = LerpPoint(from, to, 0.5);
        mid = new Point(mid.X, mid.Y - 14);
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(from, false);
            ctx.QuadraticBezierTo(mid, to);
            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, pen, geo);
    }

    private static void DrawProjectile(DrawingContext context, Point pt, UtilityType type)
    {
        var color = UtilityAccent(type);
        var fill = new SolidColorBrush(color);
        var outline = new Pen(new SolidColorBrush(Colors.Black), 1);

        switch (type)
        {
            case UtilityType.Smoke:
                // Soft blob
                context.DrawEllipse(fill, outline, pt, 5, 4);
                break;
            case UtilityType.Flashbang:
                context.DrawEllipse(fill, outline, pt, 4, 4);
                context.DrawEllipse(new SolidColorBrush(Colors.White), null, pt, 1.5, 1.5);
                break;
            case UtilityType.HeGrenade:
                DrawDiamond(context, pt, 5, fill, outline);
                break;
            case UtilityType.Molotov:
            case UtilityType.Incendiary:
                DrawTriangle(context, pt, 6, fill, outline);
                break;
            default:
                context.DrawEllipse(fill, outline, pt, 3.5, 3.5);
                break;
        }
    }

    private static void DrawDiamond(DrawingContext context, Point pt, double s, IBrush fill, IPen outline)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(pt.X, pt.Y - s), true);
            ctx.LineTo(new Point(pt.X + s, pt.Y));
            ctx.LineTo(new Point(pt.X, pt.Y + s));
            ctx.LineTo(new Point(pt.X - s, pt.Y));
            ctx.EndFigure(true);
        }

        context.DrawGeometry(fill, outline, geo);
    }

    private static void DrawTriangle(DrawingContext context, Point pt, double s, IBrush fill, IPen outline)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(pt.X, pt.Y - s), true);
            ctx.LineTo(new Point(pt.X + s * 0.9, pt.Y + s * 0.7));
            ctx.LineTo(new Point(pt.X - s * 0.9, pt.Y + s * 0.7));
            ctx.EndFigure(true);
        }

        context.DrawGeometry(fill, outline, geo);
    }

    private static void DrawSmokeCloud(DrawingContext context, Point pt, double radius, double life)
    {
        radius = Math.Max(radius, 10);
        var alpha = (byte)Math.Clamp((int)(155 * life), 35, 175);
        var fill = new SolidColorBrush(Color.FromArgb(alpha, SmokeColor.R, SmokeColor.G, SmokeColor.B));
        var edge = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Min(220, alpha + 50), 55, 58, 64)), 1.2);

        // Layered puffs so smokes read as volume, not a flat disc.
        context.DrawEllipse(fill, edge, pt, radius, radius * 0.88);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.7), SmokeColor.R, SmokeColor.G, SmokeColor.B)),
            null,
            new Point(pt.X - radius * 0.28, pt.Y + radius * 0.08),
            radius * 0.62,
            radius * 0.55);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.65), SmokeColor.R, SmokeColor.G, SmokeColor.B)),
            null,
            new Point(pt.X + radius * 0.22, pt.Y - radius * 0.12),
            radius * 0.55,
            radius * 0.5);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha / 2), 50, 54, 60)),
            null,
            pt,
            radius * 0.38,
            radius * 0.34);
    }

    private static void DrawFirePool(DrawingContext context, Point pt, double radius, double life)
    {
        radius = Math.Max(radius, 7);
        var alpha = (byte)Math.Clamp((int)(175 * life), 45, 210);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(alpha, FireColor.R, FireColor.G, FireColor.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(220, 190, 70, 18)), 1.2),
            pt, radius, radius * 0.72);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.75), 220, 120, 40)),
            null,
            new Point(pt.X + radius * 0.15, pt.Y - radius * 0.05),
            radius * 0.55,
            radius * 0.4);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha * 0.65), 255, 200, 90)),
            null,
            pt, radius * 0.28, radius * 0.22);
    }

    private static void DrawHeBlast(DrawingContext context, Point pt, double radius, double life)
    {
        radius = Math.Max(radius * (0.4 + 0.6 * (1 - life)), 4);
        var alpha = (byte)Math.Clamp((int)(200 * life), 0, 200);
        context.DrawEllipse(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(alpha, HeColor.R, HeColor.G, HeColor.B)), 2.5),
            pt, radius, radius);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha / 3), HeColor.R, HeColor.G, HeColor.B)),
            null,
            pt, radius * 0.35, radius * 0.35);
    }

    private static void DrawFlashBurst(DrawingContext context, Point pt, double radius, double life)
    {
        radius = Math.Max(radius * (0.5 + 0.5 * (1 - life)), 5);
        var alpha = (byte)Math.Clamp((int)(220 * life), 0, 220);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha / 2), FlashColor.R, FlashColor.G, FlashColor.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)), 1.5),
            pt, radius, radius);
    }

    private static void DrawDecoyPulse(DrawingContext context, Point pt, double radius, double life)
    {
        var alpha = (byte)Math.Clamp((int)(160 * life), 30, 160);
        context.DrawEllipse(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(alpha, DecoyColor.R, DecoyColor.G, DecoyColor.B)), 1.5)
            {
                DashStyle = new DashStyle([2, 2], 0)
            },
            pt, radius, radius);
    }

    private static void DrawThrowMarker(DrawingContext context, Point pt, UtilityType type)
    {
        var color = UtilityAccent(type);
        context.DrawEllipse(null, new Pen(new SolidColorBrush(color), 1.5), pt, 4, 4);
        context.DrawEllipse(new SolidColorBrush(color), null, pt, 1.5, 1.5);
    }

    private static void DrawImpactPin(DrawingContext context, Point pt, UtilityType type)
    {
        var color = UtilityAccent(type);
        context.DrawEllipse(new SolidColorBrush(color), new Pen(new SolidColorBrush(Colors.Black), 1), pt, 3, 3);
    }

    private static void DrawKillMarker(DrawingContext context, Point pt, double strength = 1)
    {
        var a = (byte)Math.Clamp((int)(255 * strength), 80, 255);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(a, DangerColor.R, DangerColor.G, DangerColor.B)), 2);
        const double s = 5;
        context.DrawLine(pen, new Point(pt.X - s, pt.Y - s), new Point(pt.X + s, pt.Y + s));
        context.DrawLine(pen, new Point(pt.X + s, pt.Y - s), new Point(pt.X - s, pt.Y + s));
    }

    private static void DrawBomb(DrawingContext context, Point pt, bool planted)
    {
        var color = planted ? BombYellow : DangerColor;
        var pen = new Pen(new SolidColorBrush(color), 1.8);
        context.DrawRectangle(
            planted ? new SolidColorBrush(Color.FromArgb(60, color.R, color.G, color.B)) : null,
            pen,
            new Rect(pt.X - 6, pt.Y - 6, 12, 12),
            2, 2);
        context.DrawLine(pen, new Point(pt.X, pt.Y - 8), new Point(pt.X, pt.Y + 8));
        context.DrawLine(pen, new Point(pt.X - 8, pt.Y), new Point(pt.X + 8, pt.Y));
    }

    private static void DrawBombExplosion(DrawingContext context, Point pt, double life)
    {
        if (life <= 0) return;
        var alpha = (byte)Math.Clamp((int)(220 * life), 0, 220);
        var r = 18 + 40 * (1 - life);
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb((byte)(alpha / 3), DangerColor.R, DangerColor.G, DangerColor.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(alpha, DangerColor.R, DangerColor.G, DangerColor.B)), 2),
            pt, r, r);
    }

    private void DrawShotLines(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var currentTick = CurrentTick;
        var tickRate = Math.Max(TickRate, 1);

        foreach (var evt in Events!)
        {
            if (evt.Tick > currentTick) continue;

            if (evt.Type == DemoEventType.BulletImpact
                && evt.Position is not null
                && evt.TargetPosition is not null)
            {
                const float visibleSeconds = 0.45f;
                var age = (currentTick - evt.Tick) / tickRate;
                if (age > visibleSeconds) continue;
                var life = 1.0 - age / visibleSeconds;
                DrawTracer(
                    context,
                    WorldToPixel(transformer, evt.Position.Value, mapW, mapH),
                    WorldToPixel(transformer, evt.TargetPosition.Value, mapW, mapH),
                    TeamAccent(evt.ActorTeam ?? TeamSide.Unknown),
                    life,
                    impact: true);
                continue;
            }

            // Hit line from damage (attacker → victim).
            if (evt.Type == DemoEventType.Damage
                && evt.Position is not null
                && evt.TargetPosition is not null
                && evt.DamageHealth > 0)
            {
                const float visibleSeconds = 0.55f;
                var age = (currentTick - evt.Tick) / tickRate;
                if (age > visibleSeconds) continue;
                var life = 1.0 - age / visibleSeconds;
                DrawTracer(
                    context,
                    WorldToPixel(transformer, evt.TargetPosition.Value, mapW, mapH),
                    WorldToPixel(transformer, evt.Position.Value, mapW, mapH),
                    DangerColor,
                    life,
                    impact: true);
                continue;
            }

            // Aim streak from weapon fire when bullet_impact is missing.
            if (evt.Type == DemoEventType.WeaponFire
                && evt.Position is not null
                && evt.ThrowAngles is { } aim)
            {
                const float visibleSeconds = 0.12f;
                var age = (currentTick - evt.Tick) / tickRate;
                if (age > visibleSeconds) continue;
                var life = 1.0 - age / visibleSeconds;
                var from = WorldToPixel(transformer, evt.Position.Value, mapW, mapH);
                var yaw = aim.Yaw * Math.PI / 180.0;
                var pitch = aim.Pitch * Math.PI / 180.0;
                var len = (55 * Math.Cos(pitch)) / Math.Max(_zoom, 0.5);
                var to = new Point(from.X + Math.Cos(yaw) * len, from.Y - Math.Sin(yaw) * len);
                DrawTracer(context, from, to, TeamAccent(evt.ActorTeam ?? TeamSide.Unknown), life * 0.7, impact: false);
            }
        }
    }

    private static void DrawTracer(
        DrawingContext context,
        Point from,
        Point to,
        Color color,
        double life,
        bool impact)
    {
        var alpha = (byte)Math.Clamp((int)(200 * life), 25, 200);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)), impact ? 1.3 : 1.0)
        {
            DashStyle = impact ? null : new DashStyle([3, 2], 0)
        };
        context.DrawLine(pen, from, to);
        if (impact)
        {
            context.DrawEllipse(
                new SolidColorBrush(Color.FromArgb(alpha, DangerColor.R, DangerColor.G, DangerColor.B)),
                null,
                to, 2.2, 2.2);
        }
    }

    private void DrawDamageFloats(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var currentTick = CurrentTick;
        var tickRate = Math.Max(TickRate, 1);
        var typeface = new Typeface("Segoe UI");

        foreach (var evt in Events!)
        {
            if (evt.Type != DemoEventType.Damage) continue;
            if (evt.Tick > currentTick) continue;
            if (evt.DamageHealth <= 0) continue;
            var age = (currentTick - evt.Tick) / tickRate;
            if (age > 1.4) continue;
            if (evt.Position is null) continue;

            var pt = WorldToPixel(transformer, evt.Position.Value, mapW, mapH);
            var rise = age * 14;
            var alpha = (byte)Math.Clamp((int)(230 * (1 - age / 1.4)), 40, 230);
            var label = evt.Headshot ? $"{evt.DamageHealth}★" : evt.DamageHealth.ToString();
            var text = new FormattedText(
                label,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                evt.Headshot ? 12 : 11,
                new SolidColorBrush(Color.FromArgb(alpha, DangerColor.R, DangerColor.G, DangerColor.B)));
            context.DrawText(text, new Point(pt.X + 6, pt.Y - 10 - rise));
        }
    }

    private void DrawBombActions(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var currentTick = CurrentTick;
        var tickRate = Math.Max(TickRate, 1);

        foreach (var evt in Events!)
        {
            if (evt.Type is not (DemoEventType.BombBeginPlant or DemoEventType.BombBeginDefuse))
                continue;
            if (evt.Tick > currentTick) continue;
            if (evt.EndTick is int ended && currentTick > ended) continue;
            if (evt.Position is null) continue;

            var duration = evt.MaxEffectDuration > 0.1f
                ? evt.MaxEffectDuration
                : evt.Type == DemoEventType.BombBeginPlant ? 3.2f : 10f;
            var elapsed = (currentTick - evt.Tick) / tickRate;
            if (elapsed > duration + 0.15) continue;
            var progress = Math.Clamp(elapsed / duration, 0, 1);
            var pt = WorldToPixel(transformer, evt.Position.Value, mapW, mapH);
            var planting = evt.Type == DemoEventType.BombBeginPlant;
            DrawProgressRing(context, pt, 14, progress, planting ? BombYellow : CtColor);
        }
    }

    private static void DrawProgressRing(DrawingContext context, Point center, double radius, double progress, Color color)
    {
        progress = Math.Clamp(progress, 0, 1);
        context.DrawEllipse(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(80, color.R, color.G, color.B)), 3),
            center, radius, radius);

        if (progress <= 0.001) return;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            const int segments = 48;
            var count = Math.Max(1, (int)Math.Ceiling(segments * progress));
            var start = -Math.PI / 2;
            ctx.BeginFigure(center, true);
            for (var i = 0; i <= count; i++)
            {
                var t = start + (Math.PI * 2) * (i / (double)segments) * progress;
                ctx.LineTo(new Point(center.X + Math.Cos(t) * radius, center.Y + Math.Sin(t) * radius));
            }
            ctx.EndFigure(true);
        }

        context.DrawGeometry(
            new SolidColorBrush(Color.FromArgb(90, color.R, color.G, color.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(220, color.R, color.G, color.B)), 2),
            geo);
    }

    private static void DrawViewCone(DrawingContext context, Point origin, float yawDegrees, Color color)
    {
        const double halfFov = 40 * Math.PI / 180.0; // ~80° cone
        const double length = 36;
        var yaw = yawDegrees * Math.PI / 180.0;
        var left = yaw + halfFov;
        var right = yaw - halfFov;
        var tipL = new Point(origin.X + Math.Cos(left) * length, origin.Y - Math.Sin(left) * length);
        var tipR = new Point(origin.X + Math.Cos(right) * length, origin.Y - Math.Sin(right) * length);

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(origin, true);
            ctx.LineTo(tipL);
            ctx.LineTo(tipR);
            ctx.EndFigure(true);
        }

        context.DrawGeometry(
            new SolidColorBrush(Color.FromArgb(28, color.R, color.G, color.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(55, color.R, color.G, color.B)), 1),
            geo);
    }

    private static void DrawHealthArc(DrawingContext context, Point center, double radius, double healthFrac, Color color)
    {
        healthFrac = Math.Clamp(healthFrac, 0, 1);
        if (healthFrac >= 0.995) return;

        var penBg = new Pen(new SolidColorBrush(Color.FromArgb(70, 40, 40, 44)), 2);
        context.DrawEllipse(null, penBg, center, radius, radius);

        var hpColor = healthFrac > 0.5 ? color : DangerColor;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            const int segments = 40;
            var count = Math.Max(1, (int)Math.Ceiling(segments * healthFrac));
            var start = -Math.PI / 2;
            var first = true;
            for (var i = 0; i <= count; i++)
            {
                var t = start + (Math.PI * 2) * (i / (double)segments) * healthFrac;
                var p = new Point(center.X + Math.Cos(t) * radius, center.Y + Math.Sin(t) * radius);
                if (first)
                {
                    ctx.BeginFigure(p, false);
                    first = false;
                }
                else
                    ctx.LineTo(p);
            }
            ctx.EndFigure(false);
        }

        context.DrawGeometry(null, new Pen(new SolidColorBrush(hpColor), 2), geo);
    }

    private static Color TeamAccent(TeamSide team) => team switch
    {
        TeamSide.CounterTerrorist => CtColor,
        TeamSide.Terrorist => TColor,
        _ => MutedColor
    };

    private void DrawPlayers(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var typeface = new Typeface("Segoe UI");
        var smokes = Events is not null
            ? SmokeOccupancy.GetActiveSmokes(Events, CurrentTick, TickRate)
            : Array.Empty<ActiveSmoke>();

        foreach (var player in Players!)
        {
            var pt = WorldToPixel(transformer, player.Position, mapW, mapH);
            var selected = SelectedPlayerId == player.PlayerId;
            var carrier = BombCarrierPlayerId == player.PlayerId;
            var inSmoke = player.IsAlive && SmokeOccupancy.IsInsideAny(player.Position, smokes);
            var radius = selected ? 7.0 : 5.5;
            var fillAlpha = inSmoke ? 0.35 : 1.0;
            var fill = player.IsAlive
                ? TeamBrush(player.Team, fillAlpha)
                : new SolidColorBrush(Color.FromArgb(160, 80, 80, 80));
            var stroke = selected
                ? new Pen(new SolidColorBrush(TextColor), 2)
                : carrier
                    ? new Pen(new SolidColorBrush(BombYellow), 2)
                    : new Pen(new SolidColorBrush(Colors.Black), 1);

            if (player.IsAlive && ShowViewCones && !inSmoke)
                DrawViewCone(context, pt, player.View.Yaw, TeamAccent(player.Team));

            context.DrawEllipse(fill, stroke, pt, radius, radius);

            if (player.IsAlive)
            {
                DrawHealthArc(context, pt, radius + 3, player.Health / 100.0, TeamAccent(player.Team));

                var yawRad = player.View.Yaw * Math.PI / 180.0;
                var dirLen = radius + 6;
                var tip = new Point(
                    pt.X + Math.Cos(yawRad) * dirLen,
                    pt.Y - Math.Sin(yawRad) * dirLen);
                context.DrawLine(new Pen(new SolidColorBrush(TextColor), 1.5), pt, tip);

                if (carrier)
                {
                    context.DrawEllipse(
                        null,
                        new Pen(new SolidColorBrush(BombYellow), 1.5),
                        pt, radius + 5, radius + 5);
                }
            }
            else
            {
                DrawKillMarker(context, pt, 0.7);
            }

            var labelColor = !player.IsAlive
                ? MutedColor
                : inSmoke
                    ? Color.FromArgb(120, TextColor.R, TextColor.G, TextColor.B)
                    : TextColor;
            var label = new FormattedText(
                player.Name + (inSmoke ? "  · smoke" : string.Empty),
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                10,
                new SolidColorBrush(labelColor));
            context.DrawText(label, new Point(pt.X + radius + 2, pt.Y - 6));

            if (inSmoke)
            {
                context.DrawEllipse(
                    null,
                    new Pen(new SolidColorBrush(Color.FromArgb(90, SmokeColor.R, SmokeColor.G, SmokeColor.B)), 1.5)
                    {
                        DashStyle = new DashStyle([2, 2], 0)
                    },
                    pt, radius + 8, radius + 8);
            }
        }
    }

    private void DrawAnnotations(
        DrawingContext context,
        IMapCoordinateTransformer transformer,
        double mapW,
        double mapH)
    {
        var typeface = new Typeface("Segoe UI");
        foreach (var a in Annotations!)
        {
            if (a.MapPosition is null) continue;
            var pt = WorldToPixel(transformer, a.MapPosition.Value, mapW, mapH);
            context.DrawEllipse(new SolidColorBrush(MutedColor), null, pt, 3, 3);
            var label = new FormattedText(
                a.Title,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                9,
                new SolidColorBrush(MutedColor));
            context.DrawText(label, new Point(pt.X + 5, pt.Y - 5));
        }
    }

    private static IBrush TeamBrush(TeamSide team, double alpha)
    {
        var c = team switch
        {
            TeamSide.CounterTerrorist => CtColor,
            TeamSide.Terrorist => TColor,
            _ => MutedColor
        };
        var a = (byte)Math.Clamp((int)(alpha * 255), 0, 255);
        return new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
    }
}
