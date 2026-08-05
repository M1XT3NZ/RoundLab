using System.Collections.ObjectModel;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoundLab.Application.Interfaces;
using RoundLab.Application.Services;
using RoundLab.Domain.Maps;

namespace RoundLab.Desktop.ViewModels;

public partial class CalibrationViewModel : ViewModelBase
{
    private readonly IMapDefinitionProvider _maps;

    public CalibrationViewModel(IMapDefinitionProvider maps)
    {
        _maps = maps;
        _ = LoadMapsAsync();
    }

    public ObservableCollection<string> AvailableMaps { get; } = [];
    public ObservableCollection<CalibrationPointRow> Points { get; } = [];

    [ObservableProperty] private string? _selectedMapId;
    [ObservableProperty] private string _imagePath = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private float _originX;
    [ObservableProperty] private float _originY;
    [ObservableProperty] private float _scale = 1;
    [ObservableProperty] private string _newLabel = "Point";
    [ObservableProperty] private float _newWorldX;
    [ObservableProperty] private float _newWorldY;
    [ObservableProperty] private float _newWorldZ;
    [ObservableProperty] private double _newMapX;
    [ObservableProperty] private double _newMapY;

    partial void OnSelectedMapIdChanged(string? value) => _ = LoadSelectedAsync();

    [RelayCommand]
    private async Task LoadMapsAsync()
    {
        AvailableMaps.Clear();
        var all = await _maps.GetAllAsync();
        foreach (var m in all.OrderBy(x => x.DisplayName))
            AvailableMaps.Add(m.Id);
        SelectedMapId ??= AvailableMaps.FirstOrDefault();
    }

    [RelayCommand]
    private void AddPoint()
    {
        Points.Add(new CalibrationPointRow
        {
            Label = string.IsNullOrWhiteSpace(NewLabel) ? $"P{Points.Count + 1}" : NewLabel.Trim(),
            WorldX = NewWorldX,
            WorldY = NewWorldY,
            WorldZ = NewWorldZ,
            MapX = NewMapX,
            MapY = NewMapY
        });
        StatusMessage = $"Added point ({Points.Count} total).";
    }

    [RelayCommand]
    private void RemoveSelectedPoint(CalibrationPointRow? row)
    {
        if (row is null) return;
        Points.Remove(row);
    }

    [RelayCommand]
    private void Compute()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(SelectedMapId))
            {
                StatusMessage = "Select a map.";
                return;
            }

            var def = new MapDefinition { Id = SelectedMapId };
            var points = Points.Select(p => new CalibrationPoint
            {
                Label = p.Label,
                WorldX = p.WorldX,
                WorldY = p.WorldY,
                WorldZ = p.WorldZ,
                MapX = p.MapX,
                MapY = p.MapY
            }).ToList();

            MapCalibrationService.ApplyCalibration(def, points);
            OriginX = def.OriginX;
            OriginY = def.OriginY;
            Scale = def.Scale;
            StatusMessage = $"Computed origin=({OriginX:F1},{OriginY:F1}) scale={Scale:F3}";
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedMapId))
        {
            StatusMessage = "Select a map.";
            return;
        }

        try
        {
            var existing = await _maps.GetByMapNameAsync(SelectedMapId) ?? new MapDefinition
            {
                Id = SelectedMapId,
                DisplayName = SelectedMapId,
                ImageFileName = $"{SelectedMapId}.png"
            };

            var points = Points.Select(p => new CalibrationPoint
            {
                Label = p.Label,
                WorldX = p.WorldX,
                WorldY = p.WorldY,
                WorldZ = p.WorldZ,
                MapX = p.MapX,
                MapY = p.MapY
            }).ToList();

            if (points.Count >= 2)
                MapCalibrationService.ApplyCalibration(existing, points);
            else
            {
                existing.OriginX = OriginX;
                existing.OriginY = OriginY;
                existing.Scale = Scale;
                existing.CalibrationPoints = points;
            }

            if (!string.IsNullOrWhiteSpace(ImagePath))
                existing.ImageFileName = Path.GetFileName(ImagePath);

            await _maps.SaveAsync(existing);

            // Copy image into maps folder if provided
            if (!string.IsNullOrWhiteSpace(ImagePath) && File.Exists(ImagePath))
            {
                var destDir = Path.GetDirectoryName(_maps.ResolveImagePath(existing))!;
                Directory.CreateDirectory(destDir);
                var dest = Path.Combine(destDir, existing.ImageFileName);
                if (!string.Equals(Path.GetFullPath(ImagePath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                    File.Copy(ImagePath, dest, overwrite: true);
            }

            OriginX = existing.OriginX;
            OriginY = existing.OriginY;
            Scale = existing.Scale;
            StatusMessage = $"Saved calibration for {existing.Id}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Save failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task BrowseImageAsync()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop
            || desktop.MainWindow is null)
            return;

        var files = await desktop.MainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import map image",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"] }
            ]
        });

        if (files.Count > 0)
            ImagePath = files[0].TryGetLocalPath() ?? string.Empty;
    }

    private async Task LoadSelectedAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedMapId)) return;
        var def = await _maps.GetByMapNameAsync(SelectedMapId);
        if (def is null) return;

        Points.Clear();
        foreach (var p in def.CalibrationPoints)
        {
            Points.Add(new CalibrationPointRow
            {
                Label = p.Label,
                WorldX = p.WorldX,
                WorldY = p.WorldY,
                WorldZ = p.WorldZ,
                MapX = p.MapX,
                MapY = p.MapY
            });
        }

        OriginX = def.OriginX;
        OriginY = def.OriginY;
        Scale = def.Scale;
        ImagePath = _maps.ResolveImagePath(def);
        StatusMessage = $"Loaded {def.DisplayName}.";
    }
}

public partial class CalibrationPointRow : ObservableObject
{
    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private float _worldX;
    [ObservableProperty] private float _worldY;
    [ObservableProperty] private float _worldZ;
    [ObservableProperty] private double _mapX;
    [ObservableProperty] private double _mapY;
}
