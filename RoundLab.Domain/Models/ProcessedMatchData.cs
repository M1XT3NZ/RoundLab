using RoundLab.Domain.Enums;

namespace RoundLab.Domain.Models;

/// <summary>
/// Fully normalized match payload stored as JSON (+ binary position sidecar).
/// Stable across parser library changes.
/// </summary>
public sealed class ProcessedMatchData
{
    public const int CurrentSchemaVersion = 4;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid MatchId { get; set; }
    public string MapName { get; set; } = string.Empty;
    public string DemoFileName { get; set; } = string.Empty;
    public DateTimeOffset? MatchDate { get; set; }
    public int TickRate { get; set; }
    public int SampleRateHz { get; set; } = 16;
    public TimeSpan Duration { get; set; }
    public string TerroristName { get; set; } = "Terrorists";
    public string CounterTerroristName { get; set; } = "Counter-Terrorists";
    public int TerroristScore { get; set; }
    public int CounterTerroristScore { get; set; }
    public DemoRecordingKind RecordingKind { get; set; } = DemoRecordingKind.Unknown;
    public string? RecordingClientName { get; set; }
    public int? PovPlayerId { get; set; }
    public List<PlayerInfo> Players { get; set; } = [];
    public List<RoundData> Rounds { get; set; } = [];
    public List<DemoEvent> Events { get; set; } = [];
    public List<Annotation> Annotations { get; set; } = [];
}

public sealed class RoundData
{
    public int RoundNumber { get; set; }
    public int StartTick { get; set; }
    public int FreezeEndTick { get; set; }
    public int EndTick { get; set; }
    public TeamSide Winner { get; set; }
    public RoundWinReason WinReason { get; set; }
    public BombSite BombSite { get; set; }
    public Dictionary<int, TeamSide> PlayerSides { get; set; } = new();
    public Dictionary<int, int> PlayerEquipValues { get; set; } = new();
    public Dictionary<int, int> PlayerMoney { get; set; } = new();
    public Dictionary<int, List<string>> PlayerEquipment { get; set; } = new();
    public int TerroristEquipValue { get; set; }
    public int CounterTerroristEquipValue { get; set; }
    public UtilitySummary Utility { get; set; } = new();
}

public sealed class UtilitySummary
{
    public Dictionary<int, Dictionary<string, int>> AvailableAtStart { get; set; } = new();
    public Dictionary<int, Dictionary<string, int>> Thrown { get; set; } = new();
    public Dictionary<int, Dictionary<string, int>> RemainingAtEnd { get; set; } = new();
}

public sealed class DemoEvent
{
    public long Id { get; set; }
    public DemoEventType Type { get; set; }
    public int Tick { get; set; }
    /// <summary>When set (e.g. smoke/inferno expire), overlay lifetime ends at this tick.</summary>
    public int? EndTick { get; set; }
    public float TimeSeconds { get; set; }
    public int RoundNumber { get; set; }
    public int? ActorPlayerId { get; set; }
    public int? TargetPlayerId { get; set; }
    public int? AssisterPlayerId { get; set; }
    public TeamSide? ActorTeam { get; set; }
    public string? Weapon { get; set; }
    public UtilityType? UtilityType { get; set; }
    public BombSite? BombSite { get; set; }
    public Vector3? Position { get; set; }
    public Vector3? TargetPosition { get; set; }
    /// <summary>Player eye angles at throw time (degrees).</summary>
    public ViewAngles? ThrowAngles { get; set; }
    /// <summary>Projectile initial velocity from the demo entity.</summary>
    public Vector3? InitialVelocity { get; set; }
    /// <summary>Throw strength 0..1 when available (jump-throw / mouse release).</summary>
    public float? ThrowStrength { get; set; }
    /// <summary>Sampled world positions of the in-air projectile.</summary>
    public List<Vector3>? Trajectory { get; set; }
    /// <summary>World positions where the grenade bounced.</summary>
    public List<Vector3>? BouncePositions { get; set; }
    public int BounceCount { get; set; }
    /// <summary>Inferno fire cell centers when available.</summary>
    public List<Vector3>? AreaPoints { get; set; }
    /// <summary>Players affected (e.g. flashed).</summary>
    public int AffectedPlayerCount { get; set; }
    public float MaxEffectDuration { get; set; }
    public int? EntityId { get; set; }
    public bool Headshot { get; set; }
    public bool Wallbang { get; set; }
    public int DamageHealth { get; set; }
    public int DamageArmor { get; set; }
    public RoundWinReason? WinReason { get; set; }
    public TeamSide? Winner { get; set; }
    public bool IsTraded { get; set; }
    public long? TradeKillEventId { get; set; }
    public bool IsOpeningKill { get; set; }
    public string? Notes { get; set; }
}
