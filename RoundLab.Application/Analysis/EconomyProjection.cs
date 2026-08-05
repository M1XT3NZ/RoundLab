using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Analysis;

public sealed class PlayerEconomyRow
{
    public int PlayerId { get; init; }
    public string Name { get; init; } = string.Empty;
    public TeamSide Team { get; init; }
    public int Money { get; init; }
    public int EquipValue { get; init; }
    public string EquipmentSummary { get; init; } = string.Empty;
    public string UtilitySummary { get; init; } = string.Empty;
    public int UtilityCount { get; init; }
}

public sealed class RoundEconomySnapshot
{
    public int RoundNumber { get; init; }
    public int CounterTerroristEquipValue { get; init; }
    public int TerroristEquipValue { get; init; }
    public int CounterTerroristMoney { get; init; }
    public int TerroristMoney { get; init; }
    public IReadOnlyList<PlayerEconomyRow> Players { get; init; } = [];
    public string SummaryText { get; init; } = string.Empty;
}

public sealed class EconomyProjection
{
    public RoundEconomySnapshot Project(
        RoundData round,
        IReadOnlyDictionary<int, PlayerInfo> players)
    {
        var rows = new List<PlayerEconomyRow>();
        var ctMoney = 0;
        var tMoney = 0;

        foreach (var (pid, side) in round.PlayerSides
                     .OrderBy(kv => kv.Value is TeamSide.CounterTerrorist ? 0 : kv.Value is TeamSide.Terrorist ? 1 : 2)
                     .ThenBy(kv => kv.Key))
        {
            players.TryGetValue(pid, out var info);
            var money = round.PlayerMoney.GetValueOrDefault(pid);
            var equip = round.PlayerEquipValues.GetValueOrDefault(pid);
            var items = round.PlayerEquipment.GetValueOrDefault(pid) ?? [];
            var util = round.Utility.AvailableAtStart.GetValueOrDefault(pid)
                       ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            if (side == TeamSide.CounterTerrorist) ctMoney += money;
            else if (side == TeamSide.Terrorist) tMoney += money;

            rows.Add(new PlayerEconomyRow
            {
                PlayerId = pid,
                Name = info?.Name ?? $"#{pid}",
                Team = side,
                Money = money,
                EquipValue = equip,
                EquipmentSummary = SummarizeEquipment(items),
                UtilitySummary = SummarizeUtility(util),
                UtilityCount = util.Values.Sum()
            });
        }

        var ctEquip = round.CounterTerroristEquipValue;
        var tEquip = round.TerroristEquipValue;
        return new RoundEconomySnapshot
        {
            RoundNumber = round.RoundNumber,
            CounterTerroristEquipValue = ctEquip,
            TerroristEquipValue = tEquip,
            CounterTerroristMoney = ctMoney,
            TerroristMoney = tMoney,
            Players = rows,
            SummaryText = $"CT ${ctEquip:N0}  ·  T ${tEquip:N0}"
        };
    }

    private static string SummarizeEquipment(IReadOnlyList<string> items)
    {
        if (items.Count == 0) return "—";
        var guns = items
            .Select(ShortWeapon)
            .Where(w => !IsUtilityName(w) && !w.Contains("knife", StringComparison.OrdinalIgnoreCase)
                                         && !w.Equals("c4", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToList();
        return guns.Count == 0 ? "—" : string.Join("/", guns);
    }

    private static string SummarizeUtility(IReadOnlyDictionary<string, int> util)
    {
        if (util.Count == 0) return "—";
        static string Letter(string key) => key.ToLowerInvariant() switch
        {
            "smoke" => "S",
            "flashbang" => "F",
            "hegrenade" => "H",
            "molotov" or "incendiary" => "M",
            "decoy" => "D",
            _ => "?"
        };

        return string.Join("", util
            .OrderBy(kv => kv.Key)
            .SelectMany(kv => Enumerable.Repeat(Letter(kv.Key), kv.Value)));
    }

    private static string ShortWeapon(string name)
    {
        var w = name;
        if (w.StartsWith("weapon_", StringComparison.OrdinalIgnoreCase))
            w = w[7..];
        return w.Replace('_', ' ');
    }

    private static bool IsUtilityName(string name)
    {
        var w = name.ToLowerInvariant();
        return w.Contains("flash") || w.Contains("smoke") || w.Contains("hegrenade")
               || w.Contains("molotov") || w.Contains("incendiary") || w.Contains("incgrenade")
               || w.Contains("decoy");
    }
}
