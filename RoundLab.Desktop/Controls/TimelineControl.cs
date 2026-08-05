using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RoundLab.Desktop.ViewModels;

namespace RoundLab.Desktop.Controls;

public sealed class TimelineControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<TimelineMarkerViewModel>?> MarkersProperty =
        AvaloniaProperty.Register<TimelineControl, IReadOnlyList<TimelineMarkerViewModel>?>(nameof(Markers));

    public static readonly StyledProperty<float> ProgressProperty =
        AvaloniaProperty.Register<TimelineControl, float>(nameof(Progress));

    public static readonly StyledProperty<float> MinProgressProperty =
        AvaloniaProperty.Register<TimelineControl, float>(nameof(MinProgress));

    public static readonly StyledProperty<float> MaxProgressProperty =
        AvaloniaProperty.Register<TimelineControl, float>(nameof(MaxProgress), 1f);

    public static readonly DirectProperty<TimelineControl, float> SeekProgressProperty =
        AvaloniaProperty.RegisterDirect<TimelineControl, float>(
            nameof(SeekProgress),
            o => o.SeekProgress,
            (o, v) => o.SeekProgress = v);

    private static readonly Color KillColor = Color.Parse("#C44B4B");
    private static readonly Color UtilityColor = Color.Parse("#9A9AA0");
    private static readonly Color BombColor = Color.Parse("#DE9B35");
    private static readonly Color RoundColor = Color.Parse("#C8C8CC");
    private static readonly Color AnnotationColor = Color.Parse("#5E98D9");
    private static readonly Color TrackColor = Color.Parse("#2A2A2E");
    private static readonly Color PlayheadColor = Color.Parse("#E8E8EA");
    private static readonly Color BgColor = Color.Parse("#141416");

    private float _seekProgress;
    private bool _dragging;

    public event Action<float>? SeekRequested;
    public event Action<TimelineMarkerViewModel>? MarkerClicked;

    static TimelineControl()
    {
        AffectsRender<TimelineControl>(MarkersProperty, ProgressProperty, MinProgressProperty, MaxProgressProperty);
        FocusableProperty.OverrideDefaultValue<TimelineControl>(true);
    }

    public IReadOnlyList<TimelineMarkerViewModel>? Markers
    {
        get => GetValue(MarkersProperty);
        set => SetValue(MarkersProperty, value);
    }

    public float Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public float MinProgress
    {
        get => GetValue(MinProgressProperty);
        set => SetValue(MinProgressProperty, value);
    }

    public float MaxProgress
    {
        get => GetValue(MaxProgressProperty);
        set => SetValue(MaxProgressProperty, value);
    }

    public float SeekProgress
    {
        get => _seekProgress;
        set => SetAndRaise(SeekProgressProperty, ref _seekProgress, value);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pos = e.GetPosition(this);
        if (TryHitMarker(pos, out var marker) && marker is not null)
        {
            MarkerClicked?.Invoke(marker);
            SeekRequested?.Invoke(marker.Progress);
            e.Handled = true;
            return;
        }

        _dragging = true;
        e.Pointer.Capture(this);
        SeekFromPoint(pos);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        SeekFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        context.FillRectangle(new SolidColorBrush(BgColor), rect);

        const double trackH = 8;
        var trackY = (rect.Height - trackH) * 0.5;
        var track = new Rect(8, trackY, Math.Max(0, rect.Width - 16), trackH);
        context.FillRectangle(new SolidColorBrush(TrackColor), track, 2);

        var filledW = track.Width * Math.Clamp(Progress, 0, 1);
        context.FillRectangle(
            new SolidColorBrush(Color.Parse("#3A3A40")),
            new Rect(track.X, track.Y, filledW, track.Height),
            2);

        if (Markers is not null)
        {
            foreach (var m in Markers)
            {
                var x = track.X + Math.Clamp(m.Progress, 0, 1) * track.Width;
                var color = m.Kind switch
                {
                    "kill" => KillColor,
                    "utility" => UtilityColor,
                    "bomb" => BombColor,
                    "round" => RoundColor,
                    "annotation" => AnnotationColor,
                    _ => UtilityColor
                };
                var h = m.Kind is "kill" or "bomb" ? 14.0 : 10.0;
                var markerRect = new Rect(x - 1.5, track.Center.Y - h / 2, 3, h);
                context.FillRectangle(new SolidColorBrush(color), markerRect);
            }
        }

        var playX = track.X + Math.Clamp(Progress, 0, 1) * track.Width;
        context.DrawLine(
            new Pen(new SolidColorBrush(PlayheadColor), 1.5),
            new Point(playX, 4),
            new Point(playX, rect.Height - 4));
    }

    private void SeekFromPoint(Point pos)
    {
        var trackLeft = 8.0;
        var trackWidth = Math.Max(1, Bounds.Width - 16);
        var p = (float)Math.Clamp((pos.X - trackLeft) / trackWidth, 0, 1);
        SeekProgress = p;
        SeekRequested?.Invoke(p);
        InvalidateVisual();
    }

    private bool TryHitMarker(Point pos, out TimelineMarkerViewModel? marker)
    {
        marker = null;
        if (Markers is null || Markers.Count == 0) return false;
        var trackLeft = 8.0;
        var trackWidth = Math.Max(1, Bounds.Width - 16);
        TimelineMarkerViewModel? best = null;
        var bestDist = 8.0;
        foreach (var m in Markers)
        {
            var x = trackLeft + Math.Clamp(m.Progress, 0, 1) * trackWidth;
            var dist = Math.Abs(pos.X - x);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = m;
            }
        }

        marker = best;
        return best is not null;
    }
}
