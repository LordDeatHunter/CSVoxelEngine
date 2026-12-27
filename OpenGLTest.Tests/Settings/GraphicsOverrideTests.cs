using System.Collections.Generic;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Settings;

/// <summary>
/// The VOXEL_GRAPHICS override: tokens apply left to right (a preset, then single options on top of it), the
/// recommended token stands for the hardware's preset, and a token it does not understand is reported and leaves
/// the options as they were.
/// </summary>
public sealed class GraphicsOverrideTests
{
    [Fact]
    public void LaterTokensOverrideEarlierOnes()
    {
        var rejected = new List<string>();
        var high = GraphicsPresets.Of(GraphicsPreset.High);

        var result = GraphicsOverride.Apply(GraphicsPresets.Of(GraphicsPreset.Low), "high, Shadows=off ,cloudopacity=0.25,florapush=2",
            GraphicsPreset.Low, rejected);

        Assert.Empty(rejected);
        Assert.Equal(high with { Shadows = false, CloudOpacity = 0.25f, FloraPush = FloraPushLevels.AllPlayers }, result);
    }

    [Fact]
    public void OptionAfterPresetWinsButPresetAfterOptionResetsIt()
    {
        var rejected = new List<string>();
        var low = GraphicsPresets.Of(GraphicsPreset.Low);

        var optionLast = GraphicsOverride.Apply(low, "ultra,waterreflections=0", GraphicsPreset.Low, rejected);
        var presetLast = GraphicsOverride.Apply(low, "waterreflections=0,ultra", GraphicsPreset.Low, rejected);

        Assert.False(optionLast.WaterReflections);
        Assert.Equal(GraphicsPresets.Of(GraphicsPreset.Ultra), presetLast);
    }

    [Fact]
    public void RecommendedIsTheHardwaresPreset()
    {
        var rejected = new List<string>();

        var result = GraphicsOverride.Apply(GraphicsPresets.Of(GraphicsPreset.Ultra), "recommended", GraphicsPreset.Medium, rejected);

        Assert.Empty(rejected);
        Assert.Equal(GraphicsPresets.Of(GraphicsPreset.Medium), result);
    }

    [Theory]
    [InlineData("leaves=fast", LeafStyle.Fast)]
    [InlineData("leaves=Balanced", LeafStyle.Balanced)]
    [InlineData("leaves=fancy", LeafStyle.Fancy)]
    [InlineData("fancyleaves=on", LeafStyle.Fancy)]
    [InlineData("fancyleaves=off", LeafStyle.Fast)]
    public void LeavesAreNamedOrSwitched(string token, int style)
    {
        var rejected = new List<string>();
        var start = GraphicsPresets.Of(GraphicsPreset.High) with { Leaves = style == LeafStyle.Fast ? LeafStyle.Fancy : LeafStyle.Fast };

        var result = GraphicsOverride.Apply(start, token, GraphicsPreset.High, rejected);

        Assert.Empty(rejected);
        Assert.Equal(start with { Leaves = style }, result);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("shadows=maybe")]
    [InlineData("bloom=lots")]
    [InlineData("reflectionindex=1.5")]
    [InlineData("shadowquality=off")]
    [InlineData("florapush=1.5")]
    [InlineData("noSuchOption=1")]
    [InlineData("99")]
    [InlineData("leaves=bushy")]
    public void UnderstoodTokensApplyAndOthersAreRejectedWithoutEffect(string bad)
    {
        var rejected = new List<string>();
        var start = GraphicsPresets.Of(GraphicsPreset.High);

        var result = GraphicsOverride.Apply(start, $"{bad},godrays=off", GraphicsPreset.High, rejected);

        Assert.Equal([bad], rejected);
        Assert.Equal(start with { Godrays = false }, result);
    }
}
