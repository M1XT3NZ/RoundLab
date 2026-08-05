using RoundLab.Domain.Maps;

namespace RoundLab.Application.Services;

/// <summary>
/// Estimates map origin and scale from paired world/map calibration points.
/// Requires at least two points. Rotation is left unchanged unless solved separately.
/// </summary>
public static class MapCalibrationService
{
    public static void ApplyCalibration(MapDefinition definition, IReadOnlyList<CalibrationPoint> points)
    {
        if (points.Count < 2)
            throw new InvalidOperationException("At least two calibration points are required.");

        definition.CalibrationPoints = points.ToList();

        // Solve scale from average pairwise distances (world vs map pixels).
        double scaleSum = 0;
        var pairs = 0;
        for (var i = 0; i < points.Count; i++)
        {
            for (var j = i + 1; j < points.Count; j++)
            {
                var a = points[i];
                var b = points[j];
                var worldDist = Math.Sqrt((a.WorldX - b.WorldX) * (a.WorldX - b.WorldX) + (a.WorldY - b.WorldY) * (a.WorldY - b.WorldY));
                var mapDist = Math.Sqrt((a.MapX - b.MapX) * (a.MapX - b.MapX) + (a.MapY - b.MapY) * (a.MapY - b.MapY));
                if (mapDist < 1e-6 || worldDist < 1e-6)
                    continue;
                scaleSum += worldDist / mapDist;
                pairs++;
            }
        }

        if (pairs == 0)
            throw new InvalidOperationException("Calibration points are degenerate.");

        var scale = (float)(scaleSum / pairs);
        definition.Scale = scale;

        // Origin: for each point, world = origin adjusted by map coords.
        // WorldToMap: dx = (wx - ox) / scale; dy = (oy - wy) / scale; mapX=dx, mapY=dy (no rotation)
        // => ox = wx - mapX * scale; oy = wy + mapY * scale
        double ox = 0, oy = 0;
        foreach (var p in points)
        {
            ox += p.WorldX - p.MapX * scale;
            oy += p.WorldY + p.MapY * scale;
        }

        definition.OriginX = (float)(ox / points.Count);
        definition.OriginY = (float)(oy / points.Count);
        definition.RotationDegrees = 0;
    }
}
