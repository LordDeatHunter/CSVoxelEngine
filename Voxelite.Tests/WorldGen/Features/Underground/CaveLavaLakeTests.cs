using System;
using System.Linq;
using System.Threading.Tasks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveLavaLakeTests
{
    public CaveLavaLakeTests() => TestContent.EnsureLoaded();

    [Fact]
    public void NegativeCrossChunkPlansAgreeWithPointQueriesAndParallelGeneration()
    {
        var pool = CaveLavaLakes.Plan(-4, -6, 1);
        Assert.NotEmpty(pool);
        var positions = pool.Select(p => VoxelCoords.ChunkPosOf(p.X, p.Y, p.Z)).Distinct().ToArray();
        Assert.True(positions.Length > 1, "the real pool must exercise a chunk seam");
        var serial = positions.Select(p => new Chunk(null!, p, true).Storage.ToDense()).ToArray();
        Parallel.For(0, positions.Length, n =>
            Assert.Equal(serial[n], new Chunk(null!, positions[n], true).Storage.ToDense()));
        foreach (var pos in positions.Reverse())
        {
            var x0 = (int)pos.X * Chunk.Size;
            var y0 = (int)pos.Y * Chunk.Size;
            var z0 = (int)pos.Z * Chunk.Size;
            var blocks = CaveTerrainProbe.Generate((int)pos.X, (int)pos.Y, (int)pos.Z).ToDense();
            var original = (ushort[])blocks.Clone();
            var states = Enumerable.Repeat((byte)0xFF, Chunk.BlockCount).ToArray();
            CaveLavaLakes.Stamp(blocks, states, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = Chunk.Idx(x, y, z);
                var filled = CaveLavaLakes.Contains(x0 + x, y0 + y, z0 + z);
                Assert.Equal(filled, blocks[i] != original[i]);
                if (!filled) continue;
                Assert.Equal(BlockType.Air, original[i]);
                Assert.Equal(LavaGenerator.LavaBlock, blocks[i]);
                Assert.True(FluidState.IsSource(states[i]));
            }
        }
    }
}
