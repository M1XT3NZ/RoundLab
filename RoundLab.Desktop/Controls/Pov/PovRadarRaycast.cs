using RoundLab.Application.Services;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// Occupancy grid + DDA raycaster built from the tactical radar.
/// Opaque playable cells are empty; transparent / border / edge cells are solid walls.
/// </summary>
public sealed class PovRadarRaycast
{
    public const int GridSize = 96;

    private readonly MapDefinition _def;
    private readonly MapCoordinateTransformer _xform;
    private readonly bool[] _solid; // row-major [gy * Grid + gx]
    private readonly byte[] _wallR;
    private readonly byte[] _wallG;
    private readonly byte[] _wallB;
    private readonly byte[]? _mapRgba;
    private readonly int _mapW;
    private readonly int _mapH;

    public int Grid => GridSize;

    private PovRadarRaycast(
        MapDefinition def,
        bool[] solid,
        byte[] wallR,
        byte[] wallG,
        byte[] wallB,
        byte[]? mapRgba,
        int mapW,
        int mapH)
    {
        _def = def;
        _xform = new MapCoordinateTransformer(def);
        _solid = solid;
        _wallR = wallR;
        _wallG = wallG;
        _wallB = wallB;
        _mapRgba = mapRgba;
        _mapW = mapW;
        _mapH = mapH;
    }

    public static PovRadarRaycast? TryCreate(MapDefinition? def, byte[]? rgba, int mapW, int mapH)
    {
        if (def is null || def.Scale <= 0 || def.ImageWidth <= 0 || rgba is null || mapW <= 0 || mapH <= 0)
            return null;

        var cells = PovWorldMesh.Classify(rgba, mapW, mapH, GridSize);
        var n = GridSize * GridSize;
        var solid = new bool[n];
        var wr = new byte[n];
        var wg = new byte[n];
        var wb = new byte[n];

        for (var gy = 0; gy < GridSize; gy++)
        for (var gx = 0; gx < GridSize; gx++)
        {
            var i = gy * GridSize + gx;
            var kind = cells[gy, gx];
            // Floor = empty corridor; everything else blocks the ray.
            solid[i] = kind != PovWorldMesh.CellKind.Floor;

            // Average radar color for this cell (for wall tint).
            SampleCellColor(rgba, mapW, mapH, gx, gy, GridSize, out wr[i], out wg[i], out wb[i]);
            if (solid[i] && kind == PovWorldMesh.CellKind.Void)
            {
                // Outside void → dark charcoal walls
                wr[i] = 28;
                wg[i] = 30;
                wb[i] = 34;
            }
            else if (solid[i])
            {
                // Darken edge walls so they read as structure
                wr[i] = (byte)(wr[i] * 0.45f + 20);
                wg[i] = (byte)(wg[i] * 0.45f + 20);
                wb[i] = (byte)(wb[i] * 0.45f + 22);
            }
        }

        return new PovRadarRaycast(def, solid, wr, wg, wb, rgba, mapW, mapH);
    }

    public void WorldToCell(float worldX, float worldY, out int gx, out int gy)
    {
        var mp = _xform.WorldToMap(new Vector3(worldX, worldY, 0));
        gx = (int)Math.Floor(mp.X / _def.ImageWidth * GridSize);
        gy = (int)Math.Floor(mp.Y / _def.ImageHeight * GridSize);
        gx = Math.Clamp(gx, 0, GridSize - 1);
        gy = Math.Clamp(gy, 0, GridSize - 1);
    }

    public void EnsurePlayerInEmpty(float worldX, float worldY)
    {
        WorldToCell(worldX, worldY, out var gx, out var gy);
        // Carve a small clear pocket so the camera isn't stuck inside a wall cell.
        for (var oy = -1; oy <= 1; oy++)
        for (var ox = -1; ox <= 1; ox++)
        {
            var x = gx + ox;
            var y = gy + oy;
            if (x < 0 || y < 0 || x >= GridSize || y >= GridSize)
                continue;
            _solid[y * GridSize + x] = false;
        }
    }

    /// <summary>
    /// Renders textured floor + DDA walls into a BGRA buffer. Depth buffer filled with wall distances
    /// (or far for floor/ceiling) so mannequins can composite later.
    /// </summary>
    public unsafe void Render(
        byte* bgra,
        int stride,
        float[] zbuf,
        int width,
        int height,
        float worldX,
        float worldY,
        float yawDeg,
        float pitchDeg)
    {
        EnsurePlayerInEmpty(worldX, worldY);
        WorldToCell(worldX, worldY, out var playerGx, out var playerGy);

        var yaw = yawDeg * (MathF.PI / 180f);
        // World: yaw 0 = +X, 90 = +Y. Radar mapY grows as worldY shrinks → flip Y for DDA.
        var dirX = MathF.Cos(yaw);
        var dirY = -MathF.Sin(yaw);
        var planeX = -dirY;
        var planeY = dirX;

        // Pitch shifts horizon (positive pitch looks down → horizon moves up).
        var horizon = height * 0.5f + Math.Clamp(pitchDeg, -60f, 60f) / 60f * height * 0.35f;
        horizon = Math.Clamp(horizon, height * 0.15f, height * 0.85f);

        var maxDist = GridSize * 1.4f;

        for (var x = 0; x < width; x++)
        {
            var cameraX = 2f * x / width - 1f;
            var rayDirX = dirX + planeX * cameraX;
            var rayDirY = dirY + planeY * cameraX;

            // DDA in grid space. Player position as fractional grid coords.
            var mp = _xform.WorldToMap(new Vector3(worldX, worldY, 0));
            var posX = (float)(mp.X / _def.ImageWidth * GridSize);
            var posY = (float)(mp.Y / _def.ImageHeight * GridSize);

            var mapX = (int)posX;
            var mapY = (int)posY;
            mapX = Math.Clamp(mapX, 0, GridSize - 1);
            mapY = Math.Clamp(mapY, 0, GridSize - 1);

            var deltaDistX = rayDirX == 0 ? 1e30f : MathF.Abs(1f / rayDirX);
            var deltaDistY = rayDirY == 0 ? 1e30f : MathF.Abs(1f / rayDirY);

            int stepX, stepY;
            float sideDistX, sideDistY;
            if (rayDirX < 0)
            {
                stepX = -1;
                sideDistX = (posX - mapX) * deltaDistX;
            }
            else
            {
                stepX = 1;
                sideDistX = (mapX + 1f - posX) * deltaDistX;
            }

            if (rayDirY < 0)
            {
                stepY = -1;
                sideDistY = (posY - mapY) * deltaDistY;
            }
            else
            {
                stepY = 1;
                sideDistY = (mapY + 1f - posY) * deltaDistY;
            }

            var hit = false;
            var side = 0; // 0 = NS (X step), 1 = EW (Y step)
            var dist = maxDist;
            byte hitR = 40, hitG = 42, hitB = 48;

            for (var step = 0; step < GridSize * 2 && !hit; step++)
            {
                if (sideDistX < sideDistY)
                {
                    sideDistX += deltaDistX;
                    mapX += stepX;
                    side = 0;
                }
                else
                {
                    sideDistY += deltaDistY;
                    mapY += stepY;
                    side = 1;
                }

                if (mapX < 0 || mapY < 0 || mapX >= GridSize || mapY >= GridSize)
                {
                    hit = true;
                    dist = side == 0
                        ? (mapX - posX + (1 - stepX) / 2f) / rayDirX
                        : (mapY - posY + (1 - stepY) / 2f) / rayDirY;
                    hitR = 22;
                    hitG = 24;
                    hitB = 28;
                    break;
                }

                var idx = mapY * GridSize + mapX;
                if (_solid[idx])
                {
                    hit = true;
                    dist = side == 0
                        ? (mapX - posX + (1 - stepX) / 2f) / rayDirX
                        : (mapY - posY + (1 - stepY) / 2f) / rayDirY;
                    hitR = _wallR[idx];
                    hitG = _wallG[idx];
                    hitB = _wallB[idx];
                    if (side == 1)
                    {
                        hitR = (byte)(hitR * 0.75f);
                        hitG = (byte)(hitG * 0.75f);
                        hitB = (byte)(hitB * 0.75f);
                    }
                }
            }

            if (!hit || dist <= 0.05f)
                dist = maxDist;
            dist = Math.Clamp(dist, 0.05f, maxDist);

            // Perpendicular-ish distance already from DDA formula.
            var lineHeight = (int)(height / dist * 0.85f);
            var drawStart = (int)(-lineHeight / 2f + horizon);
            var drawEnd = (int)(lineHeight / 2f + horizon);
            drawStart = Math.Clamp(drawStart, 0, height - 1);
            drawEnd = Math.Clamp(drawEnd, 0, height - 1);

            // Ceiling
            for (var y = 0; y < drawStart; y++)
            {
                var t = y / Math.Max(horizon, 1f);
                var r = (byte)(18 + t * 12);
                var g = (byte)(20 + t * 12);
                var b = (byte)(24 + t * 14);
                Write(bgra, stride, x, y, b, g, r);
                zbuf[y * width + x] = maxDist;
            }

            // Walls
            var fog = Math.Clamp(1f - dist / maxDist, 0.15f, 1f);
            var wr = (byte)(hitR * fog);
            var wg = (byte)(hitG * fog);
            var wb = (byte)(hitB * fog);
            for (var y = drawStart; y <= drawEnd; y++)
            {
                Write(bgra, stride, x, y, wb, wg, wr);
                zbuf[y * width + x] = dist * (_def.ImageWidth / (float)GridSize) * _def.Scale;
            }

            // Textured floor — project each row to map UV and sample radar.
            for (var y = drawEnd + 1; y < height; y++)
            {
                var p = y - horizon;
                if (p < 1f)
                    p = 1f;
                // Row distance in grid units (eye height ~ 0.5 cell for visual).
                var rowDist = 0.5f * height / p;
                var floorX = posX + rowDist * rayDirX;
                var floorY = posY + rowDist * rayDirY;

                byte fr = 36, fg = 34, fb = 30;
                if (_mapRgba is not null && floorX is >= 0 and < GridSize && floorY is >= 0 and < GridSize)
                {
                    var u = floorX / GridSize;
                    var v = floorY / GridSize;
                    var mx = Math.Clamp((int)(u * (_mapW - 1)), 0, _mapW - 1);
                    var my = Math.Clamp((int)(v * (_mapH - 1)), 0, _mapH - 1);
                    var mi = (my * _mapW + mx) * 4;
                    fr = _mapRgba[mi];
                    fg = _mapRgba[mi + 1];
                    fb = _mapRgba[mi + 2];
                    var a = _mapRgba[mi + 3];
                    if (a < 40)
                    {
                        fr = 24;
                        fg = 24;
                        fb = 26;
                    }
                }

                var floorFog = Math.Clamp(1f - rowDist / maxDist, 0.2f, 1f);
                Write(bgra, stride, x, y,
                    (byte)(fb * floorFog),
                    (byte)(fg * floorFog),
                    (byte)(fr * floorFog));
                zbuf[y * width + x] = rowDist * (_def.ImageWidth / (float)GridSize) * _def.Scale;
            }
        }

        _ = playerGx;
        _ = playerGy;
    }

    private static void SampleCellColor(
        byte[] rgba, int mapW, int mapH, int gx, int gy, int grid,
        out byte r, out byte g, out byte b)
    {
        var x0 = gx * mapW / grid;
        var x1 = Math.Max(x0 + 1, (gx + 1) * mapW / grid);
        var y0 = gy * mapH / grid;
        var y1 = Math.Max(y0 + 1, (gy + 1) * mapH / grid);
        long rs = 0, gs = 0, bs = 0, n = 0;
        for (var y = y0; y < y1; y++)
        for (var x = x0; x < x1; x++)
        {
            var i = (y * mapW + x) * 4;
            rs += rgba[i];
            gs += rgba[i + 1];
            bs += rgba[i + 2];
            n++;
        }

        if (n == 0)
        {
            r = g = b = 40;
            return;
        }

        r = (byte)(rs / n);
        g = (byte)(gs / n);
        b = (byte)(bs / n);
    }

    private static unsafe void Write(byte* bgra, int stride, int x, int y, byte b, byte g, byte r)
    {
        var p = bgra + y * stride + x * 4;
        p[0] = b;
        p[1] = g;
        p[2] = r;
        p[3] = 255;
    }
}
