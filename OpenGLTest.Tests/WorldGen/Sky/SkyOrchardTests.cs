using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// The floating orchards and the lake islands (<see cref="SkyOrchards"/>, <see cref="SkyBiomes.PaletteOfColumn"/>): an
/// orchard is a big enough ordinary meadow island, wearing the apple trees; its pool is level and walled on every side by
/// a curb at least as high; and a lake island is always a meadow, whatever the climate, and always a big island.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyOrchardTests
{
    public SkyOrchardTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static List<SkyIsland> Islands(Func<SkyIsland, bool> keep, int want)
    {
        var found = new List<SkyIsland>();
        for (var ring = 0; ring < 200 && found.Count < want; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) == ring && found.Count < want && LegacySkyIslands.TryGetIsland(gx, gz, out var island)
                && keep(island))
                found.Add(island);
        Assert.True(found.Count > 0, "no island found");
        return found;
    }

    [Fact]
    public void AnOrchardIsABigOrdinaryMeadowIslandOfAppleTrees()
    {
        foreach (var island in Islands(i => SkyOrchards.IsOrchard(i), 4))
        {
            Assert.Equal(SkyBiome.Meadow, SkyBiomes.OfIsland(island));
            Assert.False(island.IsLandmass);
            Assert.True(island.Radius >= SkyIslandConfig.OrchardMinRadius);
            Assert.Equal("apple_tree", SkyBiomes.PaletteOfColumn(island, island.CenterX, island.CenterZ).Tree!.Name);
        }
    }

    [Fact]
    public void AnOrchardsPoolIsLevelAndWalledByACurbAtLeastAsHigh()
    {
        foreach (var island in Islands(i => SkyOrchards.IsOrchard(i), 4))
        {
            var cx = (int)MathF.Floor(island.CenterX);
            var cz = (int)MathF.Floor(island.CenterZ);
            const int half = SkyIslandConfig.OrchardPoolHalf;
            int? level = null;
            for (var x = cx - half - 1; x <= cx + half + 1; x++)
            for (var z = cz - half - 1; z <= cz + half + 1; z++)
            {
                Assert.True(SkyIslandShapes.TryGetColumn(island, x, z, out _, out var top, out var water));
                if (SkyOrchards.IsPool(island, x, z))
                {
                    Assert.True(water > top, $"no water at ({x}, {z})");
                    level ??= water;
                    Assert.Equal(level, water);
                }
            }
            for (var x = cx - half - 1; x <= cx + half + 1; x++)
            for (var z = cz - half - 1; z <= cz + half + 1; z++)
            {
                if (SkyOrchards.IsPool(island, x, z)) continue;
                SkyIslandShapes.TryGetColumn(island, x, z, out _, out var top, out _);
                Assert.True(top >= level, $"the curb at ({x}, {z}) stands under the pool");
            }
        }
    }

    [Fact]
    public void ALakeIslandIsAlwaysABigMeadow()
    {
        foreach (var island in Islands(i => i.Shape == SkyIslandShape.Lake, 6))
        {
            Assert.True(island.Radius >= SkyIslandConfig.LakeMinRadius);
            var palette = SkyBiomes.PaletteOfColumn(island, island.CenterX, island.CenterZ);
            Assert.Equal(SkyBiomes.Palette(SkyBiome.Meadow).Top, palette.Top);
            Assert.Same(SkyBiomes.Palette(SkyBiome.Meadow).Tree, palette.Tree);
        }
    }
}
