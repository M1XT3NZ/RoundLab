using RoundLab.Application.Analysis;
using RoundLab.Domain.Enums;
using RoundLab.Domain.Models;

namespace RoundLab.Tests.Unit;

public class PovRecordingTests
{
    [Fact]
    public void ProcessedMatch_stores_pov_metadata()
    {
        var data = new ProcessedMatchData
        {
            RecordingKind = DemoRecordingKind.Pov,
            RecordingClientName = "s1mple",
            PovPlayerId = 3,
            Players =
            {
                new PlayerInfo { PlayerId = 3, Name = "s1mple", Team = TeamSide.Terrorist }
            }
        };

        Assert.Equal(DemoRecordingKind.Pov, data.RecordingKind);
        Assert.Equal(3, data.PovPlayerId);
        Assert.Equal("s1mple", data.RecordingClientName);
    }

    [Fact]
    public void SmokeOccupancy_still_works_for_pov_review_context()
    {
        // Sanity: POV viewport shares the same tick/event world as map overlays.
        var smokes = SmokeOccupancy.GetActiveSmokes(
            [
                new DemoEvent
                {
                    Type = DemoEventType.GrenadeDetonate,
                    UtilityType = UtilityType.Smoke,
                    Tick = 10,
                    EndTick = 500,
                    Position = new Vector3(100, 100, 0)
                }
            ],
            currentTick: 100,
            tickRate: 64);

        Assert.Single(smokes);
        Assert.True(SmokeOccupancy.IsInsideAny(new Vector3(110, 110, 0), smokes));
    }
}
