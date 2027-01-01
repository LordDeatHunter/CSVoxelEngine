using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;
using Stage = VoxelEngine.WorldGen.WorldgenStageTimer.Stage;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// The vein ores' shared host scan (<see cref="OreVeins"/>, <see cref="OreHostScan"/>, PERF G14): in real chunks of
/// several seeds, what the pass writes is byte for byte what each deposit's own self-scanning <c>Stamp</c> writes in
/// the same order over the same blocks, so sharing the scan (and rescanning only the cells a deposit wrote in) can
/// never drop or add an ore cell. In the "Worldgen seed" collection because it reseeds.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OreVeinsTests
{
    public OreVeinsTests() => TestContent.EnsureLoaded();

    [Fact]
    public void SharedScanStampsExactlyWhatEachDepositsOwnScanStamps()
    {
        ushort[]? before = null;
        ushort[]? after = null;
        var timer = new WorldgenStageTimer
        {
            AfterMark = s =>
            {
                if (s == Stage.SeaCliffs) before = (ushort[])ChunkBlocks.DenseScratch.Clone();
                else if (s == Stage.BiomeOres) after = (ushort[])ChunkBlocks.DenseScratch.Clone();
            },
        };

        var changed = 0;
        try
        {
            foreach (var seed in new[] { WorldSeed.Default, WorldSeed.Default + 7, WorldSeed.Default + 1234 })
            {
                WorldSeed.Apply(seed);
                foreach (var (cx, cz) in new[] { (-3, 2), (5, -4), (-9, -11), (14, 8) })
                {
                    var column = ColumnCache.Get(cx, cz);
                    var top = column.MaxHeight >> Chunk.SizeShift;
                    for (var cy = WorldGenerationConfig.GoldMinY >> Chunk.SizeShift; cy <= top; cy++)
                    {
                        before = after = null;
                        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                        ChunkTerrainFill.GenerateBlockData(chunk, timer);
                        if (before is null) continue;   // wholly in hell or above the terrain: no ore pass

                        Assert.NotNull(after);
                        var expected = (ushort[])before.Clone();
                        StampEachAlone(expected, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size, column);
                        Assert.True(expected.AsSpan().SequenceEqual(after),
                            $"seed {seed} chunk ({cx}, {cy}, {cz}): the shared scan's ores differ from the deposits' own");
                        if (!before.AsSpan().SequenceEqual(after)) changed++;
                    }
                }
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }

        Assert.True(changed > 10, $"only {changed} chunks received ore, so the rule proves little");
    }

    /// <summary>The ore pass as it was before the shared scan: every deposit's own <c>Stamp</c>, in order.</summary>
    private static void StampEachAlone(ushort[] blocks, int x0, int y0, int z0, ColumnData column)
    {
        var map = new CaveBiomeMap();
        var caves = WorldGenerationConfig.CaveBiomesEnabled && CaveBiomes.Fill(map, column, x0, y0, z0) ? map : null;
        if (WorldGenerationConfig.MalachiteEnabled) MalachiteGenerator.Stamp(blocks, x0, y0, z0, caves);
        if (WorldGenerationConfig.CoalEnabled) CoalGenerator.Stamp(blocks, x0, y0, z0, caves);
        if (WorldGenerationConfig.HematiteEnabled && y0 <= WorldGenerationConfig.HematiteMaxY)
            HematiteGenerator.Stamp(blocks, x0, y0, z0, caves);
        if (WorldGenerationConfig.TinEnabled && y0 <= WorldGenerationConfig.TinMaxY) TinGenerator.Stamp(blocks, x0, y0, z0, caves);
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return;

        foreach (var ore in LayeredOres.All)
            if (ore.Overlaps(y0))
                ore.Stamp(blocks, x0, y0, z0, caves);
        foreach (var ore in BiomeOres.All)
            if (ore.Overlaps(y0))
                ore.Stamp(blocks, x0, y0, z0, column.Biomes);
    }
}
