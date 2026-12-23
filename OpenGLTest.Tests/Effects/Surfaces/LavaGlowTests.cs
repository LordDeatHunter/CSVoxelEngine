using System;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;
using VoxelEngine.Map;
using Xunit;

namespace VoxelEngine.Tests.Effects.Surfaces;

/// <summary>
/// The lava glow (<see cref="LavaGlow"/>, the twin of test-fragment.glsl's lava branch) and what it asks of
/// the lava tile: the shader brightens what is stored, so the frames must be painted to come out as molten
/// rock with bright veins, never as one yellow sheet, and must run as one slow loop.
/// </summary>
public sealed class LavaGlowTests
{
    public LavaGlowTests() => TestContent.EnsureLoaded();

    [Fact]
    public void CrustKeepsItsColorAndMoltenRockIsLifted()
    {
        var crust = new Vector3(0.15f, 0.13f, 0.17f);
        Assert.Equal(0f, LavaGlow.Molten(crust));
        Assert.Equal(crust, LavaGlow.Shown(crust, 1f));

        var molten = new Vector3(0.34f, 0.18f, 0.09f);
        var shown = LavaGlow.Shown(molten, 1f);
        Assert.True(shown.X > molten.X && shown.Y > molten.Y && shown.Z > molten.Z);
        // The redder the texel, the more of the glow it takes
        Assert.True(LavaGlow.Molten(new Vector3(0.5f, 0.18f, 0.09f)) > LavaGlow.Molten(molten));
    }

    [Fact]
    public void TheGlowNeverLeavesTheDisplayRangeAndDimsWithTheShimmer()
    {
        var hot = new Vector3(1f, 0.7f, 0.3f);
        var shown = LavaGlow.Shown(hot, 1f);
        Assert.InRange(shown.X, 0f, 1f);
        Assert.InRange(shown.Y, 0f, 1f);
        Assert.InRange(shown.Z, 0f, 1f);
        var texel = new Vector3(0.3f, 0.17f, 0.09f);
        Assert.True(LavaGlow.Shown(texel, 0.8f).X < LavaGlow.Shown(texel, 1f).X);
    }

    [Fact]
    public void EveryLavaFrameIsShownAsOrangeMoltenRockNotAYellowSheet()
    {
        // The shader doubles red-dominant texels: a tile painted in bright lava colors clips to yellow in the
        // world. Each frame, as shown, must stay clearly redder than it is green, and must still glow.
        foreach (var stored in LavaFrameMeans())
        {
            var shown = LavaGlow.ShownLinear(stored);
            Assert.True(shown.X > stored.X, "a lava frame does not glow");
            Assert.True(ColorSpace.LinearToSrgb(shown.Y) < 0.75f * ColorSpace.LinearToSrgb(shown.X),
                "a lava frame is shown yellow: paint it darker, the shader brightens it");
        }
    }

    [Fact]
    public void TheLavaLoopNeverFlickersAndClosesOnItsFirstFrame()
    {
        // Slow, thick movement: from one frame to the next (the last runs into the first) the tile's overall
        // color barely moves, however much its veins and plates shift.
        var means = LavaFrameMeans();
        for (var frame = 0; frame < means.Length; frame++)
        {
            var next = means[(frame + 1) % means.Length];
            var step = (next - means[frame]).Length() / means[frame].Length();
            Assert.True(step < 0.05f, $"lava frame {frame} jumps to the next one ({step:P1} of its brightness)");
        }
    }

    [Fact]
    public void TheMapPaintsLavaAsItGlowsAndWaterAsItsTile()
    {
        var lava = ContentRegistry.RequireBlock("lava");
        var water = ContentRegistry.RequireBlock("water");
        var stored = LavaFrameMeans()[0];
        var shown = LavaGlow.ShownLinear(stored);
        var mapped = MapColors.ColorOf(lava.Id);
        Assert.Equal(shown.X, mapped.X, 4);
        Assert.Equal(shown.Y, mapped.Y, 4);
        Assert.Equal(shown.Z, mapped.Z, 4);
        Assert.True(mapped.X > stored.X);
        Assert.Equal(TextureAtlas.TileMeanLinear[water.Top], MapColors.ColorOf(water.Id));
    }

    private static Vector3[] LavaFrameMeans()
    {
        var sheet = TextureSheetRegistry.TryGet("lava");
        Assert.NotNull(sheet);
        var first = TextureAtlas.TileOf("lava");
        // A frame is a pattern of several blocks, one layer each: its color is the mean over them
        var means = new Vector3[sheet.Frames];
        for (var frame = 0; frame < means.Length; frame++)
        {
            for (var layer = 0; layer < sheet.LayersPerFrame; layer++)
                means[frame] += TextureAtlas.TileMeanLinear[first + frame * sheet.LayersPerFrame + layer];
            means[frame] /= sheet.LayersPerFrame;
        }
        return means;
    }
}
