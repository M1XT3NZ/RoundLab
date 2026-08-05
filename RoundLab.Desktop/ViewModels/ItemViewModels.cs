using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RoundLab.Application.Analysis;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Desktop.ViewModels;

public partial class MatchListItemViewModel : ViewModelBase
{
    public MatchListItemViewModel(MatchInfo match, Bitmap? mapIcon = null)
    {
        MapIcon = mapIcon;
        UpdateFrom(match);
    }

    public Guid Id { get; private set; }

    [ObservableProperty] private string _mapName = string.Empty;
    [ObservableProperty] private string _demoFileName = string.Empty;
    [ObservableProperty] private string _scoreText = string.Empty;
    [ObservableProperty] private string _durationText = string.Empty;
    [ObservableProperty] private string _dateText = string.Empty;
    [ObservableProperty] private string _playersText = string.Empty;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private ParseStatus _status;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _canOpen;
    [ObservableProperty] private Bitmap? _mapIcon;
    [ObservableProperty] private string _recordingKindText = string.Empty;

    public MatchInfo Source { get; private set; } = null!;

    public void UpdateFrom(MatchInfo match)
    {
        Source = match;
        Id = match.Id;
        MapName = string.IsNullOrWhiteSpace(match.MapName) ? "—" : match.MapName;
        DemoFileName = match.DemoFileName;
        ScoreText = $"{match.CounterTerroristScore} : {match.TerroristScore}";
        DurationText = match.Duration > TimeSpan.Zero
            ? match.Duration.ToString(@"mm\:ss")
            : "—";
        DateText = match.MatchDate?.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                   ?? match.ImportedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        PlayersText = match.Players.Count > 0
            ? string.Join(", ", match.Players.Select(p => p.Name).Take(10))
            : "—";
        Status = match.Status;
        StatusText = match.Status switch
        {
            ParseStatus.Completed => "Ready",
            ParseStatus.Parsing => "Parsing…",
            ParseStatus.Failed => "Failed",
            ParseStatus.Cancelled => "Cancelled",
            _ => "Pending"
        };
        ErrorMessage = match.ErrorMessage;
        CanOpen = match.Status == ParseStatus.Completed
                  && !string.IsNullOrEmpty(match.ProcessedDataPath);
        RecordingKindText = match.RecordingKind switch
        {
            DemoRecordingKind.Pov => "POV",
            DemoRecordingKind.Gotv => "GOTV",
            _ => string.Empty
        };
    }
}

public partial class RoundListItemViewModel : ViewModelBase
{
    public RoundListItemViewModel(RoundData round, string? ctName = null, string? tName = null)
    {
        RoundNumber = round.RoundNumber;
        Winner = round.Winner;
        WinReason = round.WinReason;
        BombSite = round.BombSite;
        StartTick = round.StartTick;
        EndTick = round.EndTick;
        WinnerText = round.Winner switch
        {
            TeamSide.CounterTerrorist => ctName ?? "CT",
            TeamSide.Terrorist => tName ?? "T",
            _ => "—"
        };
        Summary = $"R{round.RoundNumber}  {WinnerText}  {round.WinReason}";
        EquipText = $"CT ${round.CounterTerroristEquipValue:N0}  T ${round.TerroristEquipValue:N0}";
    }

    public int RoundNumber { get; }
    public TeamSide Winner { get; }
    public RoundWinReason WinReason { get; }
    public BombSite BombSite { get; }
    public int StartTick { get; }
    public int EndTick { get; }
    public string WinnerText { get; }
    public string Summary { get; }
    public string EquipText { get; }
}

public partial class PlayerListItemViewModel : ViewModelBase
{
    public PlayerListItemViewModel(InterpolatedPlayerState state)
    {
        Update(state);
    }

    public int PlayerId { get; private set; }

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private TeamSide _team;
    [ObservableProperty] private bool _isAlive;
    [ObservableProperty] private int _health;
    [ObservableProperty] private int _armour;
    [ObservableProperty] private string? _activeWeapon;
    [ObservableProperty] private string _teamLabel = string.Empty;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private int _money;
    [ObservableProperty] private int _equipValue;
    [ObservableProperty] private string _utilityText = "—";
    [ObservableProperty] private string _equipmentText = "—";
    [ObservableProperty] private string _moneyText = string.Empty;
    [ObservableProperty] private string _equipText = string.Empty;

    public void Update(InterpolatedPlayerState state)
    {
        PlayerId = state.PlayerId;
        Name = state.Name;
        Team = state.Team;
        IsAlive = state.IsAlive;
        Health = state.Health;
        Armour = state.Armour;
        ActiveWeapon = state.ActiveWeapon;
        TeamLabel = state.Team switch
        {
            TeamSide.CounterTerrorist => "CT",
            TeamSide.Terrorist => "T",
            _ => "?"
        };
    }

    public void ApplyEconomy(PlayerEconomyRow? row)
    {
        if (row is null)
        {
            Money = 0;
            EquipValue = 0;
            UtilityText = "—";
            EquipmentText = "—";
            MoneyText = string.Empty;
            EquipText = string.Empty;
            return;
        }

        Money = row.Money;
        EquipValue = row.EquipValue;
        UtilityText = string.IsNullOrWhiteSpace(row.UtilitySummary) ? "—" : row.UtilitySummary;
        EquipmentText = string.IsNullOrWhiteSpace(row.EquipmentSummary) ? "—" : row.EquipmentSummary;
        MoneyText = $"${row.Money:N0}";
        EquipText = $"${row.EquipValue:N0}";
    }
}

public partial class KillfeedItemViewModel : ViewModelBase
{
    public KillfeedItemViewModel(KillfeedEntry entry)
    {
        Update(entry);
    }

    public long EventId { get; private set; }

    [ObservableProperty] private string _attackerName = string.Empty;
    [ObservableProperty] private string _victimName = string.Empty;
    [ObservableProperty] private string _weaponLabel = string.Empty;
    [ObservableProperty] private TeamSide _attackerTeam;
    [ObservableProperty] private TeamSide _victimTeam;
    [ObservableProperty] private bool _headshot;
    [ObservableProperty] private bool _wallbang;
    [ObservableProperty] private bool _isTraded;
    [ObservableProperty] private bool _isOpeningKill;
    [ObservableProperty] private string _badgeText = string.Empty;
    [ObservableProperty] private double _opacity = 1;
    [ObservableProperty] private bool _attackerIsCt;
    [ObservableProperty] private bool _attackerIsT;
    [ObservableProperty] private bool _attackerIsUnknown;
    [ObservableProperty] private bool _victimIsCt;
    [ObservableProperty] private bool _victimIsT;
    [ObservableProperty] private bool _victimIsUnknown;

    public void Update(KillfeedEntry entry)
    {
        EventId = entry.Event.Id;
        AttackerName = entry.AttackerName;
        VictimName = entry.VictimName;
        WeaponLabel = entry.WeaponLabel;
        AttackerTeam = entry.AttackerTeam;
        VictimTeam = entry.VictimTeam;
        Headshot = entry.Headshot;
        Wallbang = entry.Wallbang;
        IsTraded = entry.IsTraded;
        IsOpeningKill = entry.IsOpeningKill;
        BadgeText = BuildBadges(entry);
        Opacity = Math.Clamp(1.15 - entry.AgeSeconds / 8.0, 0.35, 1.0);
        AttackerIsCt = entry.AttackerTeam == TeamSide.CounterTerrorist;
        AttackerIsT = entry.AttackerTeam == TeamSide.Terrorist;
        AttackerIsUnknown = !AttackerIsCt && !AttackerIsT;
        VictimIsCt = entry.VictimTeam == TeamSide.CounterTerrorist;
        VictimIsT = entry.VictimTeam == TeamSide.Terrorist;
        VictimIsUnknown = !VictimIsCt && !VictimIsT;
    }

    private static string BuildBadges(KillfeedEntry entry)
    {
        var parts = new List<string>(3);
        if (entry.IsOpeningKill) parts.Add("OPEN");
        if (entry.IsTraded) parts.Add("TRADE");
        if (entry.Headshot) parts.Add("HS");
        if (entry.Wallbang) parts.Add("WB");
        return parts.Count == 0 ? string.Empty : string.Join(" · ", parts);
    }
}


public partial class TimelineMarkerViewModel : ViewModelBase
{
    public TimelineMarkerViewModel(DemoEvent evt, float progress, string label, string kind)
    {
        Event = evt;
        Progress = progress;
        Label = label;
        Kind = kind;
        Tick = evt.Tick;
    }

    public TimelineMarkerViewModel(Annotation annotation, float progress, string label)
    {
        Annotation = annotation;
        Progress = progress;
        Label = label;
        Kind = "annotation";
        Tick = annotation.Tick ?? 0;
    }

    public DemoEvent? Event { get; }
    public Annotation? Annotation { get; }
    public float Progress { get; }
    public string Label { get; }
    public string Kind { get; }
    public int Tick { get; }
}
