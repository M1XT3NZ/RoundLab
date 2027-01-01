using System.Numerics;

namespace RoundLab.Desktop.Controls.Pov;

/// <summary>
/// Interleaved mesh: position(3) + normal(3) + color(3) floats per vertex.
/// World space is Source Z-up.
/// </summary>
public sealed class PovMesh
{
    public required float[] Vertices { get; init; }
    public required uint[] Indices { get; init; }
    public int FloatsPerVertex { get; init; } = 9;

    public int VertexCount => Vertices.Length / Math.Max(FloatsPerVertex, 1);
    public int IndexCount => Indices.Length;

    public (Vector3 Min, Vector3 Max) ComputeBounds()
    {
        var stride = Math.Max(FloatsPerVertex, 3);
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (var i = 0; i < Vertices.Length; i += stride)
        {
            var p = new Vector3(Vertices[i], Vertices[i + 1], Vertices[i + 2]);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }
}

public static class PovMannequinMesh
{
    private static readonly Vector3 CtColor = new(0.369f, 0.596f, 0.851f);
    private static readonly Vector3 TColor = new(0.871f, 0.608f, 0.208f);
    private static readonly Vector3 DeadColor = new(0.35f, 0.35f, 0.37f);
    private static readonly Vector3 BombColor = new(0.831f, 0.761f, 0.290f);
    private static readonly Vector3 GroundColor = new(0.11f, 0.10f, 0.09f);
    private static readonly Vector3 GridColor = new(0.18f, 0.18f, 0.20f);

    public static PovMesh CreateMannequin(bool terrorist, bool alive)
    {
        var color = !alive ? DeadColor : terrorist ? TColor : CtColor;
        var b = new MeshBuilder();

        var fabric = color * 0.64f;
        var gear = color * 0.36f;
        AddEllipsoid(b, new(0, 0, 47), new(7, 10, 15), color);
        AddEllipsoid(b, new(-6, 0, 48), new(4, 8, 10), gear);
        AddEllipsoid(b, new(1, 0, 65), new(5, 5, 7), fabric);
        AddEllipsoid(b, new(0, 0, 69), new(6, 6, 4), gear);
        for (int side = -1; side <= 1; side += 2)
        {
            AddEllipsoid(b, new(0, side * 5, 26), new(5, 4, 11), fabric);
            AddEllipsoid(b, new(side * 2, side * 5, 12), new(4, 3.5f, 10), fabric);
            AddEllipsoid(b, new(2 + side * 2, side * 5, 3), new(6, 4, 3), gear);
            AddEllipsoid(b, new(2, side * 10, 49), new(4, 4, 8), color);
            AddEllipsoid(b, new(8, side * 9, 44), new(8, 3, 3), fabric);
        }

        return b.Build();
    }

    public static PovMesh CreateBomb()
    {
        var b = new MeshBuilder();
        AddBox(b, new Vector3(0, 0, 4), new Vector3(10, 10, 8), BombColor);
        return b.Build();
    }

    public static PovMesh CreateGround(float halfExtent = 2000f, float cell = 250f)
    {
        var b = new MeshBuilder();
        // Thin floor slab only — no vertical grid walls (those shredded the POV view).
        AddBox(b, new Vector3(0, 0, -1f), new Vector3(halfExtent * 2, halfExtent * 2, 2f), GroundColor);

        // Flat painted grid lines (very flat so they read as floor markings).
        for (var x = -halfExtent; x <= halfExtent; x += cell)
            AddBox(b, new Vector3(x, 0, 0.2f), new Vector3(3f, halfExtent * 2, 0.4f), GridColor);
        for (var y = -halfExtent; y <= halfExtent; y += cell)
            AddBox(b, new Vector3(0, y, 0.2f), new Vector3(halfExtent * 2, 3f, 0.4f), GridColor);

        return b.Build();
    }

    private static void AddEllipsoid(MeshBuilder builder, Vector3 center, Vector3 radius, Vector3 color)
    {
        const int slices = 12, rings = 8;
        uint start = 0;
        for (int ring = 0; ring <= rings; ring++)
        {
            float latitude = MathF.PI * (ring / (float)rings - 0.5f);
            for (int slice = 0; slice < slices; slice++)
            {
                float longitude = MathF.Tau * slice / slices;
                var unit = new Vector3(MathF.Cos(latitude) * MathF.Cos(longitude),
                    MathF.Cos(latitude) * MathF.Sin(longitude), MathF.Sin(latitude));
                var index = builder.AddVertex(center + unit * radius, Vector3.Normalize(unit / radius), color);
                if (ring == 0 && slice == 0) start = index;
                if (ring == 0) continue;
                var next = start + (uint)(ring * slices + (slice + 1) % slices);
                if (ring < rings) builder.AddTriangle(index - slices, next, index);
                if (ring > 1) builder.AddTriangle(index - slices, next - slices, next);
            }
        }
    }

    private static void AddBox(MeshBuilder b, Vector3 center, Vector3 size, Vector3 color)
    {
        var hx = size.X * 0.5f;
        var hy = size.Y * 0.5f;
        var hz = size.Z * 0.5f;

        // 8 corners
        var c000 = center + new Vector3(-hx, -hy, -hz);
        var c001 = center + new Vector3(-hx, -hy, hz);
        var c010 = center + new Vector3(-hx, hy, -hz);
        var c011 = center + new Vector3(-hx, hy, hz);
        var c100 = center + new Vector3(hx, -hy, -hz);
        var c101 = center + new Vector3(hx, -hy, hz);
        var c110 = center + new Vector3(hx, hy, -hz);
        var c111 = center + new Vector3(hx, hy, hz);

        // +Z / -Z / +X / -X / +Y / -Y
        AddQuad(b, c001, c101, c111, c011, new Vector3(0, 0, 1), color);
        AddQuad(b, c100, c000, c010, c110, new Vector3(0, 0, -1), color);
        AddQuad(b, c100, c110, c111, c101, new Vector3(1, 0, 0), color);
        AddQuad(b, c010, c000, c001, c011, new Vector3(-1, 0, 0), color);
        AddQuad(b, c010, c011, c111, c110, new Vector3(0, 1, 0), color);
        AddQuad(b, c000, c100, c101, c001, new Vector3(0, -1, 0), color);
    }

    private static void AddQuad(
        MeshBuilder b,
        Vector3 a,
        Vector3 c,
        Vector3 d,
        Vector3 e,
        Vector3 normal,
        Vector3 color)
    {
        var i0 = b.AddVertex(a, normal, color);
        var i1 = b.AddVertex(c, normal, color);
        var i2 = b.AddVertex(d, normal, color);
        var i3 = b.AddVertex(e, normal, color);
        b.AddTriangle(i0, i1, i2);
        b.AddTriangle(i0, i2, i3);
    }

    private sealed class MeshBuilder
    {
        private readonly List<float> _verts = [];
        private readonly List<uint> _indices = [];

        public uint AddVertex(Vector3 p, Vector3 n, Vector3 c)
        {
            var i = (uint)(_verts.Count / 11);
            _verts.Add(p.X);
            _verts.Add(p.Y);
            _verts.Add(p.Z);
            _verts.Add(n.X);
            _verts.Add(n.Y);
            _verts.Add(n.Z);
            _verts.Add(c.X);
            _verts.Add(c.Y);
            _verts.Add(c.Z);
            _verts.Add(0f); // uv
            _verts.Add(0f);
            return i;
        }

        public void AddTriangle(uint a, uint b, uint c)
        {
            _indices.Add(a);
            _indices.Add(b);
            _indices.Add(c);
        }

        public PovMesh Build() => new()
        {
            Vertices = _verts.ToArray(),
            Indices = _indices.ToArray(),
            FloatsPerVertex = 11
        };
    }
}
