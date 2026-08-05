using RoundLab.Domain.Models;

namespace RoundLab.Application.Playback;

public sealed class PositionInterpolator
{
    public InterpolatedPlayerState? Interpolate(
        IReadOnlyList<PositionSample> samples,
        int playerId,
        float tick,
        Func<int, string> nameResolver)
    {
        if (samples.Count == 0)
            return null;

        PositionSample? before = null;
        PositionSample? after = null;

        // samples expected sorted by tick for this player; binary search across mixed stream
        for (var i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            if (s.PlayerId != playerId)
                continue;

            if (s.Tick <= tick)
                before = s;
            else
            {
                after = s;
                break;
            }
        }

        if (before is null && after is null)
            return null;

        if (before is null)
            return ToState(after!.Value, nameResolver);

        if (after is null)
            return ToState(before.Value, nameResolver);

        var span = after.Value.Tick - before.Value.Tick;
        var t = span <= 0 ? 0f : (tick - before.Value.Tick) / span;
        t = Math.Clamp(t, 0f, 1f);

        return new InterpolatedPlayerState
        {
            PlayerId = playerId,
            Name = nameResolver(playerId),
            Position = Vector3.Lerp(before.Value.Position, after.Value.Position, t),
            View = ViewAngles.Lerp(before.Value.View, after.Value.View, t),
            IsAlive = t < 0.5f ? before.Value.IsAlive : after.Value.IsAlive,
            Team = t < 0.5f ? before.Value.Team : after.Value.Team,
            Health = (int)MathF.Round((1 - t) * before.Value.Health + t * after.Value.Health),
            Armour = (int)MathF.Round((1 - t) * before.Value.Armour + t * after.Value.Armour),
            ActiveWeapon = t < 0.5f ? before.Value.ActiveWeapon : after.Value.ActiveWeapon
        };
    }

    public IReadOnlyList<InterpolatedPlayerState> InterpolateAll(
        IReadOnlyList<PositionSample> samples,
        float tick,
        IEnumerable<int> playerIds,
        Func<int, string> nameResolver)
    {
        var result = new List<InterpolatedPlayerState>();
        foreach (var id in playerIds)
        {
            var state = Interpolate(samples, id, tick, nameResolver);
            if (state is not null)
                result.Add(state);
        }

        return result;
    }

    private static InterpolatedPlayerState ToState(PositionSample s, Func<int, string> nameResolver) =>
        new()
        {
            PlayerId = s.PlayerId,
            Name = nameResolver(s.PlayerId),
            Position = s.Position,
            View = s.View,
            IsAlive = s.IsAlive,
            Team = s.Team,
            Health = s.Health,
            Armour = s.Armour,
            ActiveWeapon = s.ActiveWeapon
        };
}
