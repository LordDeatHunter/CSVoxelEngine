using System;
using System.Numerics;
using VoxelEngine.Effects.Post;
using Xunit;

namespace VoxelEngine.Tests.Effects.Post;

/// <summary>
/// The bloom chain (<see cref="Bloom"/>, the twin of BloomRenderer and its two shaders): the mip chain
/// stays inside its bounds, the tent keeps energy, the Karis average tames a single hot texel and the
/// composite is the identity when the bloom is off.
/// </summary>
public sealed class BloomTests
{
    [Fact]
    public void TheTentKeepsTheGlowsEnergy()
    {
        var sum = 0f;
        foreach (var w in Bloom.TentWeights) sum += w;
        Assert.Equal(1f, sum, 5);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(3840, 2160)]
    [InlineData(1280, 720)]
    [InlineData(64, 48)]
    public void TheChainNeverExceedsItsMaxAndNoMipFallsUnderTheMinimumSide(int w, int h)
    {
        const int max = 6, min = 4;
        var count = Bloom.MipCount(w, h, max, min);
        Assert.InRange(count, 1, max);
        for (var i = 0; i < count; i++)
        {
            var (mw, mh) = Bloom.MipSize(w, h, i);
            Assert.True(Math.Min(mw, mh) >= min, $"mip {i} of {w}x{h} is {mw}x{mh}");
        }
    }

    [Fact]
    public void ATinyViewportGetsNoChainAndALargerOneNeverFewerMips()
    {
        Assert.Equal(0, Bloom.MipCount(4, 4, 6, 4));
        var previous = 0;
        for (var side = 2; side <= 4096; side *= 2)
        {
            var count = Bloom.MipCount(side, side, 6, 4);
            Assert.True(count >= previous);
            previous = count;
        }
    }

    [Fact]
    public void ZeroStrengthOrNoMipsLeavesTheSceneUntouched()
    {
        var scene = new Vector3(0.3f, 0.5f, 0.7f);
        var chain = new Vector3(5f, 4f, 3f);
        Assert.Equal(scene, Bloom.Composite(scene, chain, 0f, 6));
        Assert.Equal(scene, Bloom.Composite(scene, chain, 1f, 0));
    }

    [Fact]
    public void TheStrengthMeansTheSameWhateverTheMipCount()
    {
        // mip 0 accumulates one full copy of the glow per level, so the composite of that sum is the
        // strength times the glow regardless of how many levels the viewport got
        var glow = new Vector3(1f, 0.5f, 0.25f);
        for (var mips = 1; mips <= 8; mips++)
        {
            var added = Bloom.Composite(Vector3.Zero, glow * mips, 0.8f, mips);
            Assert.True(Vector3.Distance(glow * 0.8f, added) < 1e-5f, $"{mips} mips");
        }
    }

    [Fact]
    public void TheKarisAverageBoundsASingleHotGroup()
    {
        // one group a thousand times over-bright among dark ones: a plain average would follow it,
        // the Karis average stays near the dark groups
        Span<Vector3> groups = [new(1000f), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero];
        Span<float> shares = [0.5f, 0.125f, 0.125f, 0.125f, 0.125f];
        var karis = Bloom.KarisAverage(groups, shares);
        Assert.True(karis.X < 1f / 0.125f, $"karis {karis.X}");
        Assert.True(karis.X < 0.5f * 1000f / 10f);
    }

    [Fact]
    public void TheKarisAverageOfEqualGroupsIsThatGroup()
    {
        Span<Vector3> groups = [new(2f, 1f, 0.5f), new(2f, 1f, 0.5f), new(2f, 1f, 0.5f)];
        Span<float> shares = [0.5f, 0.25f, 0.25f];
        Assert.True(Vector3.Distance(new Vector3(2f, 1f, 0.5f), Bloom.KarisAverage(groups, shares)) < 1e-5f);
    }
}
