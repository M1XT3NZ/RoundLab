using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoundLab.Application.Services;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.Controls;

/// <summary>
/// First-person reconstruction from interpolated eye position + view angles.
/// Includes a yaw-aligned radar inset for map context (no fake 3D BSP).
/// </summary>
public sealed class PovViewControl : Control
{
    public static readonly StyledProperty<InterpolatedPlayerState?> CameraPlayerProperty =
        AvaloniaProperty.Register<PovViewControl, InterpolatedPlayerState?>(nameof(CameraPlayer));

    public static readonly StyledProperty<IReadOnlyList<InterpolatedPlayerState>?> PlayersProperty =
        AvaloniaProperty.Register<PovViewControl, IReadOnlyList<InterpolatedPlayerState>?>(nameof(Players));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<PovViewControl, string?>(nameof(Title));

    public static readonly StyledProperty<string?> SubtitleProperty =
        AvaloniaProperty.Register<PovViewControl, string?>(nameof(Subtitle));

    public static readonly StyledProperty<Vector3?> BombPositionProperty =
        AvaloniaProperty.Register<PovViewControl, Vector3?>(nameof(BombPosition));

    public static readonly StyledProperty<MapDefinition?> MapDefinitionProperty =
        AvaloniaProperty.Register<PovViewControl, MapDefinition?>(nameof(MapDefinition));

    public static readonly StyledProperty<Bitmap?> MapImageProperty =
        AvaloniaProperty.Register<PovViewControl, Bitmap?>(nameof(MapImage));

    private static readonly Color CtColor = Color.Parse("#5E98D9");
    private static readonly Color TColor = Color.Parse("#DE9B35");
    private static readonly Color DangerColor = Color.Parse("#C44B4B");
    private static readonly Color TextColor = Color.Parse("#E8E8EA");
    private static readonly Color MutedColor = Color.Parse("#9A9AA0");
    private static readonly Color SkyTop = Color.Parse("#1A1E24");
    private static readonly Color SkyHorizon = Color.Parse("#2A3038");
    private static readonly Color GroundNear = Color.Parse("#1C1A16");
    private static readonly Color GroundFar = Color.Parse("#12110F");
    private static readonly Color Crosshair = Color.Parse("#E8E8EA");
    private static readonly Color BombYellow = Color.Parse("#D4C24A");

    private const double HorizontalFovDegrees = 90;
    private const float EyeHeight = 64f;

    static PovViewControl()
    {
        AffectsRender<PovViewControl>(
            CameraPlayerProperty, PlayersProperty, TitleProperty, SubtitleProperty,
            BombPositionProperty, MapDefinitionProperty, MapImageProperty);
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

    public Vector3? BombPosition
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

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width < 8 || bounds.Height < 8)
            return;

        context.FillRectangle(new SolidColorBrush(Color.Parse("#0B0B0C")), bounds);

        var cam = CameraPlayer;
        if (cam is null)
        {
            DrawEmptyState(context, bounds);
            return;
        }

        var yaw = cam.View.Yaw * Math.PI / 180.0;
        var pitch = cam.View.Pitch * Math.PI / 180.0;
        DrawSkyGround(context, bounds, pitch);
        DrawDepthGuides(context, bounds, pitch);
        DrawProjectedActors(context, bounds, cam, yaw, pitch);
        DrawCrosshair(context, bounds);
        DrawCompass(context, bounds, cam.View.Yaw);
        DrawRadarInset(context, bounds, cam);
        DrawHud(context, bounds, cam);
        DrawChrome(context, bounds);
    }

    private void DrawEmptyState(DrawingContext context, Rect bounds)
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
        DrawChrome(context, bounds);
    }

    private static void DrawSkyGround(DrawingContext context, Rect bounds, double pitch)
    {
        var horizon = bounds.Height * (0.5 + Math.Clamp(pitch / (Math.PI / 2), -0.45, 0.45) * 0.5);
        horizon = Math.Clamp(horizon, bounds.Height * 0.12, bounds.Height * 0.88);

        var sky = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(SkyTop, 0),
                new GradientStop(SkyHorizon, 1)
            }
        };
        context.FillRectangle(sky, new Rect(0, 0, bounds.Width, horizon));

        var ground = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(GroundFar, 0),
                new GradientStop(GroundNear, 1)
            }
        };
        context.FillRectangle(ground, new Rect(0, horizon, bounds.Width, bounds.Height - horizon));

        context.DrawLine(
            new Pen(new SolidColorBrush(Color.FromArgb(80, 180, 180, 190)), 1),
            new Point(0, horizon),
            new Point(bounds.Width, horizon));
    }

    private static void DrawDepthGuides(DrawingContext context, Rect bounds, double pitch)
    {
        var horizon = bounds.Height * (0.5 + Math.Clamp(pitch / (Math.PI / 2), -0.45, 0.45) * 0.5);
        horizon = Math.Clamp(horizon, bounds.Height * 0.12, bounds.Height * 0.88);
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(28, 200, 200, 210)), 1)
        {
            DashStyle = new DashStyle([4, 6], 0)
        };

        var vp = new Point(bounds.Width / 2, horizon);
        for (var i = -4; i <= 4; i++)
        {
            if (i == 0) continue;
            var bottomX = bounds.Width / 2 + i * bounds.Width * 0.18;
            context.DrawLine(pen, vp, new Point(bottomX, bounds.Height));
        }

        for (var t = 0.25; t < 1.0; t += 0.18)
        {
            var y = horizon + (bounds.Height - horizon) * t;
            var half = bounds.Width * 0.08 * (1 + t * 4);
            context.DrawLine(pen, new Point(bounds.Width / 2 - half, y), new Point(bounds.Width / 2 + half, y));
        }
    }

    private void DrawProjectedActors(
        DrawingContext context,
        Rect bounds,
        InterpolatedPlayerState cam,
        double yaw,
        double pitch)
    {
        var eye = new Vector3(cam.Position.X, cam.Position.Y, cam.Position.Z + EyeHeight);
        var focal = (bounds.Width * 0.5) / Math.Tan(HorizontalFovDegrees * Math.PI / 360.0);
        var typeface = new Typeface("Segoe UI");

        var projected = new List<(Point Screen, double Depth, InterpolatedPlayerState Player, double Scale)>();

        if (Players is not null)
        {
            foreach (var p in Players)
            {
                if (p.PlayerId == cam.PlayerId) continue;
                if (!TryProject(eye, yaw, pitch, new Vector3(p.Position.X, p.Position.Y, p.Position.Z + 40f),
                        bounds, focal, out var screen, out var depth))
                    continue;

                var scale = Math.Clamp(28.0 / Math.Max(depth, 40), 0.35, 2.8);
                projected.Add((screen, depth, p, scale));
            }
        }

        foreach (var item in projected.OrderByDescending(p => p.Depth))
        {
            var color = item.Player.Team switch
            {
                TeamSide.CounterTerrorist => CtColor,
                TeamSide.Terrorist => TColor,
                _ => MutedColor
            };
            if (!item.Player.IsAlive)
                color = Color.FromArgb(140, 90, 90, 90);

            var w = 7 * item.Scale;
            var h = 16 * item.Scale;
            var body = new Rect(item.Screen.X - w / 2, item.Screen.Y - h, w, h);
            context.FillRectangle(
                new SolidColorBrush(Color.FromArgb(item.Player.IsAlive ? (byte)210 : (byte)120, color.R, color.G, color.B)),
                body);
            context.DrawRectangle(null, new Pen(new SolidColorBrush(Colors.Black), 1), body);

            context.DrawEllipse(
                new SolidColorBrush(color),
                new Pen(new SolidColorBrush(Colors.Black), 1),
                new Point(item.Screen.X, item.Screen.Y - h - 3 * item.Scale),
                3.2 * item.Scale,
                3.2 * item.Scale);

            if (item.Depth < 1800)
            {
                var label = new FormattedText(
                    $"{item.Player.Name}  {item.Player.Health}",
                    System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    Math.Clamp(9 * item.Scale, 8, 12),
                    new SolidColorBrush(TextColor));
                context.DrawText(label, new Point(item.Screen.X - label.Width / 2, item.Screen.Y - h - 18 * item.Scale));
            }
        }

        if (BombPosition is { } bomb
            && TryProject(eye, yaw, pitch, bomb, bounds, focal, out var bombScreen, out var bombDepth)
            && bombDepth < 2500)
        {
            var s = Math.Clamp(18.0 / Math.Max(bombDepth, 50), 0.4, 2.2);
            context.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(180, BombYellow.R, BombYellow.G, BombYellow.B)),
                new Pen(new SolidColorBrush(BombYellow), 1.5),
                new Rect(bombScreen.X - 5 * s, bombScreen.Y - 5 * s, 10 * s, 10 * s),
                2, 2);
        }
    }

    private void DrawRadarInset(DrawingContext context, Rect bounds, InterpolatedPlayerState cam)
    {
        var map = MapDefinition;
        var image = MapImage;
        if (map is null || image is null || map.Scale <= 0)
            return;

        var size = Math.Clamp(Math.Min(bounds.Width, bounds.Height) * 0.32, 88, 140);
        var margin = 10.0;
        // Top-right so it doesn't sit on the HUD / feel like window chrome.
        var cx = bounds.Width - margin - size / 2;
        var cy = 28 + margin + size / 2;
        var inset = new Rect(cx - size / 2, cy - size / 2, size, size);

        context.FillRectangle(new SolidColorBrush(Color.FromArgb(210, 10, 10, 12)), inset);
        context.DrawRectangle(null, new Pen(new SolidColorBrush(Color.Parse("#2A2A2E")), 1), inset);

        var clip = context.PushClip(inset);
        try
        {
            var xform = new MapCoordinateTransformer(map);
            var camMap = xform.WorldToMap(cam.Position);

            // World units visible in inset radius.
            var worldRadius = 900.0;
            var mapRadius = worldRadius / map.Scale;
            // Rotate so player forward (yaw) points up in the inset.
            // Map: +X right, +Y down. World yaw 0 = +X, 90 = +Y.
            // Screen inset: up should be look direction.
            var yawRad = cam.View.Yaw * Math.PI / 180.0;
            // Convert world forward to map-space direction (Y flipped).
            var fwdMapX = Math.Cos(yawRad);
            var fwdMapY = -Math.Sin(yawRad);
            var rot = Math.Atan2(fwdMapX, -fwdMapY); // angle to rotate map so forward → up

            using (context.PushTransform(
                       Matrix.CreateTranslation(-camMap.X, -camMap.Y)
                       * Matrix.CreateRotation(rot)
                       * Matrix.CreateScale(size / (2 * mapRadius), size / (2 * mapRadius))
                       * Matrix.CreateTranslation(cx, cy)))
            {
                context.DrawImage(image, new Rect(0, 0, map.ImageWidth, map.ImageHeight));
            }

            // Player dots in the same transform space would be ideal; draw in screen space instead.
            if (Players is not null)
            {
                foreach (var p in Players)
                {
                    var mp = xform.WorldToMap(p.Position);
                    var dx = mp.X - camMap.X;
                    var dy = mp.Y - camMap.Y;
                    var cos = Math.Cos(rot);
                    var sin = Math.Sin(rot);
                    var rx = dx * cos - dy * sin;
                    var ry = dx * sin + dy * cos;
                    var sx = cx + rx / mapRadius * (size / 2);
                    var sy = cy + ry / mapRadius * (size / 2);
                    if (sx < inset.X || sy < inset.Y || sx > inset.Right || sy > inset.Bottom)
                        continue;

                    var color = p.PlayerId == cam.PlayerId
                        ? TextColor
                        : p.Team switch
                        {
                            TeamSide.CounterTerrorist => CtColor,
                            TeamSide.Terrorist => TColor,
                            _ => MutedColor
                        };
                    var r = p.PlayerId == cam.PlayerId ? 3.5 : 2.5;
                    context.DrawEllipse(new SolidColorBrush(color), null, new Point(sx, sy), r, r);
                }
            }

            // Forward tick
            context.DrawLine(
                new Pen(new SolidColorBrush(TextColor), 1.5),
                new Point(cx, cy - size / 2 + 4),
                new Point(cx, cy - size / 2 + 12));
        }
        finally
        {
            clip.Dispose();
        }
    }

    private static bool TryProject(
        Vector3 eye,
        double yaw,
        double pitch,
        Vector3 world,
        Rect bounds,
        double focal,
        out Point screen,
        out double depth)
    {
        screen = default;
        depth = 0;

        var dx = world.X - eye.X;
        var dy = world.Y - eye.Y;
        var dz = world.Z - eye.Z;

        var cosYaw = Math.Cos(yaw);
        var sinYaw = Math.Sin(yaw);
        var cosPitch = Math.Cos(pitch);
        var sinPitch = Math.Sin(pitch);

        var fx = cosYaw * cosPitch;
        var fy = sinYaw * cosPitch;
        var fz = -sinPitch;
        var rx = -sinYaw;
        var ry = cosYaw;
        var rz = 0.0;
        var ux = ry * fz - rz * fy;
        var uy = rz * fx - rx * fz;
        var uz = rx * fy - ry * fx;

        var camX = dx * rx + dy * ry + dz * rz;
        var camY = dx * ux + dy * uy + dz * uz;
        var camZ = dx * fx + dy * fy + dz * fz;
        if (camZ < 24)
            return false;

        depth = camZ;
        var sx = bounds.Width / 2 + camX / camZ * focal;
        var sy = bounds.Height / 2 - camY / camZ * focal;
        if (sx < -40 || sx > bounds.Width + 40 || sy < -40 || sy > bounds.Height + 40)
            return false;

        screen = new Point(sx, sy);
        return true;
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
            null, new Point(cx, cy), 1.2, 1.2);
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

    private void DrawHud(DrawingContext context, Rect bounds, InterpolatedPlayerState cam)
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
