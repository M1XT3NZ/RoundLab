using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Application.Playback;

public sealed class PlaybackEngine
{
    private readonly PositionInterpolator _interpolator = new();
    private readonly object _gate = new();

    public ProcessedMatchData? Match { get; private set; }
    public IReadOnlyList<PositionSample> RoundSamples { get; private set; } = [];
    public RoundData? CurrentRound { get; private set; }
    public float CurrentTick { get; private set; }
    public bool IsPlaying { get; private set; }
    public double Speed { get; set; } = 1.0;
    public bool PauseOnImportantEvents { get; set; } = true;

    public static IReadOnlyList<double> AvailableSpeeds { get; } = [0.25, 0.5, 1.0, 2.0, 4.0, 8.0];

    public event Action? StateChanged;
    public event Action<DemoEvent>? ImportantEventReached;

    public void LoadRound(ProcessedMatchData match, RoundData round, IReadOnlyList<PositionSample> samples)
    {
        lock (_gate)
        {
            Match = match;
            CurrentRound = round;
            RoundSamples = samples;
            CurrentTick = round.FreezeEndTick > 0 ? round.FreezeEndTick : round.StartTick;
            IsPlaying = false;
        }

        StateChanged?.Invoke();
    }

    public void Play()
    {
        IsPlaying = true;
        StateChanged?.Invoke();
    }

    public void Pause()
    {
        IsPlaying = false;
        StateChanged?.Invoke();
    }

    public void TogglePlayPause()
    {
        if (IsPlaying) Pause();
        else Play();
    }

    public void SeekToTick(float tick)
    {
        if (CurrentRound is null) return;
        CurrentTick = Math.Clamp(tick, CurrentRound.StartTick, CurrentRound.EndTick);
        StateChanged?.Invoke();
    }

    public void SeekRelative(float tickDelta) => SeekToTick(CurrentTick + tickDelta);

    public void StepFrame(int direction)
    {
        if (Match is null) return;
        var step = Math.Max(1, Match.TickRate / 32);
        SeekRelative(direction * step);
    }

    public bool SeekToNextEvent()
    {
        if (Match is null || CurrentRound is null) return false;
        var next = Match.Events
            .Where(e => e.RoundNumber == CurrentRound.RoundNumber && e.Tick > CurrentTick)
            .OrderBy(e => e.Tick)
            .FirstOrDefault();
        if (next is null) return false;
        SeekToTick(next.Tick);
        return true;
    }

    public bool SeekToPreviousEvent()
    {
        if (Match is null || CurrentRound is null) return false;
        var prev = Match.Events
            .Where(e => e.RoundNumber == CurrentRound.RoundNumber && e.Tick < CurrentTick - 0.5f)
            .OrderByDescending(e => e.Tick)
            .FirstOrDefault();
        if (prev is null) return false;
        SeekToTick(prev.Tick);
        return true;
    }

    public void Advance(TimeSpan wallDelta)
    {
        if (!IsPlaying || Match is null || CurrentRound is null)
            return;

        var tickDelta = (float)(wallDelta.TotalSeconds * Match.TickRate * Speed);
        var previousTick = CurrentTick;
        var target = CurrentTick + tickDelta;

        if (PauseOnImportantEvents)
        {
            var important = Match.Events
                .Where(e => e.RoundNumber == CurrentRound.RoundNumber
                            && e.Tick > previousTick
                            && e.Tick <= target
                            && IsImportant(e))
                .OrderBy(e => e.Tick)
                .FirstOrDefault();

            if (important is not null)
            {
                CurrentTick = important.Tick;
                IsPlaying = false;
                StateChanged?.Invoke();
                ImportantEventReached?.Invoke(important);
                return;
            }
        }

        if (target >= CurrentRound.EndTick)
        {
            CurrentTick = CurrentRound.EndTick;
            IsPlaying = false;
        }
        else
        {
            CurrentTick = target;
        }

        StateChanged?.Invoke();
    }

    public IReadOnlyList<InterpolatedPlayerState> GetPlayerStates()
    {
        if (Match is null || CurrentRound is null)
            return [];

        var ids = Match.Players.Select(p => p.PlayerId);
        return _interpolator.InterpolateAll(
            RoundSamples,
            CurrentTick,
            ids,
            id => Match.Players.FirstOrDefault(p => p.PlayerId == id)?.Name ?? $"#{id}");
    }

    public float Progress
    {
        get
        {
            if (CurrentRound is null) return 0;
            var span = CurrentRound.EndTick - CurrentRound.StartTick;
            return span <= 0 ? 0 : (CurrentTick - CurrentRound.StartTick) / span;
        }
    }

    public TimeSpan CurrentTime
    {
        get
        {
            if (Match is null || CurrentRound is null || Match.TickRate <= 0)
                return TimeSpan.Zero;
            return TimeSpan.FromSeconds((CurrentTick - CurrentRound.StartTick) / (double)Match.TickRate);
        }
    }

    private static bool IsImportant(DemoEvent e) =>
        e.Type is DemoEventType.Kill
            or DemoEventType.BombPlant
            or DemoEventType.BombDefuse
            or DemoEventType.BombExplosion
            or DemoEventType.RoundEnd;
}
