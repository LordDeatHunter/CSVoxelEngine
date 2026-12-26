using System.Numerics;
using VoxelEngine.Simulation.Dungeons.Readouts;
using VoxelEngine.UI.Dungeons;
using Xunit;

namespace VoxelEngine.Tests.UI.Dungeons;

/// <summary>
/// The dungeon strip over time (<see cref="DungeonStrip"/>): in with a readout and out without one, its pieces breaking one
/// after another, another place shown as it stands, and a key counted once it has flown in.
/// </summary>
public sealed class DungeonStripTests
{
    private const float Step = 0.02f;

    private static DungeonReadout Floor(int killed, string place = "Floor 1/3", int? keys = null) =>
        new("tower", place, new DungeonRow(DungeonPiece.Skeleton, killed, 6), Keys: keys);

    private static void Run(DungeonStrip strip, DungeonReadout? readout, float seconds)
    {
        for (var t = 0f; t < seconds; t += Step) strip.Update(Step, readout);
    }

    [Fact]
    public void ItSlidesInWithAReadoutAndOutWithoutOneStillSayingWhatItSaid()
    {
        var strip = new DungeonStrip();
        Run(strip, null, 1f);
        Assert.Equal(0f, strip.Visibility);

        Run(strip, Floor(2), 2f);
        Assert.True(strip.Visibility > 0.95f);

        strip.Update(Step, null);
        Assert.InRange(strip.Visibility, 0.01f, 0.99f);
        Assert.Equal(Floor(2), strip.Shown);
        Run(strip, null, 3f);
        Assert.Equal(0f, strip.Visibility);
    }

    [Fact]
    public void PiecesThatFellTogetherBreakOneAfterAnother()
    {
        var strip = new DungeonStrip();
        Run(strip, Floor(0), 1f);
        strip.Update(Step, Floor(3));
        var alone = false;
        for (var t = 0f; t < 5f; t += Step)
        {
            strip.Update(Step, Floor(3));
            // A piece starts only once the one before it is done
            for (var i = 1; i < 3; i++)
                if (strip.Main.BreakOf(i) > 0f) Assert.Equal(1f, strip.Main.BreakOf(i - 1));
            alone |= strip.Main.BreakOf(0) >= 1f && strip.Main.BreakOf(2) <= 0f;
        }
        Assert.True(alone, "all broke at once");
        Assert.Equal(1f, strip.Main.BreakOf(2));
        Assert.Equal(0f, strip.Main.BreakOf(3));
    }

    [Fact]
    public void AnotherPlaceShowsItsPiecesAsTheyStand()
    {
        var strip = new DungeonStrip();
        Run(strip, Floor(0), 1f);
        strip.Update(Step, Floor(4, "Floor 2/3"));
        Assert.Equal(4, strip.Main.Done);
        Assert.Equal(0f, strip.Main.Breaking);
        Assert.True(strip.PlaceGlow > 0f);

        // Coming back in later starts from what is there too
        Run(strip, null, 3f);
        strip.Update(Step, Floor(6, "Floor 2/3"));
        Assert.Equal(6, strip.Main.Done);
    }

    [Fact]
    public void APieceThatCameBackIsWholeAtOnce()
    {
        var strip = new DungeonStrip();
        Run(strip, Floor(4), 1f);
        strip.Update(Step, Floor(1));
        Assert.Equal(1, strip.Main.Done);
        Assert.Equal(0f, strip.Main.BreakOf(1));
    }

    [Fact]
    public void AKeyIsCountedOnceItHasFlownIn()
    {
        var strip = new DungeonStrip();
        Run(strip, Floor(0, keys: 0), 1f);
        strip.FlyKey(new Vector3(1f, 2f, 3f));
        strip.Update(Step, Floor(0, keys: 1));
        Assert.Equal(0, strip.Shown.Keys);
        Assert.Single(strip.Flights);

        Run(strip, Floor(0, keys: 1), GardenPlayConfig.KeyFlySeconds);
        Assert.Empty(strip.Flights);
        Assert.Equal(1, strip.Shown.Keys);

        // One spent is gone at once
        strip.FlyKey(Vector3.Zero);
        strip.Update(Step, Floor(0, keys: 0));
        Assert.Equal(0, strip.Shown.Keys);
    }
}
