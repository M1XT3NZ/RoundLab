using RoundLab.Domain.Models;

namespace RoundLab.Domain.Maps;

public sealed class MapDefinition
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string ImageFileName { get; set; } = string.Empty;
    public string? IconFileName { get; set; }
    public float OriginX { get; set; }
    public float OriginY { get; set; }
    public float Scale { get; set; } = 1f;
    public float RotationDegrees { get; set; }
    public int ImageWidth { get; set; } = 1024;
    public int ImageHeight { get; set; } = 1024;
    public List<MapFloor> Floors { get; set; } = [];
    public List<MapRegion> Regions { get; set; } = [];
    public List<CalibrationPoint> CalibrationPoints { get; set; } = [];
    public string? AssetSource { get; set; }
}

public sealed class MapFloor
{
    public string Name { get; set; } = string.Empty;
    public float MinZ { get; set; }
    public float MaxZ { get; set; }
    public string? ImageFileName { get; set; }
}

public sealed class MapRegion
{
    public string Name { get; set; } = string.Empty;
    public float MinX { get; set; }
    public float MinY { get; set; }
    public float MaxX { get; set; }
    public float MaxY { get; set; }
}

public sealed class CalibrationPoint
{
    public string Label { get; set; } = string.Empty;
    public float WorldX { get; set; }
    public float WorldY { get; set; }
    public float WorldZ { get; set; }
    public double MapX { get; set; }
    public double MapY { get; set; }
}

public interface IMapCoordinateTransformer
{
    MapPoint WorldToMap(Vector3 worldPosition);
    Vector3 MapToWorld(MapPoint mapPosition);
}
