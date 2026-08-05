using System.Text.Json;
using RoundLab.Application.Interfaces;
using RoundLab.Domain.Maps;

namespace RoundLab.Infrastructure.Settings;

public sealed class MapDefinitionProvider : IMapDefinitionProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly IStoragePaths _paths;
    private readonly IAppSettings _settings;

    public MapDefinitionProvider(IStoragePaths paths, IAppSettings settings)
    {
        _paths = paths;
        _settings = settings;
        SyncBundledAssets();
        EnsureBuiltinMaps();
    }

    public async Task<IReadOnlyList<MapDefinition>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var dir = _paths.MapsDirectory;
        Directory.CreateDirectory(dir);
        var results = new List<MapDefinition>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var json = await File.ReadAllTextAsync(file, cancellationToken);
                var def = JsonSerializer.Deserialize<MapDefinition>(json, JsonOptions);
                if (def is not null)
                    results.Add(def);
            }
            catch
            {
                // Skip corrupt definitions
            }
        }

        return results;
    }

    public async Task<MapDefinition?> GetByMapNameAsync(string mapName, CancellationToken cancellationToken = default)
    {
        var all = await GetAllAsync(cancellationToken);
        var normalized = mapName.Trim();
        return all.FirstOrDefault(m =>
                   string.Equals(m.Id, normalized, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(m.DisplayName, normalized, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(m =>
                   normalized.Contains(m.Id, StringComparison.OrdinalIgnoreCase)
                   || m.Id.Contains(normalized, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(m => m.Id == "test_map");
    }

    public async Task SaveAsync(MapDefinition definition, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_paths.MapsDirectory);
        var path = Path.Combine(_paths.MapsDirectory, $"{definition.Id}.json");
        var json = JsonSerializer.Serialize(definition, JsonOptions);
        await File.WriteAllTextAsync(path, json, cancellationToken);
    }

    public string ResolveImagePath(MapDefinition definition)
    {
        var fileName = definition.ImageFileName;
        var candidates = new[]
        {
            Path.Combine(_settings.MapImagesPath, fileName),
            Path.Combine(_settings.MapImagesPath, "radars", fileName),
            Path.Combine(_paths.MapsDirectory, fileName),
            Path.Combine(_paths.MapsDirectory, "radars", fileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "radars", fileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", fileName)
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[^2];
    }

    public string? ResolveIconPath(string mapName)
    {
        if (string.IsNullOrWhiteSpace(mapName))
            return null;

        var id = mapName.Trim();
        var fileName = id.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? id : $"{id}.png";
        var candidates = new[]
        {
            Path.Combine(_paths.MapsDirectory, "icons", fileName),
            Path.Combine(_settings.MapImagesPath, "icons", fileName),
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "icons", fileName),
            // Also try without de_ prefix variants by scanning known ids from filename stem
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "icons", Path.GetFileName(fileName))
        };

        var hit = candidates.FirstOrDefault(File.Exists);
        if (hit is not null)
            return hit;

        // Fuzzy: de_dust2 / Dust II
        var iconsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "icons");
        if (Directory.Exists(iconsDir))
        {
            foreach (var file in Directory.EnumerateFiles(iconsDir, "*.png"))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                if (id.Contains(stem, StringComparison.OrdinalIgnoreCase)
                    || stem.Contains(id, StringComparison.OrdinalIgnoreCase))
                    return file;
            }
        }

        return null;
    }

    private void SyncBundledAssets()
    {
        Directory.CreateDirectory(_paths.MapsDirectory);
        var radarsDest = Path.Combine(_paths.MapsDirectory, "radars");
        var iconsDest = Path.Combine(_paths.MapsDirectory, "icons");
        Directory.CreateDirectory(radarsDest);
        Directory.CreateDirectory(iconsDest);

        CopyDirectoryIfExists(
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "radars"),
            radarsDest);
        CopyDirectoryIfExists(
            Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "icons"),
            iconsDest);

        var definitionsSrc = Path.Combine(AppContext.BaseDirectory, "Assets", "Maps", "definitions");
        if (!Directory.Exists(definitionsSrc))
            return;

        foreach (var file in Directory.EnumerateFiles(definitionsSrc, "*.json"))
        {
            var dest = Path.Combine(_paths.MapsDirectory, Path.GetFileName(file));
            // Always refresh bundled calibration so Valve overview updates take effect.
            File.Copy(file, dest, overwrite: true);
        }
    }

    private static void CopyDirectoryIfExists(string source, string dest)
    {
        if (!Directory.Exists(source))
            return;

        foreach (var file in Directory.EnumerateFiles(source))
        {
            var target = Path.Combine(dest, Path.GetFileName(file));
            if (!File.Exists(target) || new FileInfo(file).Length != new FileInfo(target).Length)
                File.Copy(file, target, overwrite: true);
        }
    }

    private void EnsureBuiltinMaps()
    {
        Directory.CreateDirectory(_paths.MapsDirectory);
        var testMapPath = Path.Combine(_paths.MapsDirectory, "test_map.json");
        if (File.Exists(testMapPath))
            return;

        var testMap = new MapDefinition
        {
            Id = "test_map",
            DisplayName = "Test Map",
            ImageFileName = "test_map.png",
            OriginX = -2000,
            OriginY = 2000,
            Scale = 4.0f,
            RotationDegrees = 0,
            ImageWidth = 1024,
            ImageHeight = 1024,
            Regions =
            [
                new MapRegion { Name = "A Site", MinX = -500, MinY = 500, MaxX = 500, MaxY = 1500 },
                new MapRegion { Name = "B Site", MinX = -1500, MinY = -1500, MaxX = -500, MaxY = -500 },
                new MapRegion { Name = "Mid", MinX = -400, MinY = -400, MaxX = 400, MaxY = 400 }
            ]
        };
        File.WriteAllText(testMapPath, JsonSerializer.Serialize(testMap, JsonOptions));
    }
}
