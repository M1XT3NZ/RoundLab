using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Analysis;

public sealed class KillfeedEntry
{
    public required DemoEvent Event { get; init; }
    public string AttackerName { get; init; } = "?";
    public string VictimName { get; init; } = "?";
    public TeamSide AttackerTeam { get; init; }
    public TeamSide VictimTeam { get; init; }
    public string WeaponLabel { get; init; } = string.Empty;
    public bool Headshot { get; init; }
    public bool Wallbang { get; init; }
    public bool IsTraded { get; init; }
    public bool IsOpeningKill { get; init; }
    public int Tick { get; init; }
    public float AgeSeconds { get; init; }
}

public sealed class KillfeedService
{
    public IReadOnlyList<KillfeedEntry> GetEntries(
        IEnumerable<DemoEvent> events,
        IReadOnlyDictionary<int, PlayerInfo> players,
        int roundNumber,
        float currentTick,
        int tickRate,
        int maxEntries = 6,
        float visibleSeconds = 8f,
        IReadOnlyDictionary<int, TeamSide>? roundSides = null)
    {
        tickRate = Math.Max(tickRate, 1);
        var minTick = currentTick - visibleSeconds * tickRate;

        var kills = events
            .Where(e => e.Type == DemoEventType.Kill
                        && e.RoundNumber == roundNumber
                        && e.Tick <= currentTick
                        && e.Tick >= minTick)
            .OrderByDescending(e => e.Tick)
            .ThenByDescending(e => e.Id)
            .Take(maxEntries)
            .OrderBy(e => e.Tick)
            .ThenBy(e => e.Id)
            .ToList();

        var result = new List<KillfeedEntry>(kills.Count);
        foreach (var kill in kills)
        {
            var attacker = Resolve(players, kill.ActorPlayerId);
            var victim = Resolve(players, kill.TargetPlayerId);
            var attackerTeam = kill.ActorTeam
                               ?? ResolveSide(roundSides, kill.ActorPlayerId)
                               ?? attacker?.Team
                               ?? TeamSide.Unknown;
            var victimTeam = ResolveSide(roundSides, kill.TargetPlayerId)
                             ?? victim?.Team
                             ?? (attackerTeam == TeamSide.Terrorist
                                 ? TeamSide.CounterTerrorist
                                 : attackerTeam == TeamSide.CounterTerrorist
                                     ? TeamSide.Terrorist
                                     : TeamSide.Unknown);

            result.Add(new KillfeedEntry
            {
                Event = kill,
                AttackerName = attacker?.Name ?? $"#{kill.ActorPlayerId}",
                VictimName = victim?.Name ?? $"#{kill.TargetPlayerId}",
                AttackerTeam = attackerTeam,
                VictimTeam = victimTeam,
                WeaponLabel = FormatWeapon(kill.Weapon),
                Headshot = kill.Headshot,
                Wallbang = kill.Wallbang,
                IsTraded = kill.IsTraded,
                IsOpeningKill = kill.IsOpeningKill,
                Tick = kill.Tick,
                AgeSeconds = (currentTick - kill.Tick) / tickRate
            });
        }

        return result;
    }

    private static TeamSide? ResolveSide(IReadOnlyDictionary<int, TeamSide>? sides, int? id)
    {
        if (sides is null || id is null) return null;
        return sides.TryGetValue(id.Value, out var side) ? side : null;
    }

    private static PlayerInfo? Resolve(IReadOnlyDictionary<int, PlayerInfo> players, int? id)
    {
        if (id is null) return null;
        return players.TryGetValue(id.Value, out var p) ? p : null;
    }

    private static string FormatWeapon(string? weapon)
    {
        if (string.IsNullOrWhiteSpace(weapon)) return "—";
        var w = weapon;
        if (w.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase))
            w = w[7..];
        return w.Replace('_', ' ');
    }
}
