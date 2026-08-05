namespace RoundLab.Domain.Models;

/// <summary>Immutable 3D world position in Source coordinates.</summary>
public readonly record struct Vector3(float X, float Y, float Z)
{
    public static readonly Vector3 Zero = new(0, 0, 0);

    public float DistanceTo(Vector3 other)
    {
        var dx = X - other.X;
        var dy = Y - other.Y;
        var dz = Z - other.Z;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    public static Vector3 Lerp(Vector3 a, Vector3 b, float t) =>
        new(
            a.X + (b.X - a.X) * t,
            a.Y + (b.Y - a.Y) * t,
            a.Z + (b.Z - a.Z) * t);
}

/// <summary>View angles in degrees (pitch, yaw).</summary>
public readonly record struct ViewAngles(float Pitch, float Yaw)
{
    public static ViewAngles Lerp(ViewAngles a, ViewAngles b, float t) =>
        new(
            a.Pitch + ShortestAngleDelta(a.Pitch, b.Pitch) * t,
            a.Yaw + ShortestAngleDelta(a.Yaw, b.Yaw) * t);

    private static float ShortestAngleDelta(float from, float to)
    {
        var delta = (to - from) % 360f;
        if (delta > 180f) delta -= 360f;
        if (delta < -180f) delta += 360f;
        return delta;
    }
}

public readonly record struct MapPoint(double X, double Y);
