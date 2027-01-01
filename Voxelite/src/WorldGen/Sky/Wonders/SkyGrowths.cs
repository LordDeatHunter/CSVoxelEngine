using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Sky.Caves;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The <see cref="SkyGrowth"/> of every strange island and of the caves in a large one, built whole on first use from its
/// finished land, cached, and stamped part by part by each chunk it crosses, so it is the same whichever chunk asks. It is built after the bodies and may read
/// those of other islands; no body ever reads a growth. A pure function of the island. Dynamic worlds only.
/// </summary>
internal static class SkyGrowths
{
    private static readonly GenerationalCache<SkyIslandPlan, SkyGrowth> Cache =
        new(SkyWonderConfig.GrowthCacheCapacity, SkyWonderConfig.GrowthCacheGenerations);

    private static readonly Func<SkyIslandPlan, SkyGrowth> BuildFor = static plan => plan.Body.Caves is { } caves
        ? OfFeature(plan).With(SkyCaveGarden.Grow(plan, caves))
        : OfFeature(plan);

    private static SkyGrowth OfFeature(SkyIslandPlan plan) => plan.Body.Feature switch
    {
        SkyIslandFeature.Hollow => HollowGarden.Grow(plan),
        SkyIslandFeature.Grove => HangingGrove.Grow(plan),
        SkyIslandFeature.Falls => SkyFall.Grow(plan),
        SkyIslandFeature.Platform or SkyIslandFeature.Terrace => HangingPlatforms.Grow(plan),
        _ => SkyGrowth.None,
    };

    /// <summary>Drops every cached growth (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>What <paramref name="island"/> carries beside its land: nothing on most.</summary>
    internal static SkyGrowth Of(in SkyIsland island) => island.Plan is { } plan ? Of(plan) : SkyGrowth.None;

    /// <inheritdoc cref="Of(in SkyIsland)" />
    internal static SkyGrowth Of(SkyIslandPlan plan) =>
        plan.Rolled is SkyIslandFeature.Hollow or SkyIslandFeature.Grove or SkyIslandFeature.Falls || SkyIslandFeatures.HangsDecks(plan.Rolled)
            || SkyCaveCarver.Rolls(plan)
            ? Cache.GetOrAdd(plan, BuildFor)
            : SkyGrowth.None;

    /// <summary>What <paramref name="plan"/> carries if it is built already, else nothing: for a question about the loaded
    /// world, which must not build an island.</summary>
    internal static SkyGrowth Built(SkyIslandPlan plan) => Cache.TryPeek(plan, out var growth) ? growth! : SkyGrowth.None;

    /// <summary>The cell the growths write at (x, y, z), or air: what <see cref="Stamp"/> puts there where no land is.</summary>
    internal static ushort BlockAt(int x, int y, int z, out byte state)
    {
        state = 0;
        if (!SkyBiomes.OnSkyGround) return BlockType.Air;
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, y, y);
        for (var k = 0; k < count; k++)
            foreach (ref readonly var cell in Of(islands[k]).InChunkOf(x, y, z))
            {
                if (cell.X != x || cell.Y != y || cell.Z != z) continue;
                state = cell.State;
                return cell.Block;
            }

        return BlockType.Air;
    }

    /// <summary>Writes the part of every growth inside the chunk whose minimum corner is (worldX0, worldY0, worldZ0) over
    /// anything that is not solid. Runs right after <see cref="SkyIslandGenerator.Stamp"/>.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (!SkyBiomes.OnSkyGround || !WriteBand().Reaches(worldY0)) return;
        const int last = Chunk.Size - 1;
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(worldX0, worldZ0, worldX0 + last, worldZ0 + last, islands, worldY0, worldY0 + last);
        // The first island in the collected order keeps a cell, as with the land
        for (var k = count - 1; k >= 0; k--)
            foreach (ref readonly var cell in Of(islands[k]).InChunkOf(worldX0, worldY0, worldZ0))
            {
                var i = Chunk.Idx(cell.X - worldX0, cell.Y - worldY0, cell.Z - worldZ0);
                if (BlockType.IsSolid(blocks[i])) continue;
                StructureStamper.WriteCell(blocks, ref state, i, cell.Block, cell.State);
            }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the island band.</summary>
    internal static StampBand WriteBand() => SkyIslandGenerator.WriteBand();
}
