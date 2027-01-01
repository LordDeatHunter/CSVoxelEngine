using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Sources;

/// <summary>The <see cref="IWorldSource"/> seam behind <see cref="ChunkManager.CreateChunk"/>.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WorldSourceTests : IDisposable
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(10);

    // How far above worldgen's tallest column the test plateaus stand, so no generated column could
    // ever hold the same terrain.
    private const int PlateauLift = 24;

    private readonly string _world = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public WorldSourceTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }

        if (Directory.Exists(_world))
            Directory.Delete(_world, recursive: true);
    }

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    // A plateau over chunk columns [min, max] x [min, max], PlateauLift above worldgen's tallest
    // column there.
    private static FlatWorldSource Plateau(int min, int max)
    {
        var tallest = int.MinValue;
        for (var cx = min; cx <= max; cx++)
        for (var cz = min; cz <= max; cz++)
            tallest = Math.Max(tallest, ColumnCache.Get(cx, cz).MaxHeight);

        return new FlatWorldSource(min, max, min, max, tallest + PlateauLift, Block("sandstone"), Biome.Desert,
            warmth: 0.95f, wetness: 0.05f);
    }

    private static void AssertSameCells(Chunk expected, Chunk actual)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            Assert.True(expected.GetLocalBlock(x, y, z) == actual.GetLocalBlock(x, y, z),
                $"block ({x}, {y}, {z}) of {expected.Position} differs");
            Assert.True(expected.GetLocalState(x, y, z) == actual.GetLocalState(x, y, z),
                $"state ({x}, {y}, {z}) of {expected.Position} differs");
        }
    }

    // Every cell at or below the plateau top is the plateau block and every cell above it air.
    private static void AssertPlateau(Chunk chunk, FlatWorldSource source, ushort block)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var expected = chunk.LowerBoundY + y <= source.Top ? block : BlockType.Air;
            Assert.True(expected == chunk.GetLocalBlock(x, y, z),
                $"cell ({x}, {y}, {z}) of {chunk.Position} is not the plateau");
        }
    }

    private static void ShutdownOrFail(ChunkSaveStore store) =>
        Assert.True(store.Shutdown(ShutdownTimeout), "the writer never finished");

    [Fact]
    public void TheGeneratedSourceFillsAChunkExactlyAsWorldgenDoes()
    {
        var column = ColumnCache.Get(0, 0);
        var surface = column.MaxHeight >> Chunk.SizeShift;
        Vector3[] positions =
        [
            new(0, surface, 0),
            new(0, WorldGenerationConfig.SeaLevel >> Chunk.SizeShift, 0),
            new(0, surface - 2, 0),
        ];

        foreach (var pos in positions)
        {
            var generated = new Chunk(null!, pos, generateBlockData: true);
            var filled = new Chunk(null!, pos, generateBlockData: false);
            Assert.False(filled.IsBlockDataReady);
            GeneratedWorldSource.Instance.Fill(filled);

            AssertSameCells(generated, filled);
            Assert.Equal(generated.SurfaceMinY, filled.SurfaceMinY);
            Assert.True(filled.IsBlockDataReady);
            Assert.False(filled.IsRestored);
            Assert.Equal(generated.FluidFrontier, filled.FluidFrontier);
        }

        // The column is the cache's own instance, and the default source supplies nothing itself
        for (var cx = -2; cx <= 2; cx++)
        for (var cz = -2; cz <= 2; cz++)
        {
            Assert.Same(ColumnCache.Get(cx, cz), GeneratedWorldSource.Instance.GetColumn(cx, cz));
            Assert.False(GeneratedWorldSource.Instance.Supplies(cx, cz));
        }
    }

    [Fact]
    public void TheSaveStoreWinsOverTheSource()
    {
        var source = Plateau(1, 1);
        var sandstone = Block("sandstone");
        var topCy = source.Top >> Chunk.SizeShift;
        var ly = source.Top & Chunk.SizeMask;
        var saved = new Vector3(1, topCy, 1);
        var unsaved = new Vector3(1, topCy - 1, 1);

        var store = new ChunkSaveStore(_world);
        try
        {
            var manager = new ChunkManager(null!, saveStore: store) { WorldSource = source };
            manager.QueueChunk(saved);
            var chunk = manager.Chunks[saved];
            Assert.Equal(sandstone, chunk.GetLocalBlock(3, ly, 5));
            chunk.SetBlockRaw(3, ly, 5, BlockType.Air, 0);
            Assert.True(manager.FlushModified(int.MaxValue) > 0);
        }
        finally
        {
            ShutdownOrFail(store);
        }

        var reopened = new ChunkSaveStore(_world);
        try
        {
            var manager = new ChunkManager(null!, saveStore: reopened) { WorldSource = source };

            // The saved chunk carries the edit, which the source would have filled as plateau
            var restored = manager.CreateChunk(saved, ChunkKey.Pack(saved));
            Assert.True(restored.IsRestored);
            Assert.Equal(BlockType.Air, restored.GetLocalBlock(3, ly, 5));
            Assert.Equal(sandstone, restored.GetLocalBlock(4, ly, 5));

            // A chunk of the same column the store never held is the source's
            var fromSource = manager.CreateChunk(unsaved, ChunkKey.Pack(unsaved));
            AssertPlateau(fromSource, source, sandstone);
        }
        finally
        {
            ShutdownOrFail(reopened);
        }
    }
}
