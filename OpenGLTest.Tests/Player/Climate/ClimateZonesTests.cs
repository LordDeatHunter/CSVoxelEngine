using System;
using VoxelEngine.Player.Climate;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>
/// Where the climate reaches (<see cref="ClimateZones"/>): hell and the volcano are hot at any depth; the charred land is
/// the scorch, the frozen wasteland the frozen cold and the taiga the taiga's, in their caves as on the ground; a snowy
/// peak is cold only near its top; the sky layer and every other biome are mild.
/// </summary>
public sealed class ClimateZonesTests
{
    private const int Surface = 80;

    [Fact]
    public void HellIsAlwaysHotWhateverIsAbove()
    {
        foreach (var biome in Enum.GetValues<Biome>())
            Assert.Equal((HeatLevel.Deep, ColdLevel.None),
                ClimateZones.At(WorldGenerationConfig.BarrierTopY - 40, biome, Surface, volcano: false, snowyPeak: true));
    }

    [Fact]
    public void TheVolcanoIsHotAtAnyDepth()
    {
        foreach (var depth in new[] { 0, ClimateConfig.ShelterDepthBlocks * 3 })
            Assert.Equal(HeatLevel.Deep, ClimateZones.At(Surface - depth, Biome.Charred, Surface, volcano: true, snowyPeak: false).Heat);
    }

    [Theory]
    [InlineData(Biome.Charred, HeatLevel.Scorch, ColdLevel.None)]
    [InlineData(Biome.Frozen, HeatLevel.None, ColdLevel.Frozen)]
    [InlineData(Biome.Taiga, HeatLevel.None, ColdLevel.Taiga)]
    [InlineData(Biome.Forest, HeatLevel.None, ColdLevel.None)]
    [InlineData(Biome.Desert, HeatLevel.None, ColdLevel.None)]
    public void TheSurfaceTakesItsBiomesClimate(Biome biome, HeatLevel heat, ColdLevel cold)
    {
        Assert.Equal((heat, cold), ClimateZones.At(Surface + 2, biome, Surface, volcano: false, snowyPeak: false));
        // And so do its caves, right down to the barrier over hell
        Assert.Equal((heat, cold), ClimateZones.At(Surface - ClimateConfig.ShelterDepthBlocks - 1, biome, Surface, false, false));
        Assert.Equal((heat, cold), ClimateZones.At(WorldGenerationConfig.BarrierTopY + 1, biome, Surface, false, false));
    }

    [Theory]
    [InlineData(Biome.Charred)]
    [InlineData(Biome.Frozen)]
    [InlineData(Biome.Taiga)]
    public void TheSkyIsSheltered(Biome biome) =>
        Assert.Equal((HeatLevel.None, ColdLevel.None),
            ClimateZones.At(SkyIslandConfig.CloudSeaBottomY + 10, biome, Surface, false, snowyPeak: true));

    [Fact]
    public void ASnowyPeaksColdStaysOutOfTheCavesDeepUnderIt() =>
        Assert.Equal((HeatLevel.None, ColdLevel.None),
            ClimateZones.At(Surface - ClimateConfig.ShelterDepthBlocks - 1, Biome.Forest, Surface, false, snowyPeak: true));

    [Fact]
    public void ASnowyPeakIsColdLikeTheTaigaButNeverHotLand()
    {
        Assert.Equal(ColdLevel.Taiga, ClimateZones.At(Surface + 2, Biome.Forest, Surface, false, snowyPeak: true).Cold);
        Assert.Equal(ColdLevel.Frozen, ClimateZones.At(Surface + 2, Biome.Frozen, Surface, false, snowyPeak: true).Cold);
        Assert.Equal((HeatLevel.Scorch, ColdLevel.None), ClimateZones.At(Surface + 2, Biome.Charred, Surface, false, snowyPeak: true));
    }
}
