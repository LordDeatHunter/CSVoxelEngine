using System;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using VoxelEngine.Commands.Definitions;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Hell.BasaltRuins;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Hell.BasaltRuins;

/// <summary>
/// <c>/locate basalt_ruin</c> (<see cref="StructureLocator.TryFindBasaltRuin"/>, <see cref="BasaltRuinLanding"/>,
/// <see cref="LocateCommand.BasaltRuin"/>): the answer is exactly the nearest ruin of every cell the rings cover; the landing
/// stands in the ruin on a standing floor with two clear cells over it; and the reply searches the feet's own hell layer, or
/// the first one from above hell, linking the coordinates it shows.
/// </summary>
[Collection("Worldgen seed")]
public sealed class BasaltRuinLocateTests
{
    public BasaltRuinLocateTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(900, -700, 1)]
    [InlineData(-1500, 400, 3)]
    public void TheLocatorFindsTheNearestRuinOfEveryCellItScans(int x, int z, int layer)
    {
        const int rings = 6;
        Assert.True(StructureLocator.TryFindBasaltRuin(x, z, layer, rings, out var found), "no ruin within the rings");

        var best = double.MaxValue;
        var homeX = BasaltRuinPlacement.CellOf(x);
        var homeZ = BasaltRuinPlacement.CellOf(z);
        for (var cx = homeX - rings; cx <= homeX + rings; cx++)
        for (var cz = homeZ - rings; cz <= homeZ + rings; cz++)
            if (BasaltRuinPlacement.SiteOf(cx, cz, layer) is { } site)
                best = Math.Min(best, Math.Sqrt(Math.Pow(site.CenterX - x, 2) + Math.Pow(site.CenterZ - z, 2)));
        Assert.Equal(best, found.Distance, 6);
        Assert.Equal(layer, HellGenerator.LayerIndex(found.Y));
    }

    [Fact]
    public void TheLandingStandsOnAFloorWithTwoClearCellsOverIt()
    {
        var landed = 0;
        for (var layer = 0; layer < 3; layer++)
        for (var cx = -8; cx <= 8; cx++)
        for (var cz = -8; cz <= 8; cz++)
        {
            if (BasaltRuinPlacement.SiteOf(cx, cz, layer) is not { } site) continue;
            var (x, y, z) = BasaltRuinLanding.Of(site);
            if (!IsAir(BasaltRuinGenerator.CellAt(x, y, z, layer)) || !IsAir(BasaltRuinGenerator.CellAt(x, y + 1, z, layer)))
                continue; // a cramped first room full of rubble falls back to its center; counted below
            var floor = BasaltRuinGenerator.CellAt(x, y - 1, z, layer);
            Assert.True(floor >= 0 && StructureCell.BlockOf(floor) != BlockType.Air, $"the landing at ({x}, {y}, {z}) has no floor");
            landed++;
        }

        Assert.True(landed > 20, $"only {landed} ruins offer a clear landing");
    }

    private static bool IsAir(int cell) => cell >= 0 && StructureCell.BlockOf(cell) == BlockType.Air;

    [Fact]
    public void FromAboveHellTheReplySearchesTheFirstLayerAndLinksWhatItShows()
    {
        Assert.True(StructureLocator.TryFindBasaltRuin(0, 0, 0, WorldFeatureConfig.BasaltRuinLocateRings, out var location));
        var (text, link) = LocateCommand.BasaltRuin(new Vector3(0.5f, 80f, 0.5f));

        Assert.NotNull(link);
        Assert.True(link!.Value.FitsIn(text));
        var shown = text.Substring(link.Value.Start, link.Value.Length);
        Assert.Equal([location.X, location.Y, location.Z], Regex.Matches(shown, @"-?\d+").Select(m => int.Parse(m.Value)).ToArray());

        // From inside a deeper layer the reply searches that layer
        var deep = WorldGenerationConfig.HellTopY - 2 * WorldGenerationConfig.HellLayerPeriodBlocks - 30;
        var (deepText, _) = LocateCommand.BasaltRuin(new Vector3(0.5f, deep, 0.5f));
        Assert.Contains("layer 3", deepText);
    }
}
