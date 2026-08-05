using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Analysis;

public sealed class TradeDetectionService
{
    /// <summary>
    /// Marks kills as potentially traded when the killer dies to the victim's teammate
    /// within the configured window. This is detected logic, not a tactical judgment.
    /// </summary>
    public void ApplyTradeFlags(IList<DemoEvent> events, double tradeWindowSeconds, int tickRate)
    {
        var windowTicks = (int)Math.Ceiling(tradeWindowSeconds * Math.Max(tickRate, 1));
        var kills = events.Where(e => e.Type == DemoEventType.Kill).OrderBy(e => e.Tick).ToList();

        foreach (var kill in kills)
        {
            kill.IsTraded = false;
            kill.TradeKillEventId = null;
        }

        for (var i = 0; i < kills.Count; i++)
        {
            var kill = kills[i];
            if (kill.ActorPlayerId is null || kill.TargetPlayerId is null)
                continue;

            for (var j = i + 1; j < kills.Count; j++)
            {
                var later = kills[j];
                if (later.Tick - kill.Tick > windowTicks)
                    break;

                // Killer dies to a player on the victim's team within the trade window.
                if (later.TargetPlayerId == kill.ActorPlayerId
                    && later.ActorTeam.HasValue
                    && kill.ActorTeam.HasValue
                    && later.ActorTeam != kill.ActorTeam)
                {
                    kill.IsTraded = true;
                    kill.TradeKillEventId = later.Id;
                    break;
                }
            }
        }
    }

}

public sealed class OpeningDuelService
{
    public void MarkOpeningKills(IList<DemoEvent> events, IEnumerable<RoundData> rounds)
    {
        foreach (var e in events.Where(x => x.Type == DemoEventType.Kill))
            e.IsOpeningKill = false;

        foreach (var round in rounds)
        {
            var first = events
                .Where(e => e.Type == DemoEventType.Kill && e.RoundNumber == round.RoundNumber)
                .OrderBy(e => e.Tick)
                .FirstOrDefault();
            if (first is not null)
                first.IsOpeningKill = true;
        }
    }
}

public sealed class RotationTimingService
{
    public sealed record RegionTransition(
        int PlayerId,
        string PlayerName,
        string RegionName,
        bool Entered,
        int Tick,
        float TimeSeconds);

    public IReadOnlyList<RegionTransition> DetectTransitions(
        IReadOnlyList<PositionSample> samples,
        IReadOnlyDictionary<int, string> playerNames,
        IEnumerable<(string Name, float MinX, float MinY, float MaxX, float MaxY)> regions,
        int tickRate)
    {
        var regionList = regions.ToList();
        var lastRegion = new Dictionary<int, string?>();
        var results = new List<RegionTransition>();

        foreach (var sample in samples.OrderBy(s => s.Tick).ThenBy(s => s.PlayerId))
        {
            string? current = null;
            foreach (var region in regionList)
            {
                if (sample.Position.X >= region.MinX && sample.Position.X <= region.MaxX
                    && sample.Position.Y >= region.MinY && sample.Position.Y <= region.MaxY)
                {
                    current = region.Name;
                    break;
                }
            }

            lastRegion.TryGetValue(sample.PlayerId, out var previous);
            if (previous == current)
                continue;

            if (previous is not null)
            {
                results.Add(new RegionTransition(
                    sample.PlayerId,
                    playerNames.GetValueOrDefault(sample.PlayerId, $"#{sample.PlayerId}"),
                    previous,
                    false,
                    sample.Tick,
                    tickRate > 0 ? sample.Tick / (float)tickRate : 0));
            }

            if (current is not null)
            {
                results.Add(new RegionTransition(
                    sample.PlayerId,
                    playerNames.GetValueOrDefault(sample.PlayerId, $"#{sample.PlayerId}"),
                    current,
                    true,
                    sample.Tick,
                    tickRate > 0 ? sample.Tick / (float)tickRate : 0));
            }

            lastRegion[sample.PlayerId] = current;
        }

        return results;
    }
}

public sealed class EventFilterService
{
    public IReadOnlyList<DemoEvent> Filter(
        IEnumerable<DemoEvent> events,
        EventFilterCriteria criteria)
    {
        return events.Where(e => Matches(e, criteria)).OrderBy(e => e.Tick).ToList();
    }

    public IReadOnlyList<InterpolatedPlayerState> FilterPlayers(
        IEnumerable<InterpolatedPlayerState> players,
        EventFilterCriteria criteria)
    {
        return players.Where(p =>
        {
            if (criteria.AliveOnly && !p.IsAlive)
                return false;
            if (criteria.PlayerIds is { Count: > 0 } && !criteria.PlayerIds.Contains(p.PlayerId))
                return false;
            if (criteria.Team is not null && p.Team != criteria.Team)
                return false;
            return true;
        }).ToList();
    }

    private static bool Matches(DemoEvent e, EventFilterCriteria c)
    {
        if (c.EventTypes is { Count: > 0 } && !c.EventTypes.Contains(e.Type))
            return false;
        if (c.PlayerIds is { Count: > 0 })
        {
            var involved = (e.ActorPlayerId is int a && c.PlayerIds.Contains(a))
                           || (e.TargetPlayerId is int t && c.PlayerIds.Contains(t))
                           || (e.AssisterPlayerId is int s && c.PlayerIds.Contains(s));
            if (!involved) return false;
        }

        if (c.Team is not null && e.ActorTeam != c.Team)
            return false;
        if (c.UtilityTypes is { Count: > 0 })
        {
            if (e.UtilityType is null || !c.UtilityTypes.Contains(e.UtilityType.Value))
                return false;
        }

        if (c.Weapons is { Count: > 0 })
        {
            if (e.Weapon is null || !c.Weapons.Contains(e.Weapon, StringComparer.OrdinalIgnoreCase))
                return false;
        }

        if (c.BombSite is not null && e.BombSite != c.BombSite)
            return false;

        return true;
    }
}

public sealed class EventFilterCriteria
{
    public HashSet<int>? PlayerIds { get; set; }
    public TeamSide? Team { get; set; }
    public HashSet<DemoEventType>? EventTypes { get; set; }
    public HashSet<UtilityType>? UtilityTypes { get; set; }
    public HashSet<string>? Weapons { get; set; }
    public BombSite? BombSite { get; set; }
    public bool AliveOnly { get; set; }
}
