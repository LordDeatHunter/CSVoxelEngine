using VoxelEngine.Items;
using VoxelEngine.Railway;
using Xunit;

namespace VoxelEngine.Tests.Railway;

/// <summary>
/// Mining track (<see cref="TrackMining"/>): only a pickaxe does it, blow by blow at the tool's pace, on one section at a
/// time, and a section left alone is whole again.
/// </summary>
public sealed class TrackMiningTests
{
    private const float Gap = 0.3f;
    private const float Third = RailConfig.TrackHardness / 3f + 0.01f;

    public TrackMiningTests() => TestContent.EnsureLoaded();

    private static TrackBlow Blow(TrackMining mining, double at, int span = 1, float along = 4f) =>
        mining.Hit(span, along, Third, Gap, at, slackSeconds: 0);

    [Theory]
    [InlineData("primitive_pickaxe", true)]
    [InlineData("iron_pickaxe", true)]
    [InlineData("iron_axe", false)]
    [InlineData("rail", false)]
    public void OnlyAPickaxeMinesTrack(string item, bool mines) =>
        Assert.Equal(mines, TrackMining.CanMine(ContentRegistry.RequireItem(item)));

    [Fact]
    public void ABareHandDoesNot() => Assert.False(TrackMining.CanMine(null));

    [Fact]
    public void BlowsAddUpUntilTheSectionBreaks()
    {
        var mining = new TrackMining();

        Assert.Equal(TrackBlow.Hit, Blow(mining, 0));
        var first = mining.ProgressOn(1, 4f, 0);
        Assert.Equal(TrackBlow.Hit, Blow(mining, Gap));
        Assert.True(mining.ProgressOn(1, 4f, Gap) > first && first > 0f);
        Assert.Equal(TrackBlow.Broke, Blow(mining, 2 * Gap));
        Assert.Equal(0f, mining.ProgressOn(1, 4f, 2 * Gap));
    }

    [Fact]
    public void ABlowFasterThanTheToolSwingsCountsForNothing()
    {
        var mining = new TrackMining();
        Blow(mining, 0);
        var before = mining.ProgressOn(1, 4f, 0);

        for (var i = 1; i < 10; i++) Assert.Equal(TrackBlow.None, Blow(mining, Gap * i / 11));

        Assert.Equal(before, mining.ProgressOn(1, 4f, Gap * 0.9));
    }

    [Fact]
    public void AnotherSectionOrARestStartsOver()
    {
        var mining = new TrackMining();
        Blow(mining, 0);
        Blow(mining, Gap);

        Assert.Equal(TrackBlow.Hit, Blow(mining, 2 * Gap, along: 8f));
        Assert.Equal(TrackBlow.Hit, Blow(mining, 3 * Gap, span: 2, along: 8f));
        Assert.Equal(TrackBlow.Hit, Blow(mining, 4 * Gap, span: 2, along: 8f));
        var rested = 4 * Gap + RailConfig.TrackMendSeconds + 0.1;
        Assert.Equal(0f, mining.ProgressOn(2, 8f, rested));
        Assert.Equal(TrackBlow.Hit, Blow(mining, rested, span: 2, along: 8f));
    }
}
