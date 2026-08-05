using System.Text.Json;
using RoundLab.Application.Interfaces;

namespace RoundLab.Infrastructure.Settings;

public sealed class AppSettings : IAppSettings
{
    private readonly string _settingsPath;

    public AppSettings(IStoragePaths paths)
    {
        _settingsPath = Path.Combine(paths.Root, "settings.json");
        StoragePath = paths.Root;
        MapImagesPath = paths.MapsDirectory;
        Load();
    }

    public string Cs2InstallPath { get; set; } = string.Empty;
    public string MapImagesPath { get; set; } = string.Empty;
    public string StoragePath { get; set; } = string.Empty;
    public int PositionSampleRateHz { get; set; } = 16;
    public double TradeWindowSeconds { get; set; } = 2.0;
    public double DefaultPlaybackSpeed { get; set; } = 1.0;
    public bool PauseOnImportantEvents { get; set; } = true;
    public string Theme { get; set; } = "Dark";

    public void Save()
    {
        var dto = new SettingsDto
        {
            Cs2InstallPath = Cs2InstallPath,
            MapImagesPath = MapImagesPath,
            StoragePath = StoragePath,
            PositionSampleRateHz = PositionSampleRateHz,
            TradeWindowSeconds = TradeWindowSeconds,
            DefaultPlaybackSpeed = DefaultPlaybackSpeed,
            PauseOnImportantEvents = PauseOnImportantEvents,
            Theme = Theme
        };
        Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Load()
    {
        if (!File.Exists(_settingsPath))
            return;

        try
        {
            var dto = JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(_settingsPath));
            if (dto is null) return;
            Cs2InstallPath = dto.Cs2InstallPath ?? Cs2InstallPath;
            MapImagesPath = dto.MapImagesPath ?? MapImagesPath;
            StoragePath = dto.StoragePath ?? StoragePath;
            PositionSampleRateHz = dto.PositionSampleRateHz > 0 ? dto.PositionSampleRateHz : PositionSampleRateHz;
            TradeWindowSeconds = dto.TradeWindowSeconds > 0 ? dto.TradeWindowSeconds : TradeWindowSeconds;
            DefaultPlaybackSpeed = dto.DefaultPlaybackSpeed > 0 ? dto.DefaultPlaybackSpeed : DefaultPlaybackSpeed;
            PauseOnImportantEvents = dto.PauseOnImportantEvents;
            Theme = dto.Theme ?? Theme;
        }
        catch
        {
            // Keep defaults if settings are corrupt.
        }
    }

    private sealed class SettingsDto
    {
        public string? Cs2InstallPath { get; set; }
        public string? MapImagesPath { get; set; }
        public string? StoragePath { get; set; }
        public int PositionSampleRateHz { get; set; }
        public double TradeWindowSeconds { get; set; }
        public double DefaultPlaybackSpeed { get; set; }
        public bool PauseOnImportantEvents { get; set; } = true;
        public string? Theme { get; set; }
    }
}
