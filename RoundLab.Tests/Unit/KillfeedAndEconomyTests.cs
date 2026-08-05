using RoundLab.Application.Analysis;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Tests.Unit;

public class KillfeedAndEconomyTests
{
    [Fact]
    public void Killfeed_returns_recent_kills_with_badges()
    {
        var players = new Dictionary<int, PlayerInfo>
        {
            [1] = new() { PlayerId = 1, Name = "Alice", Team = TeamSide.Terrorist },
            [2] = new() { PlayerId = 2, Name = "Bob", Team = TeamSide.CounterTerrorist },
            [3] = new() { PlayerId = 3, Name = "Carol", Team = TeamSide.Terrorist }
        };

        var events = new List<DemoEvent>
        {
            new()
            {
                Id = 1,
                Type = DemoEventType.Kill,
                RoundNumber = 1,
                Tick = 100,
                ActorPlayerId = 1,
                TargetPlayerId = 2,
                ActorTeam = TeamSide.Terrorist,
                Weapon = "weapon_ak47",
                Headshot = true,
                IsOpeningKill = true
            },
            new()
            {
                Id = 2,
                Type = DemoEventType.Kill,
                RoundNumber = 1,
                Tick = 140,
                ActorPlayerId = 2,
                TargetPlayerId = 1,
                ActorTeam = TeamSide.CounterTerrorist,
                Weapon = "weapon_m4a1",
                IsTraded = true
            },
            new()
            {
                Id = 3,
                Type = DemoEventType.Kill,
                RoundNumber = 1,
                Tick = 10,
                ActorPlayerId = 3,
                TargetPlayerId = 2,
                ActorTeam = TeamSide.Terrorist,
                Weapon = "weapon_glock"
            }
        };

        var feed = new KillfeedService().GetEntries(events, players, 1, currentTick: 150, tickRate: 64, visibleSeconds: 2f);
        Assert.Equal(2, feed.Count);
        Assert.Equal("Alice", feed[0].AttackerName);
        Assert.True(feed[0].IsOpeningKill);
        Assert.Equal("ak47", feed[0].WeaponLabel);
        Assert.True(feed[1].IsTraded);
    }

    [Fact]
    public void Economy_projects_team_totals_and_utility()
    {
        var round = new RoundData
        {
            RoundNumber = 3,
            PlayerSides =
            {
                [1] = TeamSide.CounterTerrorist,
                [2] = TeamSide.Terrorist
            },
            PlayerMoney = { [1] = 3500, [2] = 1200 },
            PlayerEquipValues = { [1] = 4800, [2] = 4100 },
            PlayerEquipment =
            {
                [1] = ["weapon_m4a1", "weapon_flashbang", "weapon_smokegrenade"],
                [2] = ["weapon_ak47", "weapon_hegrenade"]
            },
            Utility =
            {
                AvailableAtStart =
                {
                    [1] = new Dictionary<string, int> { ["Flashbang"] = 1, ["Smoke"] = 1 },
                    [2] = new Dictionary<string, int> { ["HeGrenade"] = 1 }
                }
            },
            CounterTerroristEquipValue = 4800,
            TerroristEquipValue = 4100
        };

        var players = new Dictionary<int, PlayerInfo>
        {
            [1] = new() { PlayerId = 1, Name = "CT1" },
            [2] = new() { PlayerId = 2, Name = "T1" }
        };

        var snap = new EconomyProjection().Project(round, players);
        Assert.Equal(4800, snap.CounterTerroristEquipValue);
        Assert.Equal(4100, snap.TerroristEquipValue);
        Assert.Equal(2, snap.Players.Count);
        var ct = Assert.Single(snap.Players, p => p.Team == TeamSide.CounterTerrorist);
        var t = Assert.Single(snap.Players, p => p.Team == TeamSide.Terrorist);
        Assert.Contains("F", ct.UtilitySummary);
        Assert.Contains("S", ct.UtilitySummary);
        Assert.Equal("H", t.UtilitySummary);
    }

    [Fact]
    public void SmokeOccupancy_detects_active_and_inside()
    {
        var events = new List<DemoEvent>
        {
            new()
            {
                Type = DemoEventType.GrenadeDetonate,
                UtilityType = UtilityType.Smoke,
                Tick = 100,
                EndTick = 100 + 64 * 10,
                Position = new Vector3(0, 0, 0)
            },
            new()
            {
                Type = DemoEventType.GrenadeDetonate,
                UtilityType = UtilityType.HeGrenade,
                Tick = 100,
                Position = new Vector3(500, 0, 0)
            }
        };

        var smokes = SmokeOccupancy.GetActiveSmokes(events, currentTick: 200, tickRate: 64);
        Assert.Single(smokes);
        Assert.True(SmokeOccupancy.IsInsideAny(new Vector3(20, 20, 0), smokes));
        Assert.False(SmokeOccupancy.IsInsideAny(new Vector3(500, 0, 0), smokes));

        var expired = SmokeOccupancy.GetActiveSmokes(events, currentTick: 100 + 64 * 11, tickRate: 64);
        Assert.Empty(expired);
    }
}
