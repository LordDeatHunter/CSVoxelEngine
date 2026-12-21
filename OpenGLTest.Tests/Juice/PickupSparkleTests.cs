using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Particles;
using Xunit;

namespace VoxelEngine.Tests.Juice;

/// <summary>
/// The pickup sparkle (<see cref="PickupSparkle"/>, <see cref="FireParticleKind.Glint"/>): each star grows dot -> plus
/// -> hollow plus and never back, a burst's stars wink in turn, and the tint keeps the item's hue, lifts a dark
/// colorful item as bright as a light one, and keeps a gray one dimmer, never white.
/// </summary>
public sealed class PickupSparkleTests
{
    [Fact]
    public void AGlintGrowsFromDotToPlusToHollowPlusAndNeverBack()
    {
        Assert.Equal(0, FireParticle.GlintFrameAt(0f));
        Assert.Equal(2, FireParticle.GlintFrameAt(0.99f));
        var frames = Enumerable.Range(0, 101).Select(i => FireParticle.GlintFrameAt(i / 100f)).ToArray();
        for (var i = 1; i < frames.Length; i++)
            Assert.True(frames[i] >= frames[i - 1], $"frame went back at {i}%");
        Assert.Contains(1, frames);
    }

    [Fact]
    public void AWaitingGlintIsUnseenAndStillThenShowsAndGoesOut()
    {
        var start = new Vector3(3f, 70f, -2f);
        var glint = FireParticle.Glint(start, (200, 100, 50), delay: 0.2f, new Random(1));
        Assert.Equal(0f, glint.Alpha);

        Assert.True(glint.Update(0.1f));
        Assert.Equal(0f, glint.Alpha);
        Assert.Equal(start, glint.Position);

        Assert.True(glint.Update(0.12f));
        Assert.True(glint.Alpha > 0f);
        Assert.Equal(((byte)200, (byte)100, (byte)50), glint.Color);
        Assert.Equal(0, glint.GlintFrame);

        var alive = true;
        for (var t = 0; t < 100 && alive; t++) alive = glint.Update(0.05f);
        Assert.False(alive, "a glint must go out");
    }

    [Fact]
    public void ABurstsStarsWinkOneAfterAnother()
    {
        var fire = new FireParticleSystem();
        fire.Glints(Vector3.Zero, (255, 255, 255), count: 4, spread: 0.4f, stagger: 0.1f, new Random(2));
        var glints = fire.Particles.Where(p => p.Kind == FireParticleKind.Glint).ToArray();
        Assert.Equal(4, glints.Length);

        // Just past the first star's wait, the last has not shown yet
        fire.Update(0.06f, [], Vector3.Zero);
        Assert.True(glints[0].Alpha > 0f);
        Assert.Equal(0f, glints[^1].Alpha);
    }

    [Fact]
    public void GlintsAreDrawnAsAddedLight()
    {
        FireParticleKind[] kinds = [FireParticleKind.Smoke, FireParticleKind.Glint, FireParticleKind.Ember];
        var order = new int[kinds.Length];
        var additive = FireParticleRenderer.OrderForDraw(kinds, [1f, 2f, 3f], order);
        Assert.Equal(2, additive);
        Assert.Equal(0, order[^1]);
    }

    private static int[] Channels((byte R, byte G, byte B) c) => [c.R, c.G, c.B];

    [Theory]
    [InlineData(0.08f, 0.08f, 0.1f)]
    [InlineData(1f, 0.85f, 0.2f)]
    [InlineData(0.2f, 0.6f, 0.3f)]
    [InlineData(0.5f, 0.5f, 0.5f)]
    [InlineData(0.95f, 0.95f, 0.95f)]
    public void TheTintKeepsTheHueAndIsNeverWhite(float r, float g, float b)
    {
        var source = new[] { r, g, b };
        var tint = Channels(PickupSparkle.Tint(new Vector3(r, g, b)));
        for (var i = 0; i < 3; i++)
        for (var j = 0; j < 3; j++)
            if (source[i] > source[j]) Assert.True(tint[i] >= tint[j]);
        Assert.True(tint.Min() < 200, "a glint must not be white");
    }

    [Fact]
    public void ADarkColorfulItemGlintsAsBrightAsALightOneAndAGrayOneDimmer()
    {
        var light = Channels(PickupSparkle.Tint(new Vector3(1f, 0.85f, 0.2f))).Max();
        var dark = Channels(PickupSparkle.Tint(new Vector3(0.3f, 0.25f, 0.06f))).Max();
        var gray = Channels(PickupSparkle.Tint(new Vector3(0.9f, 0.9f, 0.9f))).Max();
        Assert.InRange(dark, light - 2, light + 2);
        Assert.True(gray < light);
    }

    [Fact]
    public void BlackTakesTheFallbackHueAndARareItemItsRarityColor()
    {
        Assert.Equal(PickupSparkle.Tint(JuiceConfig.PickupGlintFallbackColor), PickupSparkle.Tint(Vector3.Zero));
        var rare = Rarities.Color(Rarity.Rare);
        Assert.Equal(new Vector3(rare.R, rare.G, rare.B) / 255f, PickupSparkle.BaseColor(1, Rarity.Rare));
    }
}
