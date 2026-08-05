using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Services;

public sealed class MapCoordinateTransformer : IMapCoordinateTransformer
{
    private readonly MapDefinition _definition;
    private readonly double _cos;
    private readonly double _sin;

    public MapCoordinateTransformer(MapDefinition definition)
    {
        _definition = definition;
        var radians = definition.RotationDegrees * Math.PI / 180.0;
        _cos = Math.Cos(radians);
        _sin = Math.Sin(radians);
    }

    public MapPoint WorldToMap(Vector3 worldPosition)
    {
        // Source: +X east, +Y north. Radar images typically have +X right, +Y down.
        var dx = (worldPosition.X - _definition.OriginX) / _definition.Scale;
        var dy = (_definition.OriginY - worldPosition.Y) / _definition.Scale;

        var rx = dx * _cos - dy * _sin;
        var ry = dx * _sin + dy * _cos;

        return new MapPoint(rx, ry);
    }

    public Vector3 MapToWorld(MapPoint mapPosition)
    {
        var rx = mapPosition.X;
        var ry = mapPosition.Y;

        var dx = rx * _cos + ry * _sin;
        var dy = -rx * _sin + ry * _cos;

        var worldX = (float)(dx * _definition.Scale + _definition.OriginX);
        var worldY = (float)(_definition.OriginY - dy * _definition.Scale);
        return new Vector3(worldX, worldY, 0);
    }
}
