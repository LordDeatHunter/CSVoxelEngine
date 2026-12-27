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
/// across chunk seams, every batch is one bounded body inside its cell and slot, rounded below, none buries an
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
    private static List<(int X, int Z, int Slot, PuffCloud Batch)> Batches()
    {
        var found = new List<(int, int, int, PuffCloud)>();
        for (var x = -Cells; x <= Cells; x++)
        for (var z = -Cells; z <= Cells; z++)
        for (var slot = 0; slot < SkyCloudBatches.Slots; slot++)
            if (SkyCloudBatches.BatchAt(x, z, slot) is { } batch)
                found.Add((x, z, slot, batch));
        return found;
    }

    private static bool IsCollar(PuffCloud batch) => batch.Form == CloudForm.Collar;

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
    public void EveryBatchIsOneBoundedBodyInsideItsCellAndSlotRoundedBelow()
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
                var cells = new HashSet<(int, int, int)>();
                var rows = new int[maxY - minY + 1];
                for (var x = minX - 1; x <= maxX + 1; x++)
                for (var z = minZ - 1; z <= maxZ + 1; z++)
                for (var y = minY - 1; y <= maxY + 1; y++)
                {
                    if (!batch.Contains(x, y, z)) continue;
                    Assert.True(x >= minX && x <= maxX && y >= minY && y <= maxY && z >= minZ && z <= maxZ, $"cloud outside its bounds at {x},{y},{z}");
                    cells.Add((x, y, z));
                    rows[y - minY]++;
                }
                Assert.NotEmpty(cells);
                Assert.Equal(cells.Count, Reached(cells));
                // Rounded below: the lowest row is a small part of the widest one
                var lowest = rows.First(n => n > 0);
                Assert.True(lowest <= 0.6f * rows.Max(), $"{batch.Form} with {lowest} cells at the bottom and {rows.Max()} at its widest");
            }
        });
    }

    [Fact]
    public void AMinorityOfTheFreeCloudsAreWormsAndEachIsLongThinAndItsOwn()
    {
        ForEachSeed(() =>
        {
            var free = Batches().Where(b => !IsCollar(b.Batch)).Select(b => b.Batch).ToList();
            var worms = free.Where(b => b.Form == CloudForm.Worm).ToList();
            Assert.NotEmpty(worms);
            Assert.True(worms.Count < free.Count / 2, $"{worms.Count} worms of {free.Count} free clouds");
            foreach (var worm in worms)
            {
                var length = 0f;
                for (var i = 1; i < worm.Puffs.Length; i++)
                {
                    CloudPuff a = worm.Puffs[i - 1], b = worm.Puffs[i];
                    length += MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
                }

                var thickest = worm.Puffs.ToArray().Max(p => 2f * p.Half);
                Assert.True(length > 2f * thickest, $"a worm {length} long and {thickest} thick");
            }

            // No two alike: the same steps from puff to puff in no two of them
            Assert.Equal(worms.Count, worms.Select(w => (w.Puffs[1].X - w.Puffs[0].X, w.Puffs[1].Y - w.Puffs[0].Y, w.Puffs.Length)).Distinct().Count());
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
                var x0 = (int)MathF.Floor(collar.Puffs[0].X);
                var z0 = (int)MathF.Floor(collar.Puffs[0].Z);
                var held = new List<SkyIsland>();
                SkyIslands.CollectIslands(x0, z0, x0, z0, held);
                var island = Assert.Single(held, i => i.CenterX == collar.Puffs[0].X && i.CenterZ == collar.Puffs[0].Z);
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
