using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>A chunk's block storage (<see cref="ChunkBlocks"/>) seen through <see cref="Chunk"/>.</summary>
public sealed class ChunkStorageTests
{
    public ChunkStorageTests() => TestContent.EnsureLoaded();

    private static int CountNonAir(ushort[] cells) => cells.Count(id => id != BlockType.Air);

    private static void AssertMatches(Chunk chunk, ushort[] oracle)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = Chunk.Idx(x, y, z);
            Assert.True(chunk.GetLocalBlock(x, y, z) == oracle[i], $"cell {x},{y},{z} reads {chunk.GetLocalBlock(x, y, z)}, not {oracle[i]}");
        }

        Assert.Equal(oracle, chunk.Storage.ToDense());
        Assert.Equal(CountNonAir(oracle), chunk.SolidCount);
    }

    [Fact]
    public void EditsThroughEveryWriterAgreeWithADenseOracle()
    {
        // Every assigned id plus air, so a big enough registry also drives the storage past the palette
        var ids = Enumerable.Range(0, BlockTables.IdCount)
            .Where(id => id == 0 || BlockType.ById[id] != null)
            .Select(id => (ushort)id)
            .ToArray();
        Assert.True(ids.Length > 2, "the test content holds too few blocks to mix");

        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        var oracle = new ushort[Chunk.BlockCount];
        var random = new Random(1234);
        for (var batch = 0; batch < 8; batch++)
        {
            // Early batches draw from a few ids (in-mode Indexed writes), later ones from all of them
            var pool = Math.Min(ids.Length, 3 + batch * batch * 8);
            for (var n = 0; n < 1500; n++)
            {
                var (x, y, z) = (random.Next(Chunk.Size), random.Next(Chunk.Size), random.Next(Chunk.Size));
                var i = Chunk.Idx(x, y, z);
                var id = ids[random.Next(pool)];
                switch (random.Next(3))
                {
                    case 0:
                        Assert.Equal(oracle[i], chunk.SetBlockRaw(x, y, z, id, 0));
                        oracle[i] = id;
                        break;
                    case 1:
                        var removable = oracle[i] != BlockType.Air && !BlockType.IsUnbreakable(oracle[i]);
                        Assert.Equal(removable ? oracle[i] : BlockType.Air, chunk.ClearBlockAt(new Vector3(x, y, z)));
                        // A cleared cell is air, or the fluid a submerged plant stood in
                        if (removable) oracle[i] = BlockType.ById[oracle[i]]!.SubmergedInId;
                        break;
                    default:
                        Assert.Equal(oracle[i], chunk.CollapseWriteAt(new Vector3(x, y, z), id, 0));
                        oracle[i] = id;
                        break;
                }
            }

            AssertMatches(chunk, oracle);
        }
    }
}
