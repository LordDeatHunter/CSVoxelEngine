using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The sky's wild harvest: millet and tea stand on the islands' plain tops, millet only where the sky is meadow,
/// lantern pods hang from the islands' undersides, and a Legacy world has none of it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyHarvestTests : IDisposable
{
    public SkyHarvestTests() => TestContent.EnsureLoaded();

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    // What each island column near the origin holds of the harvest, and where
    private static IEnumerable<(ushort Id, int X, int Y, int Z)> Harvest()
    {
        const int reach = 320;
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(-reach, -reach, reach, reach, islands);
        Assert.NotEmpty(islands);
        foreach (var island in islands)
        {
            var r = (int)MathF.Ceiling(island.Radius);
            for (var x = (int)island.CenterX - r; x <= (int)island.CenterX + r; x++)
            for (var z = (int)island.CenterZ - r; z <= (int)island.CenterZ + r; z++)
            {
                if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top)) continue;
                foreach (var y in new[] { top + 1, bottom - 1 })
                    if (SkyIslandGenerator.BlockAt(x, y, z) is var id
                        && (id == SkyHarvest.WildMillet || id == SkyHarvest.TeaBush || id == SkyHarvest.LanternPod))
                        yield return (id, x, y, z);
            }
        }
    }

    [Fact]
    public void TheHarvestGrowsWildOnTheIslandsHeldByThem()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var seen = new HashSet<ushort>();
        foreach (var (id, x, y, z) in Harvest())
        {
            seen.Add(id);
            var holds = SkyIslandGenerator.BlockAt(x, id == SkyHarvest.LanternPod ? y + 1 : y - 1, z);
            Assert.True(BlockType.IsSolid(holds), $"{BlockType.ById[id]!.Name} at ({x}, {y}, {z}) hangs on nothing");
        }
        Assert.Equal(3, seen.Count);
    }

    [Fact]
    public void ALegacyWorldHasNoneOfIt()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        Assert.Empty(Harvest());
    }

    [Fact]
    public void WorldgenPlacesPodsAndBushesReadyToPick()
    {
        foreach (var id in new[] { SkyHarvest.TeaBush, SkyHarvest.LanternPod })
            Assert.True(BlockType.ById[id]!.Harvest!.IsRipe(0));
    }
}
