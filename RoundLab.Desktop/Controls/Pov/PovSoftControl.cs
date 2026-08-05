using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;
using DomainV3 = RoundLab.Domain.Models.Vector3;
using NVec3 = System.Numerics.Vector3;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// POV viewport: radar raycast world (walls + textured floor) with soft-raster mannequins.
/// </summary>
public sealed class PovSoftControl : Control
{
    public static readonly StyledProperty<InterpolatedPlayerState?> CameraPlayerProperty =
        AvaloniaProperty.Register<PovSoftControl, InterpolatedPlayerState?>(nameof(CameraPlayer));

    public static readonly StyledProperty<IReadOnlyList<InterpolatedPlayerState>?> PlayersProperty =
        AvaloniaProperty.Register<PovSoftControl, IReadOnlyList<InterpolatedPlayerState>?>(nameof(Players));

    public static readonly StyledProperty<DomainV3?> BombPositionProperty =
        AvaloniaProperty.Register<PovSoftControl, DomainV3?>(nameof(BombPosition));

    public static readonly StyledProperty<MapDefinition?> MapDefinitionProperty =
        AvaloniaProperty.Register<PovSoftControl, MapDefinition?>(nameof(MapDefinition));

    public static readonly StyledProperty<Bitmap?> MapImageProperty =
        AvaloniaProperty.Register<PovSoftControl, Bitmap?>(nameof(MapImage));

    private static readonly PovMesh MannequinCt = PovMannequinMesh.CreateMannequin(false, true);
    private static readonly PovMesh MannequinT = PovMannequinMesh.CreateMannequin(true, true);
    private static readonly PovMesh MannequinDead = PovMannequinMesh.CreateMannequin(false, false);
    private static readonly PovMesh BombMesh = PovMannequinMesh.CreateBomb();
    private static readonly NVec3 LightDir = NVec3.Normalize(new NVec3(0.25f, 0.15f, 0.95f));

    private WriteableBitmap? _bitmap;
    private int _bw;
    private int _bh;
    private byte[]? _mapRgba;
    private int _mapW;
    private int _mapH;
    private string? _mapPixelsId;
    private PovRadarRaycast? _raycast;
    private string? _raycastId;

    static PovSoftControl()
    {
        AffectsRender<PovSoftControl>(
            CameraPlayerProperty, PlayersProperty, BombPositionProperty,
            MapDefinitionProperty, MapImageProperty);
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

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width < 8 || bounds.Height < 8)
            return;

        var cam = CameraPlayer;
        if (cam is null)
        {
            context.FillRectangle(new SolidColorBrush(Color.Parse("#0B0B0C")), bounds);
            return;
        }

        var targetW = Math.Clamp((int)bounds.Width, 160, 560);
        var targetH = Math.Max(90, (int)(targetW * (bounds.Height / Math.Max(bounds.Width, 1))));
        EnsureBitmap(targetW, targetH);
        if (_bitmap is null)
            return;

        Rasterize(cam);
        context.DrawImage(_bitmap, new Rect(0, 0, bounds.Width, bounds.Height));
    }

    private void EnsureBitmap(int w, int h)
    {
        if (_bitmap is not null && _bw == w && _bh == h)
            return;
        _bitmap?.Dispose();
        _bw = w;
        _bh = h;
        _bitmap = new WriteableBitmap(
            new PixelSize(w, h),
            new Avalonia.Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Opaque);
    }

    private unsafe void EnsureMapPixels()
    {
        var image = MapImage;
        var map = MapDefinition;
        if (image is null || map is null)
        {
            _mapRgba = null;
            _raycast = null;
            return;
        }

        var id = map.Id + ":" + image.PixelSize.Width + "x" + image.PixelSize.Height;
        if (_mapRgba is not null && _mapPixelsId == id)
            return;

        _mapW = image.PixelSize.Width;
        _mapH = image.PixelSize.Height;
        _mapRgba = new byte[_mapW * _mapH * 4];
        using var wb = new WriteableBitmap(
            image.PixelSize,
            new Avalonia.Vector(96, 96),
            PixelFormat.Rgba8888,
            AlphaFormat.Opaque);
        using var fb = wb.Lock();
        image.CopyPixels(fb);
        var src = (byte*)fb.Address;
        var stride = fb.RowBytes;
        for (var y = 0; y < _mapH; y++)
            System.Runtime.InteropServices.Marshal.Copy((IntPtr)(src + y * stride), _mapRgba, y * _mapW * 4, _mapW * 4);
        _mapPixelsId = id;
        _raycast = null;
        _raycastId = null;
    }

    private void EnsureRaycast()
    {
        var map = MapDefinition;
        var pix = _mapPixelsId ?? "none";
        var id = $"{map?.Id}:{pix}";
        if (_raycast is not null && _raycastId == id)
            return;
        _raycast = PovRadarRaycast.TryCreate(map, _mapRgba, _mapW, _mapH);
        _raycastId = id;
    }

    private unsafe void Rasterize(InterpolatedPlayerState camPlayer)
    {
        EnsureMapPixels();
        EnsureRaycast();

        var bmp = _bitmap!;
        using var fb = bmp.Lock();
        var ptr = (byte*)fb.Address;
        var stride = fb.RowBytes;
        var w = _bw;
        var h = _bh;
        var zbuf = new float[w * h];
        Array.Fill(zbuf, float.MaxValue);

        if (_raycast is not null)
        {
            _raycast.Render(
                ptr, stride, zbuf, w, h,
                camPlayer.Position.X, camPlayer.Position.Y,
                camPlayer.View.Yaw, camPlayer.View.Pitch);
        }
        else
        {
            // Fallback sky/ground if radar isn't ready yet.
            for (var y = 0; y < h; y++)
            {
                var t = y / (float)Math.Max(h - 1, 1);
                var r = (byte)(28 + t * 10);
                var g = (byte)(32 + t * 8);
                var b = (byte)(38 + t * 8);
                var row = ptr + y * stride;
                for (var x = 0; x < w; x++)
                {
                    row[x * 4] = b;
                    row[x * 4 + 1] = g;
                    row[x * 4 + 2] = r;
                    row[x * 4 + 3] = 255;
                }
            }
        }

        var basis = PovCamera.CreateBasis(camPlayer.Position, camPlayer.View.Pitch, camPlayer.View.Yaw);

        if (Players is { } players)
        {
            foreach (var p in players)
            {
                if (p.PlayerId == camPlayer.PlayerId)
                    continue;
                var scaleZ = p.IsAlive ? 1f : 0.28f;
                var model = PovCamera.CreateYawTranslation(p.Position, p.View.Yaw, scaleZ);
                var mesh = !p.IsAlive
                    ? MannequinDead
                    : p.Team == TeamSide.Terrorist
                        ? MannequinT
                        : MannequinCt;
                DrawMesh(ptr, stride, zbuf, w, h, mesh, basis, model);
            }
        }

        if (BombPosition is { } bomb)
        {
            DrawMesh(ptr, stride, zbuf, w, h, BombMesh, basis,
                Matrix4x4.CreateTranslation(bomb.X, bomb.Y, bomb.Z));
        }
    }

    private unsafe void DrawMesh(
        byte* pixels,
        int stride,
        float[] zbuf,
        int w,
        int h,
        PovMesh mesh,
        PovCamera.BasisVectors basis,
        Matrix4x4 model)
    {
        var verts = mesh.Vertices;
        var indices = mesh.Indices;
        var vf = mesh.FloatsPerVertex;

        for (var i = 0; i < indices.Length; i += 3)
        {
            var i0 = (int)indices[i] * vf;
            var i1 = (int)indices[i + 1] * vf;
            var i2 = (int)indices[i + 2] * vf;

            var w0 = NVec3.Transform(new NVec3(verts[i0], verts[i0 + 1], verts[i0 + 2]), model);
            var w1 = NVec3.Transform(new NVec3(verts[i1], verts[i1 + 1], verts[i1 + 2]), model);
            var w2 = NVec3.Transform(new NVec3(verts[i2], verts[i2 + 1], verts[i2 + 2]), model);

            var mid = (w0 + w1 + w2) * (1f / 3f);
            var dx = mid.X - basis.Eye.X;
            var dy = mid.Y - basis.Eye.Y;
            var dz = mid.Z - basis.Eye.Z;
            if (dx * dx + dy * dy + dz * dz > 2_500f * 2_500f)
                continue;

            var ln = new NVec3(verts[i0 + 3], verts[i0 + 4], verts[i0 + 5]);
            var n = NVec3.Normalize(NVec3.TransformNormal(ln, model));
            var ndl = Math.Clamp(NVec3.Dot(n, LightDir), 0f, 1f);
            var light = 0.40f + 0.60f * ndl;

            var cr = (byte)Math.Clamp(verts[i0 + 6] * light * 255f, 0, 255);
            var cg = (byte)Math.Clamp(verts[i0 + 7] * light * 255f, 0, 255);
            var cb = (byte)Math.Clamp(verts[i0 + 8] * light * 255f, 0, 255);

            DrawWorldTri(pixels, stride, zbuf, w, h, basis, w0, w1, w2, cr, cg, cb);
        }
    }

    private static unsafe void DrawWorldTri(
        byte* pixels,
        int stride,
        float[] zbuf,
        int w,
        int h,
        PovCamera.BasisVectors basis,
        NVec3 w0, NVec3 w1, NVec3 w2,
        byte cr, byte cg, byte cb)
    {
        var c0 = PovCamera.ToCamera(basis, w0);
        var c1 = PovCamera.ToCamera(basis, w1);
        var c2 = PovCamera.ToCamera(basis, w2);

        if (c0.Z < PovCamera.NearPlane && c1.Z < PovCamera.NearPlane && c2.Z < PovCamera.NearPlane)
            return;

        c0 = ClampNear(c0);
        c1 = ClampNear(c1);
        c2 = ClampNear(c2);

        if (!PovCamera.ToScreen(c0, w, h, out var s0) ||
            !PovCamera.ToScreen(c1, w, h, out var s1) ||
            !PovCamera.ToScreen(c2, w, h, out var s2))
            return;

        RasterTriangle(pixels, stride, zbuf, w, h, s0, s1, s2, cr, cg, cb);
    }

    private static NVec3 ClampNear(NVec3 c)
    {
        if (c.Z >= PovCamera.NearPlane)
            return c;
        if (c.Z <= 0.1f)
            return new NVec3(c.X, c.Y, PovCamera.NearPlane);
        var t = PovCamera.NearPlane / c.Z;
        return new NVec3(c.X * t, c.Y * t, PovCamera.NearPlane);
    }

    private static unsafe void RasterTriangle(
        byte* pixels,
        int stride,
        float[] zbuf,
        int w,
        int h,
        NVec3 a,
        NVec3 b,
        NVec3 c,
        byte cr,
        byte cg,
        byte cb)
    {
        var az = 1f / a.Z;
        var bz = 1f / b.Z;
        var cz = 1f / c.Z;

        var minX = Math.Max(0, (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
        var maxX = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
        var minY = Math.Max(0, (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
        var maxY = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
        if (minX > maxX || minY > maxY)
            return;
        if (maxX - minX > w * 2 || maxY - minY > h * 2)
            return;

        var area = Edge(a, b, c);
        if (MathF.Abs(area) < 1e-4f)
            return;
        var invArea = 1f / area;

        for (var y = minY; y <= maxY; y++)
        {
            var py = y + 0.5f;
            for (var x = minX; x <= maxX; x++)
            {
                var px = x + 0.5f;
                var w0 = Edge(b, c, px, py) * invArea;
                var w1 = Edge(c, a, px, py) * invArea;
                var w2 = Edge(a, b, px, py) * invArea;
                if (w0 < 0 || w1 < 0 || w2 < 0)
                    continue;

                var invZ = w0 * az + w1 * bz + w2 * cz;
                if (invZ <= 0)
                    continue;
                var depth = 1f / invZ;
                var zi = y * w + x;
                if (depth >= zbuf[zi])
                    continue;
                zbuf[zi] = depth;

                var row = pixels + y * stride + x * 4;
                row[0] = cb;
                row[1] = cg;
                row[2] = cr;
                row[3] = 255;
            }
        }
    }

    private static float Edge(NVec3 a, NVec3 b, NVec3 c) =>
        (c.X - a.X) * (b.Y - a.Y) - (c.Y - a.Y) * (b.X - a.X);

    private static float Edge(NVec3 a, NVec3 b, float cx, float cy) =>
        (cx - a.X) * (b.Y - a.Y) - (cy - a.Y) * (b.X - a.X);
}
