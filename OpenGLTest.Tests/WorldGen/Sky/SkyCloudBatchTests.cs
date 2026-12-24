using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// The chunky cloud batches between the sky islands (<see cref="SkyCloudBatches"/>): the stamp equals the point query
/// across chunk seams, every batch is one bounded body inside its cell and slot with a flat underside, none buries an
/// island's top, a collar keeps its island's top open, and a Legacy world has none.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyCloudBatchTests
{
    public SkyCloudBatchTests() => TestContent.EnsureLoaded();

    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7];

    private const int Cells = 10;

    private static void ForEachSeed(Action body)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                body();
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    // Every batch of the cells within Cells of the origin, with its cell and slot
    private static List<(int X, int Z, int Slot, LobedCumulus Batch)> Batches()
    {
        var found = new List<(int, int, int, LobedCumulus)>();
        for (var x = -Cells; x <= Cells; x++)
        for (var z = -Cells; z <= Cells; z++)
        for (var slot = 0; slot < SkyCloudBatches.Slots; slot++)
            if (SkyCloudBatches.BatchAt(x, z, slot) is { } batch)
                found.Add((x, z, slot, batch));
        return found;
    }

    private static bool IsCollar(LobedCumulus batch) => batch.CapY != int.MaxValue;

    [Fact]
    public void TheSkyHoldsFreeBatchesAndCollarsWithClearSkyBetween()
    {
        ForEachSeed(() =>
        {
            var batches = Batches();
            Assert.Contains(batches, b => !IsCollar(b.Batch));
            Assert.Contains(batches, b => IsCollar(b.Batch));
            // Not a layer: most of a slot's cells hold no batch
            var slots = (2 * Cells + 1) * (2 * Cells + 1) * SkyCloudBatches.Slots;
            Assert.True(batches.Count < slots / 2, $"{batches.Count} batches in {slots} cell slots");
        });
    }

    [Fact]
    public void EveryBatchIsOneBoundedBodyInsideItsCellAndSlotWithAFlatUnderside()
    {
        ForEachSeed(() =>
        {
            foreach (var (cx, cz, slot, batch) in Batches())
            {
                var (minX, minY, minZ, maxX, maxY, maxZ) = batch.Bounds;
                Assert.Equal(cx, SkyCloudBatches.CellOf(minX));
                Assert.Equal(cx, SkyCloudBatches.CellOf(maxX));
                Assert.Equal(cz, SkyCloudBatches.CellOf(minZ));
                Assert.Equal(cz, SkyCloudBatches.CellOf(maxZ));
                Assert.Equal(slot, SkyCloudBatches.SlotOf(minY));
                Assert.Equal(slot, SkyCloudBatches.SlotOf(maxY));
                if (!IsCollar(batch))
                    Assert.InRange(maxX - minX - 3, 2 * (int)SkyIslandConfig.CloudBatchMinRadius - 1, 2 * (int)SkyIslandConfig.CloudBatchMaxRadius + 1);

                var cells = new HashSet<(int, int, int)>();
                var underside = 0;
                for (var x = minX; x <= maxX; x++)
                for (var z = minZ; z <= maxZ; z++)
                for (var y = minY; y <= maxY; y++)
                {
                    if (!batch.Contains(x, y, z)) continue;
                    cells.Add((x, y, z));
                    if (y == batch.BaseY) underside++;
                }
                Assert.NotEmpty(cells);
                // The flat underside: the bottom row is the cloud's widest footprint's floor, not a point
                Assert.True(underside >= 9, $"underside of {underside} cells");
                Assert.Equal(cells.Count, Reached(cells));
            }
        });
    }

    // How many of the cells one face-connected flood from the first reaches
    private static int Reached(HashSet<(int X, int Y, int Z)> cells)
    {
        var seen = new HashSet<(int, int, int)>();
        var stack = new Stack<(int X, int Y, int Z)>();
        stack.Push(cells.First());
        while (stack.Count > 0)
        {
            var c = stack.Pop();
            if (!cells.Contains(c) || !seen.Add(c)) continue;
            stack.Push((c.X + 1, c.Y, c.Z));
            stack.Push((c.X - 1, c.Y, c.Z));
            stack.Push((c.X, c.Y + 1, c.Z));
            stack.Push((c.X, c.Y - 1, c.Z));
            stack.Push((c.X, c.Y, c.Z + 1));
            stack.Push((c.X, c.Y, c.Z - 1));
        }
        return seen.Count;
    }

    [Fact]
    public void NoCloudCoversAnIslandsTopAndAFreeBatchKeepsItsGapFromEveryIsland()
    {
        ForEachSeed(() =>
        {
            var islands = new List<SkyIsland>();
            foreach (var (_, _, _, batch) in Batches())
            {
                var (minX, minY, minZ, maxX, maxY, maxZ) = batch.Bounds;
                for (var x = minX; x <= maxX; x++)
                for (var z = minZ; z <= maxZ; z++)
                {
                    islands.Clear();
                    SkyIslands.CollectIslands(x, z, x, z, islands);
                    foreach (var island in islands)
                    {
                        if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top)) continue;
                        for (var y = minY; y <= maxY; y++)
                        {
                            if (!batch.Contains(x, y, z)) continue;
                            // Over an island's top lie its plants, trees and structures: never cloud
                            Assert.False(y > top && y <= top + SkyIslandConfig.IslandFloraHeadroom,
                                $"cloud at {x},{y},{z} over an island top at {top}");
                            if (!IsCollar(batch))
                                Assert.False(y >= bottom - SkyIslandConfig.CloudBatchGap && y <= top + SkyIslandConfig.CloudBatchGap,
                                    $"free cloud at {x},{y},{z} beside island cells {bottom}..{top}");
                        }
                    }
                }
            }
        });
    }

    [Fact]
    public void ACollarWrapsItsIslandsLowerHalfAndLeavesItsTopOpen()
    {
        ForEachSeed(() =>
        {
            var collars = Batches().Where(b => IsCollar(b.Batch)).Select(b => b.Batch).ToList();
            Assert.NotEmpty(collars);
            foreach (var collar in collars)
            {
                var x0 = (int)MathF.Floor(collar.CenterX);
                var z0 = (int)MathF.Floor(collar.CenterZ);
                var held = new List<SkyIsland>();
                SkyIslands.CollectIslands(x0, z0, x0, z0, held);
                var island = Assert.Single(held, i => i.CenterX == collar.CenterX && i.CenterZ == collar.CenterZ);
                Assert.False(island.IsLandmass);

                // The island's every column keeps open sky over its top, and some of the collar touches its sides
                var touches = false;
                var (minX, minY, minZ, maxX, maxY, maxZ) = collar.Bounds;
                for (var x = minX; x <= maxX; x++)
                for (var z = minZ; z <= maxZ; z++)
                {
                    if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top)) continue;
                    Assert.False(SkyCloudBatches.IsCloud(x, top + 1, z), $"cloud on the nested island's top at {x},{z}");
                    for (var y = Math.Max(minY, bottom); y <= Math.Min(maxY, top); y++)
                        touches |= collar.Contains(x + 1, y, z) || collar.Contains(x - 1, y, z)
                                   || collar.Contains(x, y, z + 1) || collar.Contains(x, y, z - 1);
                }
                Assert.True(touches, "a collar wraps its island");
            }
        });
    }

    [Fact]
    public void TheStampWritesExactlyThePointQueryIntoAirAcrossChunkSeams()
    {
        ForEachSeed(() =>
        {
            foreach (var (_, _, _, batch) in Batches().Take(6))
            {
                var (minX, minY, minZ, _, _, _) = batch.Bounds;
                // The chunks round the batch's low corner, so their seams cut through it
                for (var cx = Floor(minX) - 1; cx <= Floor(minX) + 2; cx++)
                for (var cy = Floor(minY); cy <= Floor(minY) + 1; cy++)
                for (var cz = Floor(minZ) - 1; cz <= Floor(minZ) + 2; cz++)
                {
                    var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                    SkyCloudBatches.Stamp(blocks, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);
                    for (var x = 0; x < Chunk.Size; x++)
                    for (var y = 0; y < Chunk.Size; y++)
                    for (var z = 0; z < Chunk.Size; z++)
                        Assert.Equal(SkyCloudBatches.IsCloud(cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z),
                            blocks[Chunk.Idx(x, y, z)] == CloudPatchGenerator.CloudBlock);
                }
            }
        });
    }

    private static int Floor(int v) => (int)MathF.Floor(v / (float)Chunk.Size);

    [Fact]
    public void ALegacyWorldHasNoBatches()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            for (var slot = 0; slot < SkyCloudBatches.Slots; slot++)
                Assert.Null(SkyCloudBatches.BatchAt(0, 0, slot));
            var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
            SkyCloudBatches.Stamp(blocks, 0, SkyIslandConfig.CloudBatchBottomY, 0);
            Assert.All(blocks, b => Assert.Equal(BlockType.Air, b));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
