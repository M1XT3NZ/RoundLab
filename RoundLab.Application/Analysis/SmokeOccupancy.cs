using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Analysis;

public readonly record struct ActiveSmoke(Vector3 Position, float Radius, double Life);

/// <summary>
/// Shared smoke lifetime / occupancy queries for map dimming and analysis.
/// </summary>
public static class SmokeOccupancy
{
    public const float DefaultWorldRadius = 144f;
    public const float DefaultDurationSeconds = 18f;

    public static IReadOnlyList<ActiveSmoke> GetActiveSmokes(
        IEnumerable<DemoEvent> events,
        float currentTick,
        int tickRate,
        float worldRadius = DefaultWorldRadius,
        float durationSeconds = DefaultDurationSeconds)
    {
        tickRate = Math.Max(tickRate, 1);
        var list = new List<ActiveSmoke>();

        foreach (var det in events)
        {
            if (det.Type != DemoEventType.GrenadeDetonate) continue;
            if (det.UtilityType is not UtilityType.Smoke) continue;
            if (det.Position is null) continue;
            if (det.Tick > currentTick) continue;

            double life;
            if (det.EndTick is int endTick && endTick > det.Tick)
            {
                if (currentTick > endTick) continue;
                var total = (endTick - det.Tick) / (double)tickRate;
                var remaining = (endTick - currentTick) / (double)tickRate;
                life = total > 0 ? remaining / total : 0;
            }
            else
            {
                var age = (currentTick - det.Tick) / tickRate;
                if (age > durationSeconds) continue;
                life = 1.0 - age / durationSeconds;
            }

            if (life <= 0) continue;
            list.Add(new ActiveSmoke(det.Position.Value, worldRadius, life));
        }

        return list;
    }

    public static bool IsInsideAny(Vector3 position, IReadOnlyList<ActiveSmoke> smokes)
    {
        foreach (var smoke in smokes)
        {
            if (IsInside(position, smoke))
                return true;
        }

        return false;
    }

    public static bool IsInside(Vector3 position, ActiveSmoke smoke)
    {
        var dx = position.X - smoke.Position.X;
        var dy = position.Y - smoke.Position.Y;
        // Ignore Z for radar occupancy — smokes are treated as cylinders on the 2D map.
        var r = smoke.Radius;
        return dx * dx + dy * dy <= r * r;
    }
}
