using System.Linq;
using VoxelEngine.Entities.CaveMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>The rules of the Magma Elemental's breaking platforms (<see cref="MagmaBreaks"/>).</summary>
public sealed class MagmaBreaksTests
{
    private const float Step = 0.05f;

    private static float SecondsUntil(MagmaBreaks breaks, int piece, MagmaBreakStage stage)
    {
        var seconds = 0f;
        while (breaks.StageOf(piece) != stage && seconds < 60f)
        {
            breaks.Update(Step);
            seconds += Step;
        }
        return seconds;
    }

    [Fact]
    public void ACrackedPieceShowsItsCracksThenGlowsAndOnlyThenFalls()
    {
        var breaks = new MagmaBreaks(4);
        Assert.True(breaks.TryCrack(2, phase: 1));
        Assert.Equal(MagmaBreakStage.Cracked, breaks.StageOf(2));

        var toGlow = SecondsUntil(breaks, 2, MagmaBreakStage.Glowing);
        Assert.True(toGlow > 0f, "it glowed the moment it cracked");
        Assert.Contains((2, MagmaBreakStage.Glowing), breaks.Changed);
        var toFall = SecondsUntil(breaks, 2, MagmaBreakStage.Gone);
        Assert.True(toFall > 0f, "it fell the moment it glowed");
        Assert.Contains((2, MagmaBreakStage.Gone), breaks.Changed);
        // Nobody drops without warning: the whole show is no shorter than the fight's own shortest announcement
        Assert.True(toGlow + toFall >= MagmaElementalConfig.MinAnnounceSeconds * 2f);

        breaks.Update(Step);
        Assert.Empty(breaks.Changed);
        Assert.Equal(MagmaBreakStage.Gone, breaks.StageOf(2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void NeverMoreThanThePhasesCapAreCrackedOrGoneAndThereIsAlwaysAPieceLeft(int phase)
    {
        var breaks = new MagmaBreaks(16);
        var cracked = Enumerable.Range(0, breaks.Count).Count(piece => breaks.TryCrack(piece, phase));
        Assert.Equal(cracked, breaks.Broken);
        Assert.InRange(cracked, 1, breaks.Count - 1);

        // Falling frees no room under the cap: a gone piece still counts
        for (var i = 0; i < 400; i++) breaks.Update(Step);
        Assert.False(breaks.TryCrack(breaks.Count - 1, phase));
        Assert.Equal(cracked, breaks.Broken);
    }

    [Fact]
    public void ALaterPhaseBreaksMoreThanAnEarlierOne()
    {
        int Reached(int phase)
        {
            var breaks = new MagmaBreaks(16);
            return Enumerable.Range(0, breaks.Count).Count(piece => breaks.TryCrack(piece, phase));
        }

        Assert.True(Reached(3) > Reached(1));
        Assert.True(Reached(2) >= Reached(1));
    }

    [Fact]
    public void APieceCracksOnlyWhileWholeSoItsClockNeverStartsOver()
    {
        var breaks = new MagmaBreaks(4);
        Assert.True(breaks.TryCrack(0, phase: 3));
        for (var i = 0; i < 10; i++) breaks.Update(Step);
        Assert.False(breaks.TryCrack(0, phase: 3));
        Assert.False(breaks.TryCrack(-1, phase: 3));
        Assert.False(breaks.TryCrack(4, phase: 3));
        Assert.Equal(1, breaks.Broken);
    }

    [Fact]
    public void MendingMakesEveryBrokenPieceWholeAndListsEachOnce()
    {
        var breaks = new MagmaBreaks(6);
        breaks.TryCrack(1, phase: 3);
        breaks.TryCrack(4, phase: 3);
        SecondsUntil(breaks, 1, MagmaBreakStage.Gone);
        breaks.Update(Step);

        breaks.MendAll();

        Assert.Equal(0, breaks.Broken);
        Assert.Equal([(1, MagmaBreakStage.Whole), (4, MagmaBreakStage.Whole)], breaks.Changed.OrderBy(c => c.Piece));
        Assert.True(breaks.TryCrack(1, phase: 1), "a mended piece could not be cracked again");
    }

    [Fact]
    public void APieceFoundGoneInALoadedWorldCountsUnderTheCapAndIsMendedLikeAnyOther()
    {
        var breaks = new MagmaBreaks(6);
        breaks.Adopt(3, gone: true);
        Assert.Empty(breaks.Changed);
        Assert.Equal(1, breaks.Broken);
        Assert.False(breaks.TryCrack(0, phase: 1));

        breaks.MendAll();
        Assert.Contains((3, MagmaBreakStage.Whole), breaks.Changed);
    }
}
