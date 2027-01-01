using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Chambers;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Chambers;

/// <summary>The rules the chamber caves keep with everything round them, over several seeds and every depth band.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ChamberNeighborTests
{
    private static readonly int[] Seeds = [1337, 424242];
    private static readonly (int Top, int Bottom)[] Bands = [(0, -150), (-150, -300), (-300, -520)];
    private const int CellReach = 4;

    public ChamberNeighborTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AChunksCarveEqualsThePointQueryAcrossEverySeam()
    {
        ForEachSeed(seed =>
        {
            foreach (var (top, bottom) in Bands)
            {
                var site = Sites(top, bottom).FirstOrDefault();
                if (site is null) continue;
                // The chunks round the main floor center, which a room's walls and a passage's mouth cross
                var cx = (int)MathF.Floor(site.Main.X) >> Chunk.SizeShift;
                var cy = (int)MathF.Floor(site.Main.FloorY) >> Chunk.SizeShift;
                var cz = (int)MathF.Floor(site.Main.Z) >> Chunk.SizeShift;
                for (var dx = -1; dx <= 0; dx++)
                for (var dz = -1; dz <= 0; dz++)
                {
                    var column = ColumnCache.Get(cx + dx, cz + dz);
                    var blocks = new ushort[Chunk.BlockCount];
                    Array.Fill(blocks, ContentRegistry.RequireBlock("stone").Id);
                    var keep = new ulong[Chunk.BlockCount / 64];
                    int x0 = (cx + dx) * Chunk.Size, y0 = cy * Chunk.Size, z0 = (cz + dz) * Chunk.Size;
                    ChamberCaves.Carve(blocks, column, x0, y0, z0, keep);
                    // Every cell on the chunk's faces (the seams) and a lattice through its inside
                    for (var x = 0; x < Chunk.Size; x++)
                    for (var y = 0; y < Chunk.Size; y++)
                    for (var z = 0; z < Chunk.Size; z++)
                    {
                        var face = x == 0 || x == Chunk.Size - 1 || y == 0 || y == Chunk.Size - 1 || z == 0 || z == Chunk.Size - 1;
                        if (!face && (x + y + z) % 5 != 0) continue;
                        var idx = Chunk.Idx(x, y, z);
                        var stamped = ChamberCaves.IsKept(keep, idx) ? ChamberCell.Kept
                            : blocks[idx] == BlockType.Air ? ChamberCell.Open : ChamberCell.Rock;
                        var point = ChamberCaves.CellAt(x0 + x, y0 + y, z0 + z, column, (x << Chunk.SizeShift) | z);
                        Assert.True(stamped == point,
                            $"seed {seed}: the chunk made {stamped} of ({x0 + x}, {y0 + y}, {z0 + z}), the point query {point}");
                    }
                }
            }
        });
    }

    [Fact]
    public void AChunkGeneratesTheSameWhateverOrderItsNeighborsCameIn()
    {
        ForEachSeed(seed =>
        {
            var site = Sites(-150, -520).FirstOrDefault();
            Assert.NotNull(site);
            var cx = (int)MathF.Floor(site.Main.X) >> Chunk.SizeShift;
            var cy = (int)MathF.Floor(site.Main.FloorY) >> Chunk.SizeShift;
            var cz = (int)MathF.Floor(site.Main.Z) >> Chunk.SizeShift;
            var keys = new List<(int, int, int)>();
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
                keys.Add((cx + dx, cy, cz + dz));

            var forward = keys.ToDictionary(k => k, Generate);
            // A fresh cache, and the other order: the middle chunk last
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            keys.Reverse();
            foreach (var key in keys)
                Assert.True(forward[key].SequenceEqual(Generate(key)), $"seed {seed}: chunk {key} changed with the order");
        });
    }

    private static void ForEachSeed(Action<int> check)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                check(seed);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static IEnumerable<ChamberSite> Sites(int top, int bottom) => ChamberRegion.SitesIn(top, bottom, CellReach);

    private static ushort[] Generate((int X, int Y, int Z) key)
    {
        var chunk = new Chunk(null!, new Vector3(key.X, key.Y, key.Z), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        var blocks = new ushort[Chunk.BlockCount];
        for (var i = 0; i < blocks.Length; i++) blocks[i] = chunk.Storage.Get(i);
        return blocks;
    }
}
