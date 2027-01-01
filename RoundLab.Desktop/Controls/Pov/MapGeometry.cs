using System.Numerics;

namespace RoundLab.Desktop.Controls.Pov;

internal static class MapGeometry
{
    // Binary STL facet positions must use the same world coordinates as the demo.
    public static PovMesh Load(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        stream.Position = 80;
        var count = reader.ReadUInt32();
        if (count is 0 or > 1_000_000 || stream.Length != 84L + count * 50L)
            throw new InvalidDataException("Invalid or oversized binary STL map.");

        var vertices = new float[count * 3 * PovWorldMesh.StrideFloats];
        var indices = new uint[count * 3];
        int offset = 0;
        Vector3 ReadPoint() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (int i = 0; i < indices.Length; i += 3)
        {
            stream.Position += 12;
            var a = ReadPoint();
            var b = ReadPoint();
            var c = ReadPoint();
            var normal = Vector3.Cross(b - a, c - a);
            if (!float.IsFinite(normal.LengthSquared()))
                throw new InvalidDataException("Invalid map coordinates.");
            if (normal.LengthSquared() > 0) normal = Vector3.Normalize(normal);
            for (int j = 0; j < 3; j++)
            {
                var point = j == 0 ? a : j == 1 ? b : c;
                vertices[offset++] = point.X;
                vertices[offset++] = point.Y;
                vertices[offset++] = point.Z;
                vertices[offset++] = normal.X;
                vertices[offset++] = normal.Y;
                vertices[offset++] = normal.Z;
                vertices[offset++] = 0.66f;
                vertices[offset++] = 0.62f;
                vertices[offset++] = 0.56f;
                offset += 2;
                indices[i + j] = (uint)(i + j);
            }
            reader.ReadUInt16();
        }
        return new PovMesh { Vertices = vertices, Indices = indices, FloatsPerVertex = PovWorldMesh.StrideFloats };
    }
}
