using System.Numerics;
using RoundLab.Application.Services;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;
using DomainV3 = RoundLab.Domain.Models.Vector3;
using NVec3 = System.Numerics.Vector3;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// Synthesizes walkable-floor + wall geometry from the tactical radar image.
/// Classification: alpha mask for playable area, borders + luminance edges → walls.
/// </summary>
public static class PovWorldMesh
{
    private static readonly NVec3 FloorTint = new(0.62f, 0.60f, 0.55f);
    private static readonly NVec3 WallColor = new(0.22f, 0.23f, 0.26f);
    private static readonly NVec3 WallTop = new(0.30f, 0.31f, 0.34f);
    private static readonly NVec3 VoidWall = new(0.10f, 0.11f, 0.13f);

    public const int StrideFloats = 11;
    public const int DefaultGrid = 40;
    public const float DefaultWallHeight = 192f;

    public enum CellKind : byte { Void = 0, Floor = 1, Wall = 2 }

    public static PovMesh CreateMapWorld(MapDefinition def, float wallHeight = DefaultWallHeight) =>
        CreateMapWorld(def, mapRgba: null, mapWidth: 0, mapHeight: 0, wallHeight);

    public static PovMesh CreateMapWorld(
        MapDefinition def,
        byte[]? mapRgba,
        int mapWidth,
        int mapHeight,
        float wallHeight = DefaultWallHeight,
        int grid = DefaultGrid)
    {
        var t = new MapCoordinateTransformer(def);
        var c00 = t.MapToWorld(new MapPoint(0, 0));
        var c10 = t.MapToWorld(new MapPoint(def.ImageWidth, 0));
        var c11 = t.MapToWorld(new MapPoint(def.ImageWidth, def.ImageHeight));
        var c01 = t.MapToWorld(new MapPoint(0, def.ImageHeight));

        var b = new Builder();

        // Always keep the full radar as a textured floor plane.
        AddTexturedQuad(b,
            new NVec3(c00.X, c00.Y, 0), new Vector2(0, 0),
            new NVec3(c10.X, c10.Y, 0), new Vector2(1, 0),
            new NVec3(c11.X, c11.Y, 0), new Vector2(1, 1),
            new NVec3(c01.X, c01.Y, 0), new Vector2(0, 1),
            new NVec3(0, 0, 1), FloorTint);

        if (mapRgba is not null && mapWidth > 0 && mapHeight > 0)
        {
            var cells = Classify(mapRgba, mapWidth, mapHeight, grid);
            EmitWallBoxes(b, def, t, cells, grid, wallHeight);
        }
        else
        {
            // Fallback: outer perimeter only.
            AddWallSegment(b, c00, c10, wallHeight, VoidWall);
            AddWallSegment(b, c10, c11, wallHeight, VoidWall);
            AddWallSegment(b, c11, c01, wallHeight, VoidWall);
            AddWallSegment(b, c01, c00, wallHeight, VoidWall);
        }

        return b.Build();
    }

    public static CellKind[,] Classify(byte[] rgba, int width, int height, int grid)
    {
        grid = Math.Clamp(grid, 16, 96);
        var alpha = new float[grid, grid];
        var lum = new float[grid, grid];

        for (var gy = 0; gy < grid; gy++)
        for (var gx = 0; gx < grid; gx++)
        {
            var x0 = gx * width / grid;
            var x1 = (gx + 1) * width / grid;
            var y0 = gy * height / grid;
            var y1 = (gy + 1) * height / grid;
            long aSum = 0, lSum = 0;
            var n = 0;
            for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
            {
                var i = (y * width + x) * 4;
                var r = rgba[i];
                var g = rgba[i + 1];
                var b = rgba[i + 2];
                var a = rgba[i + 3];
                aSum += a;
                lSum += (r + g + b) / 3;
                n++;
            }

            alpha[gy, gx] = n > 0 ? aSum / (float)n : 0;
            lum[gy, gx] = n > 0 ? lSum / (float)n : 0;
        }

        var edge = new float[grid, grid];
        for (var gy = 1; gy < grid - 1; gy++)
        for (var gx = 1; gx < grid - 1; gx++)
        {
            var dx = MathF.Abs(lum[gy, gx + 1] - lum[gy, gx - 1]);
            var dy = MathF.Abs(lum[gy + 1, gx] - lum[gy - 1, gx]);
            var da = MathF.Abs(alpha[gy, gx + 1] - alpha[gy, gx - 1])
                   + MathF.Abs(alpha[gy + 1, gx] - alpha[gy - 1, gx]);
            edge[gy, gx] = dx + dy + da * 0.5f;
        }

        var cells = new CellKind[grid, grid];
        for (var gy = 0; gy < grid; gy++)
        for (var gx = 0; gx < grid; gx++)
        {
            if (alpha[gy, gx] < 50f)
            {
                cells[gy, gx] = CellKind.Void;
                continue;
            }

            var border = false;
            for (var oy = -1; oy <= 1 && !border; oy++)
            for (var ox = -1; ox <= 1; ox++)
            {
                var ny = gy + oy;
                var nx = gx + ox;
                if (ny < 0 || nx < 0 || ny >= grid || nx >= grid || alpha[ny, nx] < 50f)
                {
                    border = true;
                    break;
                }
            }

            cells[gy, gx] = border || edge[gy, gx] > 40f ? CellKind.Wall : CellKind.Floor;
        }

        return cells;
    }

    private static void EmitWallBoxes(
        Builder b,
        MapDefinition def,
        MapCoordinateTransformer t,
        CellKind[,] cells,
        int grid,
        float wallHeight)
    {
        // Greedy horizontal runs of wall cells → one box each.
        for (var gy = 0; gy < grid; gy++)
        {
            var gx = 0;
            while (gx < grid)
            {
                if (cells[gy, gx] != CellKind.Wall)
                {
                    gx++;
                    continue;
                }

                var start = gx;
                while (gx < grid && cells[gy, gx] == CellKind.Wall)
                    gx++;
                var end = gx; // exclusive

                var x0 = start * def.ImageWidth / (float)grid;
                var x1 = end * def.ImageWidth / (float)grid;
                var y0 = gy * def.ImageHeight / (float)grid;
                var y1 = (gy + 1) * def.ImageHeight / (float)grid;

                // Slight inset so walls don't feel like a solid slab on top of the floor UV.
                var pad = MathF.Min((x1 - x0), (y1 - y0)) * 0.08f;
                var w00 = t.MapToWorld(new MapPoint(x0 + pad, y0 + pad));
                var w10 = t.MapToWorld(new MapPoint(x1 - pad, y0 + pad));
                var w11 = t.MapToWorld(new MapPoint(x1 - pad, y1 - pad));
                var w01 = t.MapToWorld(new MapPoint(x0 + pad, y1 - pad));

                AddBoxPrism(b,
                    new NVec3(w00.X, w00.Y, 0),
                    new NVec3(w10.X, w10.Y, 0),
                    new NVec3(w11.X, w11.Y, 0),
                    new NVec3(w01.X, w01.Y, 0),
                    wallHeight,
                    WallColor,
                    WallTop);
            }
        }
    }

    private static void AddBoxPrism(
        Builder b,
        NVec3 p00, NVec3 p10, NVec3 p11, NVec3 p01,
        float height,
        NVec3 sideColor,
        NVec3 topColor)
    {
        var t00 = new NVec3(p00.X, p00.Y, height);
        var t10 = new NVec3(p10.X, p10.Y, height);
        var t11 = new NVec3(p11.X, p11.Y, height);
        var t01 = new NVec3(p01.X, p01.Y, height);

        // Top
        AddTexturedQuad(b, t00, new Vector2(0, 0), t10, new Vector2(1, 0), t11, new Vector2(1, 1), t01, new Vector2(0, 1),
            new NVec3(0, 0, 1), topColor);

        // Sides (outward-ish normals from edge direction)
        AddWallSegment(b, ToDomain(p00), ToDomain(p10), height, sideColor);
        AddWallSegment(b, ToDomain(p10), ToDomain(p11), height, sideColor);
        AddWallSegment(b, ToDomain(p11), ToDomain(p01), height, sideColor);
        AddWallSegment(b, ToDomain(p01), ToDomain(p00), height, sideColor);
    }

    private static DomainV3 ToDomain(NVec3 v) => new(v.X, v.Y, v.Z);

    private static void AddWallSegment(Builder b, DomainV3 a, DomainV3 c, float height, NVec3 color)
    {
        var p0 = new NVec3(a.X, a.Y, 0);
        var p1 = new NVec3(c.X, c.Y, 0);
        var p2 = new NVec3(c.X, c.Y, height);
        var p3 = new NVec3(a.X, a.Y, height);
        var edge = p1 - p0;
        var len = edge.Length();
        if (len < 1e-3f)
            return;
        edge /= len;
        var normal = NVec3.Normalize(new NVec3(-edge.Y, edge.X, 0));
        AddTexturedQuad(b, p0, new Vector2(0, 0), p1, new Vector2(1, 0), p2, new Vector2(1, 1), p3, new Vector2(0, 1),
            normal, color);
    }

    private static void AddTexturedQuad(
        Builder b,
        NVec3 a, Vector2 uva,
        NVec3 c, Vector2 uvc,
        NVec3 d, Vector2 uvd,
        NVec3 e, Vector2 uve,
        NVec3 normal,
        NVec3 color)
    {
        var i0 = b.Add(a, normal, color, uva);
        var i1 = b.Add(c, normal, color, uvc);
        var i2 = b.Add(d, normal, color, uvd);
        var i3 = b.Add(e, normal, color, uve);
        b.Tri(i0, i1, i2);
        b.Tri(i0, i2, i3);
    }

    private sealed class Builder
    {
        private readonly List<float> _v = [];
        private readonly List<uint> _i = [];

        public uint Add(NVec3 p, NVec3 n, NVec3 c, Vector2 uv)
        {
            var idx = (uint)(_v.Count / StrideFloats);
            _v.Add(p.X); _v.Add(p.Y); _v.Add(p.Z);
            _v.Add(n.X); _v.Add(n.Y); _v.Add(n.Z);
            _v.Add(c.X); _v.Add(c.Y); _v.Add(c.Z);
            _v.Add(uv.X); _v.Add(uv.Y);
            return idx;
        }

        public void Tri(uint a, uint b, uint c)
        {
            _i.Add(a); _i.Add(b); _i.Add(c);
        }

        public PovMesh Build() => new()
        {
            Vertices = _v.ToArray(),
            Indices = _i.ToArray(),
            FloatsPerVertex = StrideFloats
        };
    }
}
