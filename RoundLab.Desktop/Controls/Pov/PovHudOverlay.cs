using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// Avalonia HUD overlay for the 3D POV panel (crosshair, compass, chrome).
/// </summary>
public sealed class PovHudOverlay : Control
{
    public static readonly StyledProperty<InterpolatedPlayerState?> CameraPlayerProperty =
        AvaloniaProperty.Register<PovHudOverlay, InterpolatedPlayerState?>(nameof(CameraPlayer));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<PovHudOverlay, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<PovHudOverlay, string?>(nameof(Subtitle));

    private static readonly Color CtColor = Color.Parse("#5E98D9");
    private static readonly Color TColor = Color.Parse("#DE9B35");
    private static readonly Color DangerColor = Color.Parse("#C44B4B");
    private static readonly Color TextColor = Color.Parse("#E8E8EA");
    private static readonly Color MutedColor = Color.Parse("#9A9AA0");
    private static readonly Color Crosshair = Color.Parse("#E8E8EA");
    private const double HorizontalFovDegrees = 90;

    static PovHudOverlay()
    {
        AffectsRender<PovHudOverlay>(CameraPlayerProperty, TitleProperty, SubtitleProperty);
    }

    public InterpolatedPlayerState? CameraPlayer
    {
        get => GetValue(CameraPlayerProperty);
        set => SetValue(CameraPlayerProperty, value);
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

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width < 8 || bounds.Height < 8)
            return;

        var cam = CameraPlayer;
        if (cam is null)
        {
            DrawEmptyState(context, bounds);
            DrawChrome(context, bounds);
            return;
        }

        DrawCrosshair(context, bounds);
        DrawCompass(context, bounds, cam.View.Yaw);
        DrawHud(context, bounds, cam);
        DrawChrome(context, bounds);
    }

    private static void DrawEmptyState(DrawingContext context, Rect bounds)
    {
        var text = new FormattedText(
            "Select a player to open POV",
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            13,
            new SolidColorBrush(MutedColor));
        context.DrawText(text, new Point(
            bounds.Width / 2 - text.Width / 2,
            bounds.Height / 2 - text.Height / 2));
    }

    private static void DrawCrosshair(DrawingContext context, Rect bounds)
    {
        var cx = bounds.Width / 2;
        var cy = bounds.Height / 2;
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(200, Crosshair.R, Crosshair.G, Crosshair.B)), 1.2);
        const double gap = 4;
        const double len = 8;
        context.DrawLine(pen, new Point(cx - gap - len, cy), new Point(cx - gap, cy));
        context.DrawLine(pen, new Point(cx + gap, cy), new Point(cx + gap + len, cy));
        context.DrawLine(pen, new Point(cx, cy - gap - len), new Point(cx, cy - gap));
        context.DrawLine(pen, new Point(cx, cy + gap), new Point(cx, cy + gap + len));
        context.DrawEllipse(
            new SolidColorBrush(Color.FromArgb(180, Crosshair.R, Crosshair.G, Crosshair.B)),
            null,
            new Point(cx, cy),
            1.2,
            1.2);
    }

    private static void DrawCompass(DrawingContext context, Rect bounds, float yawDegrees)
    {
        var typeface = new Typeface("Segoe UI");
        var labels = new (string Text, float Angle)[]
        {
            ("E", 0), ("NE", 45), ("N", 90), ("NW", 135),
            ("W", 180), ("SW", 225), ("S", 270), ("SE", 315)
        };

        context.FillRectangle(new SolidColorBrush(Color.FromArgb(160, 10, 10, 12)), new Rect(0, 0, bounds.Width, 22));

        foreach (var (text, angle) in labels)
        {
            var delta = ShortestYaw(yawDegrees, angle);
            if (Math.Abs(delta) > HorizontalFovDegrees / 2 + 5)
                continue;
            var x = bounds.Width / 2 + delta / (HorizontalFovDegrees / 2) * (bounds.Width * 0.45);
            var ft = new FormattedText(
                text,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                10,
                new SolidColorBrush(Math.Abs(delta) < 8 ? TextColor : MutedColor));
            context.DrawText(ft, new Point(x - ft.Width / 2, 4));
        }

        context.DrawLine(
            new Pen(new SolidColorBrush(TextColor), 1.5),
            new Point(bounds.Width / 2, 18),
            new Point(bounds.Width / 2, 22));
    }

    private static float ShortestYaw(float from, float to)
    {
        var d = (to - from) % 360f;
        if (d > 180) d -= 360;
        if (d < -180) d += 360;
        return d;
    }

    private static void DrawHud(DrawingContext context, Rect bounds, InterpolatedPlayerState cam)
    {
        var typeface = new Typeface("Segoe UI");
        var hudH = 44.0;
        context.FillRectangle(
            new SolidColorBrush(Color.FromArgb(200, 10, 10, 12)),
            new Rect(0, bounds.Height - hudH, bounds.Width, hudH));

        var teamColor = cam.Team switch
        {
            TeamSide.CounterTerrorist => CtColor,
            TeamSide.Terrorist => TColor,
            _ => MutedColor
        };

        var name = new FormattedText(
            cam.Name,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            13,
            new SolidColorBrush(teamColor));
        context.DrawText(name, new Point(12, bounds.Height - hudH + 8));

        var barX = 12.0;
        var barY = bounds.Height - 16;
        var barW = Math.Min(160, bounds.Width * 0.35);
        context.DrawRectangle(
            null,
            new Pen(new SolidColorBrush(Color.FromArgb(100, 255, 255, 255)), 1),
            new Rect(barX, barY, barW, 6));
        var hpFrac = Math.Clamp(cam.Health / 100.0, 0, 1);
        var hpColor = hpFrac > 0.4 ? teamColor : DangerColor;
        context.FillRectangle(new SolidColorBrush(hpColor), new Rect(barX, barY, barW * hpFrac, 6));

        var hpText = new FormattedText(
            cam.IsAlive ? $"{cam.Health} HP" : "DEAD",
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            11,
            new SolidColorBrush(cam.IsAlive ? TextColor : DangerColor));
        context.DrawText(hpText, new Point(barX + barW + 8, barY - 4));

        var weapon = cam.ActiveWeapon ?? "—";
        if (weapon.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase))
            weapon = weapon[7..].Replace('_', ' ');
        var weaponText = new FormattedText(
            weapon,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            12,
            new SolidColorBrush(TextColor));
        context.DrawText(weaponText, new Point(bounds.Width - weaponText.Width - 12, bounds.Height - hudH + 14));
    }

    private void DrawChrome(DrawingContext context, Rect bounds)
    {
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#2A2A2E")), 1), bounds);

        var typeface = new Typeface("Segoe UI");
        var title = Title ?? "POV";
        var titleText = new FormattedText(
            title,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            typeface,
            11,
            new SolidColorBrush(TextColor));
        context.DrawText(titleText, new Point(10, 28));

        if (!string.IsNullOrWhiteSpace(Subtitle))
        {
            var sub = new FormattedText(
                Subtitle!,
                System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                10,
                new SolidColorBrush(MutedColor));
            context.DrawText(sub, new Point(10 + titleText.Width + 10, 29));
        }
    }
}
