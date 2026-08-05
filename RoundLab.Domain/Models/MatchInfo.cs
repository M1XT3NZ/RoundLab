using RoundLab.Domain.Enums;

namespace RoundLab.Domain.Models;

public sealed class MatchInfo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MapName { get; set; } = string.Empty;
    public string DemoFileName { get; set; } = string.Empty;
    public string DemoFilePath { get; set; } = string.Empty;
    public string Sha256Hash { get; set; } = string.Empty;
    public DateTimeOffset? MatchDate { get; set; }
    public DateTimeOffset ImportedAt { get; set; } = DateTimeOffset.UtcNow;
    public int TickRate { get; set; }
    public TimeSpan Duration { get; set; }
    public string TerroristName { get; set; } = "Terrorists";
    public string CounterTerroristName { get; set; } = "Counter-Terrorists";
    public int TerroristScore { get; set; }
    public int CounterTerroristScore { get; set; }
    public ParseStatus Status { get; set; } = ParseStatus.Pending;
    public string? ErrorMessage { get; set; }
    public string? ProcessedDataPath { get; set; }
    public string? PositionStreamPath { get; set; }
    public long DemoFileSizeBytes { get; set; }
    public int SchemaVersion { get; set; } = ProcessedMatchData.CurrentSchemaVersion;
    public DemoRecordingKind RecordingKind { get; set; } = DemoRecordingKind.Unknown;
    public string? RecordingClientName { get; set; }
    public int? PovPlayerId { get; set; }
    public List<PlayerInfo> Players { get; set; } = [];
    public List<RoundSummary> RoundSummaries { get; set; } = [];
}

public sealed class PlayerInfo
{
    public int PlayerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ulong SteamId { get; set; }
    public TeamSide Team { get; set; }
}

public sealed class RoundSummary
{
    public int RoundNumber { get; set; }
    public TeamSide Winner { get; set; }
    public RoundWinReason WinReason { get; set; }
    public BombSite BombSite { get; set; }
    public int StartTick { get; set; }
    public int FreezeEndTick { get; set; }
    public int EndTick { get; set; }
    public int TerroristEquipValue { get; set; }
    public int CounterTerroristEquipValue { get; set; }
}
