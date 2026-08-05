using RoundLab.Application.Analysis;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Tests.Unit;

public class TradeDetectionTests
{
    [Fact]
    public void Marks_kill_as_traded_when_killer_dies_to_opposite_team_within_window()
    {
        var events = new List<DemoEvent>
        {
            new()
            {
                Id = 1,
                Type = DemoEventType.Kill,
                Tick = 100,
                ActorPlayerId = 1,
                TargetPlayerId = 2,
                ActorTeam = TeamSide.Terrorist
            },
            new()
            {
                Id = 2,
                Type = DemoEventType.Kill,
                Tick = 150,
                ActorPlayerId = 3,
                TargetPlayerId = 1,
                ActorTeam = TeamSide.CounterTerrorist
            }
        };

        new TradeDetectionService().ApplyTradeFlags(events, tradeWindowSeconds: 2, tickRate: 64);

        Assert.True(events[0].IsTraded);
        Assert.Equal(2, events[0].TradeKillEventId);
        Assert.False(events[1].IsTraded);
    }

    [Fact]
    public void Does_not_mark_trade_outside_window()
    {
        var events = new List<DemoEvent>
        {
            new()
            {
                Id = 1,
                Type = DemoEventType.Kill,
                Tick = 100,
                ActorPlayerId = 1,
                TargetPlayerId = 2,
                ActorTeam = TeamSide.Terrorist
            },
            new()
            {
                Id = 2,
                Type = DemoEventType.Kill,
                Tick = 1000,
                ActorPlayerId = 3,
                TargetPlayerId = 1,
                ActorTeam = TeamSide.CounterTerrorist
            }
        };

        new TradeDetectionService().ApplyTradeFlags(events, tradeWindowSeconds: 2, tickRate: 64);
        Assert.False(events[0].IsTraded);
    }
}

public class OpeningDuelTests
{
    [Fact]
    public void Marks_first_kill_of_each_round()
    {
        var rounds = new[]
        {
            new RoundData { RoundNumber = 1 },
            new RoundData { RoundNumber = 2 }
        };
        var events = new List<DemoEvent>
        {
            new() { Id = 1, Type = DemoEventType.Kill, RoundNumber = 1, Tick = 200 },
            new() { Id = 2, Type = DemoEventType.Kill, RoundNumber = 1, Tick = 250 },
            new() { Id = 3, Type = DemoEventType.Kill, RoundNumber = 2, Tick = 500 }
        };

        new OpeningDuelService().MarkOpeningKills(events, rounds);

        Assert.True(events[0].IsOpeningKill);
        Assert.False(events[1].IsOpeningKill);
        Assert.True(events[2].IsOpeningKill);
    }
}

public class EventFilterTests
{
    [Fact]
    public void Filters_by_player_and_event_type()
    {
        var events = new[]
        {
            new DemoEvent { Id = 1, Type = DemoEventType.Kill, ActorPlayerId = 1, Tick = 10 },
            new DemoEvent { Id = 2, Type = DemoEventType.Kill, ActorPlayerId = 2, Tick = 20 },
            new DemoEvent { Id = 3, Type = DemoEventType.GrenadeThrow, ActorPlayerId = 1, Tick = 30 }
        };

        var filtered = new EventFilterService().Filter(events, new EventFilterCriteria
        {
            PlayerIds = [1],
            EventTypes = [DemoEventType.Kill]
        });

        Assert.Single(filtered);
        Assert.Equal(1, filtered[0].Id);
    }

    [Fact]
    public void Filters_alive_players_only()
    {
        var players = new[]
        {
            new InterpolatedPlayerState { PlayerId = 1, IsAlive = true, Name = "A" },
            new InterpolatedPlayerState { PlayerId = 2, IsAlive = false, Name = "B" }
        };

        var filtered = new EventFilterService().FilterPlayers(players, new EventFilterCriteria { AliveOnly = true });
        Assert.Single(filtered);
        Assert.Equal(1, filtered[0].PlayerId);
    }
}

public class TimelineOrderingTests
{
    [Fact]
    public void Events_order_by_tick_then_id()
    {
        var events = new List<DemoEvent>
        {
            new() { Id = 3, Tick = 20, Type = DemoEventType.Kill },
            new() { Id = 1, Tick = 10, Type = DemoEventType.RoundStart },
            new() { Id = 2, Tick = 20, Type = DemoEventType.GrenadeThrow }
        };

        var ordered = events.OrderBy(e => e.Tick).ThenBy(e => e.Id).ToList();
        Assert.Equal(new long[] { 1, 2, 3 }, ordered.Select(e => e.Id));
    }
}
