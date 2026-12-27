using VoxelEngine.Lod;
using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// The sizes the land is drawn in with distance (<see cref="LodRegion.Levels"/>, plans/LOD.md): real blocks, then cells
/// that double, each with a band wide enough to be seen as a step of its own.
/// </summary>
public sealed class LodLadderTests
{
    private const int ChunkEdge = StreamingConfig.ChunkRadius * Chunk.Size;

    private static int Edge(int level) => LodRegion.Levels[level].RegionRadius * LodRegion.Levels[level].RegionBlocks;

    [Fact]
    public void EverySizeIsTwiceTheOneBeforeFromOneBlockToAWholeChunk()
    {
        var size = 1;
        foreach (var level in LodRegion.Levels)
        {
            Assert.Equal(size * 2, level.CellSize);
            size = level.CellSize;
        }

        Assert.Equal(Chunk.Size, size);
    }

    [Fact]
    public void NoBandIsThinnerThanTheOneBefore()
    {
        var (from, width) = (ChunkEdge, ChunkEdge);
        for (var level = 0; level <= LodRegion.DistantLevel; level++)
        {
            var band = Edge(level) - from;
            Assert.True(band >= width, $"the {LodRegion.Levels[level].CellSize}-block cells span {band} blocks, the size before {width}");
            (from, width) = (Edge(level), band);
        }
    }

    [Fact]
    public void AChunkSizedBlockStandsInOnlyWhereTheNextSizeDownBelongs()
    {
        Assert.True(LodConfig.DistantNearBlocks >= Edge(LodRegion.DistantLevel - 2),
            "a chunk-sized block would skip a size");
    }

    [Fact]
    public void TheShortestFarDistanceEndsWithTheLastRingOfRealBlocks()
    {
        Assert.Equal(Edge(LodRegion.DistantLevel - 1), FarDistances.Blocks(FarDistances.Shortest));
    }
}
