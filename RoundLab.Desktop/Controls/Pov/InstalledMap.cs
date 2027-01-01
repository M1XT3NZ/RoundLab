using System.Numerics;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SteamDatabase.ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.ResourceTypes;

namespace RoundLab.Desktop.Controls.Pov;

internal static class InstalledMap
{
    internal static PovMesh? Load(string id)
    {
        if (string.IsNullOrEmpty(id) || id != Path.GetFileName(id)) return null;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? steam = OperatingSystem.IsWindows()
            ? Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
            : OperatingSystem.IsMacOS() ? Path.Combine(home, "Library/Application Support/Steam")
            : Path.Combine(home, ".local/share/Steam");
        if (steam is null) return null;
        var libraries = new List<string> { steam };
        var manifest = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(manifest))
            foreach (Match m in Regex.Matches(File.ReadAllText(manifest), """"path"\s*"([^"]+)""""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));

        foreach (var library in libraries.Distinct())
        {
            var path = Path.Combine(library, "steamapps/common/Counter-Strike Global Offensive/game/csgo/maps", id + ".vpk");
            if (!File.Exists(path)) continue;
            using var package = new Package();
            package.Read(path);
            var entry = package.FindEntry($"maps/{id}/world_physics.vmdl_c")
                ?? package.FindEntry($"maps/{id}/world_physics.vphys_c");
            if (entry is null) continue;
            package.ReadEntry(entry, out var bytes);
            using var resource = new Resource();
            resource.Read(new MemoryStream(bytes));
            var physics = resource.GetBlockByType(BlockType.PHYS) as PhysAggregateData ?? resource.DataBlock as PhysAggregateData;
            if (physics == null) continue;

            var vertices = new List<float>();
            var indices = new List<uint>();
            void Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.LengthSquared() < 0.000001f) return;
                n = Vector3.Normalize(n);
                Add(a, n); Add(b, n); Add(c, n);
            }
            void Add(Vector3 v, Vector3 n)
            {
                indices.Add((uint)indices.Count);
                vertices.AddRange([v.X, v.Y, v.Z, n.X, n.Y, n.Z, 0.66f, 0.62f, 0.56f, 0, 0]);
            }
            var hiddenGroups = physics.CollisionAttributes.Select(attribute =>
                attribute.ContainsKey("m_InteractAsStrings") &&
                attribute["m_InteractAsStrings"].Any(tag => tag.Value.ToString() is
                    "sky" or "playerclip" or "npcclip" or "csgo_grenadeclip")).ToArray();

            foreach (var part in physics.Parts)
            {
                foreach (var item in part.Shape.Meshes)
                {
                    if (hiddenGroups[item.CollisionAttributeIndex]) continue;
                    var points = item.Shape.GetVertices();
                    foreach (var t in item.Shape.GetTriangles())
                        Triangle(points[t.X], points[t.Y], points[t.Z]);
                }
                foreach (var item in part.Shape.Hulls)
                {
                    if (hiddenGroups[item.CollisionAttributeIndex]) continue;
                    var hull = item.Shape;
                    var points = hull.GetVertexPositions();
                    var edges = hull.GetEdges();
                    foreach (var face in hull.GetFaces())
                    {
                        var first = face.Edge;
                        var prev = edges[first].Next;
                        for (var next = edges[prev].Next; next != first; next = edges[next].Next)
                        {
                            Triangle(points[edges[first].Origin], points[edges[prev].Origin], points[edges[next].Origin]);
                            prev = next;
                        }
                    }
                }
            }
            if (indices.Count > 0) return new PovMesh { Vertices = vertices.ToArray(), Indices = indices.ToArray(), FloatsPerVertex = PovWorldMesh.StrideFloats };
        }
        return null;
    }
}
