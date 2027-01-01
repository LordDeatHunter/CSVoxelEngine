using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Mires;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Mires;

/// <summary>A natural pit of quicksand or deep mud (<see cref="MirePits"/>) as the world lays it: closed all round and under
/// it, with nothing standing on it. In the "Worldgen seed" collection because it swaps the seed.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MirePitTests
{
    [Theory]
    [InlineData(MireKind.Quicksand)]
    [InlineData(MireKind.DeepMud)]
    public void APitIsNeverOpenBelowOrBeside(MireKind kind)
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.True(MirePits.TryFindNearest(kind, 0, 0, 200, out var pit), $"no {kind} found");
            var cells = new GeneratedCells();
            var (x0, z0) = (pit.X & ~Chunk.SizeMask, pit.Z & ~Chunk.SizeMask);
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var depth = pit.DepthAt(x, z);
                if (depth == 0 && !pit.IsRim(x, z)) continue;
                for (var y = pit.Level - pit.MaxDepth; y <= pit.Level; y++)
                    Assert.True(BlockType.IsSolid(cells.Cell(x0 + x, y, z0 + z).Id) || pit.HasFind,
                        $"open at ({x0 + x}, {y}, {z0 + z})");
                if (depth > 0)
                    Assert.Equal(BlockType.Air, cells.Cell(x0 + x, pit.Level + 1, z0 + z).Id);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
