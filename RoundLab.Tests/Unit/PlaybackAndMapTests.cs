using RoundLab.Application.Playback;
using RoundLab.Application.Services;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Maps;
using RoundLab.Domain.Models;

namespace RoundLab.Tests.Unit;

public class PositionInterpolationTests
{
    [Fact]
    public void Interpolates_midpoint_between_samples()
    {
        var samples = new List<PositionSample>
        {
            new()
            {
                Tick = 0,
                PlayerId = 1,
                Position = new Vector3(0, 0, 0),
                View = new ViewAngles(0, 0),
                IsAlive = true,
                Team = TeamSide.Terrorist,
                Health = 100
            },
            new()
            {
                Tick = 10,
                PlayerId = 1,
                Position = new Vector3(100, 50, 0),
                View = new ViewAngles(0, 90),
                IsAlive = true,
                Team = TeamSide.Terrorist,
                Health = 80
            }
        };

        var state = new PositionInterpolator().Interpolate(samples, 1, 5, _ => "Tester");
        Assert.NotNull(state);
        Assert.Equal(50, state!.Position.X, precision: 1);
        Assert.Equal(25, state.Position.Y, precision: 1);
        Assert.Equal(45, state.View.Yaw, precision: 1);
        Assert.Equal(90, state.Health);
        Assert.Equal("Tester", state.Name);
    }

    [Fact]
    public void Returns_null_when_player_missing()
    {
        var state = new PositionInterpolator().Interpolate([], 1, 5, _ => "x");
        Assert.Null(state);
    }
}

public class CoordinateTransformTests
{
    [Fact]
    public void World_to_map_and_back_are_consistent()
    {
        var def = new MapDefinition
        {
            OriginX = -2000,
            OriginY = 2000,
            Scale = 4f,
            RotationDegrees = 0
        };
        var transformer = new MapCoordinateTransformer(def);
        var world = new Vector3(-1000, 1000, 64);
        var map = transformer.WorldToMap(world);
        var back = transformer.MapToWorld(map);

        Assert.Equal(world.X, back.X, precision: 1);
        Assert.Equal(world.Y, back.Y, precision: 1);
    }

    [Fact]
    public void Calibration_computes_origin_and_scale()
    {
        var def = new MapDefinition { Id = "test" };
        var points = new List<CalibrationPoint>
        {
            new() { Label = "A", WorldX = 0, WorldY = 0, MapX = 500, MapY = 500 },
            new() { Label = "B", WorldX = 400, WorldY = 0, MapX = 600, MapY = 500 }
        };

        MapCalibrationService.ApplyCalibration(def, points);

        Assert.Equal(4f, def.Scale, precision: 2);
        var transformer = new MapCoordinateTransformer(def);
        var mapA = transformer.WorldToMap(new Vector3(0, 0, 0));
        Assert.Equal(500, mapA.X, precision: 1);
        Assert.Equal(500, mapA.Y, precision: 1);
    }
}

public class VectorLerpTests
{
    [Fact]
    public void Angle_lerp_takes_shortest_path()
    {
        var a = new ViewAngles(0, 350);
        var b = new ViewAngles(0, 10);
        var mid = ViewAngles.Lerp(a, b, 0.5f);
        // Shortest path from 350 → 10 is across 0, midpoint near 0 (or 360).
        var yaw = ((mid.Yaw % 360) + 360) % 360;
        Assert.True(yaw < 20 || yaw > 340, $"Expected near 0°, got {yaw}");
    }
}
