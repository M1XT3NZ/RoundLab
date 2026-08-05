using RoundLab.Domain.Enums;

namespace RoundLab.Domain.Models;

public sealed class Annotation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MatchId { get; set; }
    public int? RoundNumber { get; set; }
    public int? Tick { get; set; }
    public float? TimeSeconds { get; set; }
    public Vector3? MapPosition { get; set; }
    public int? PlayerId { get; set; }
    public long? EventId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public AnnotationCategory Category { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Compact binary position sample. Stored in sidecar streams, not SQLite.
/// Layout per sample: tick(int32), playerId(int32), x,y,z,pitch,yaw(float32), flags(byte), health(byte), armour(byte)
/// </summary>
public readonly struct PositionSample
{
    public int Tick { get; init; }
    public int PlayerId { get; init; }
    public Vector3 Position { get; init; }
    public ViewAngles View { get; init; }
    public bool IsAlive { get; init; }
    public TeamSide Team { get; init; }
    public byte Health { get; init; }
    public byte Armour { get; init; }
    public string? ActiveWeapon { get; init; }
}

public sealed class InterpolatedPlayerState
{
    public int PlayerId { get; init; }
    public string Name { get; init; } = string.Empty;
    public Vector3 Position { get; init; }
    public ViewAngles View { get; init; }
    public bool IsAlive { get; init; }
    public TeamSide Team { get; init; }
    public int Health { get; init; }
    public int Armour { get; init; }
    public string? ActiveWeapon { get; init; }
    public int Money { get; init; }
}
