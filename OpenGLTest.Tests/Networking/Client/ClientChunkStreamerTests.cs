using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

/// <summary>The client's streamed-chunk path.</summary>
public sealed class ClientChunkStreamerTests
{
    public ClientChunkStreamerTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AChunkNamingAnIdPastTheLoadedContentIsRefusedAndAnAllAssignedOneApplies()
    {
        var manager = new ChunkManager(null!);
        var streamer = new ClientChunkStreamer(manager, (_, _, _) => { }, (_, _) => { });
        var highestBlock = BlockType.Types.Keys.Max();
        var blocks = new ushort[Chunk.BlockCount];
        blocks[Chunk.Idx(1, 2, 3)] = highestBlock;

        streamer.ApplyChunk(0, 0, 0, ChunkNetCodec.Encode(new ChunkSnapshot(blocks, null, playerPlaced: null)));
        Assert.Equal(highestBlock, manager.GetBlockGlobal(1, 2, 3));

        // One cell past the loaded content poisons the whole payload: nothing of it is stored
        Assert.True(BlockTables.IdCount <= ushort.MaxValue, "the loaded content fills every id the id type holds");
        blocks[Chunk.Idx(4, 5, 6)] = (ushort)BlockTables.IdCount;
        var bad = ChunkNetCodec.Encode(new ChunkSnapshot(blocks, null, playerPlaced: null));
        Assert.Throws<InvalidDataException>(() => streamer.ApplyChunk(0, 1, 0, bad));
        Assert.False(manager.Chunks.ContainsKey(new Vector3(0, 1, 0)));
    }

    [Fact]
    public void RepeatedUpdatesNeverAskForTheSameChunkTwiceQuickly()
    {
        var manager = new ChunkManager(null!);
        var asked = new List<(int, int, int)>();
        var streamer = new ClientChunkStreamer(manager, (x, y, z) => asked.Add((x, y, z)), (_, _) => { });

        streamer.Update(Vector3.Zero, 0.016);
        streamer.Update(Vector3.Zero, 0.016);

        Assert.Equal(asked.Count, asked.Distinct().Count());
    }

    /// <summary>Once every chunk is loaded or asked for the streamer goes quiet, and what reopens a gap makes it ask again:
    /// an unanswered request after the resend delay, and an unloaded chunk at once.</summary>
    [Fact]
    public void ACoveredSphereIsAskedForAgainOnlyWhereAGapOpens()
    {
        var manager = new ChunkManager(null!);
        var asked = new List<Vector3>();
        var answering = true;
        var streamer = new ClientChunkStreamer(manager, (x, y, z) =>
        {
            var pos = new Vector3(x, y, z);
            asked.Add(pos);
            if (answering && pos != Vector3.UnitX) manager.Chunks[pos] = new Chunk(null!, pos, generateBlockData: false);
        }, (_, _) => { });

        for (var count = -1; count != asked.Count;)
        {
            count = asked.Count;
            streamer.Update(Vector3.Zero, 0);
        }
        Assert.Equal(asked.Count, asked.Distinct().Count());
        asked.Clear();

        streamer.Update(Vector3.Zero, ClientChunkStreamer.ResendSeconds);
        Assert.Equal([Vector3.UnitX], asked);
        asked.Clear();

        // The unload pass of another focus drops chunks the streamer had passed; back at the center it wants them again
        answering = false;
        var away = new[] { new Vector3(3, 0, 0) };
        do manager.Update(away); while (manager.IsUnloading);
        streamer.Update(Vector3.Zero, 0);
        Assert.NotEmpty(asked);
        Assert.All(asked, pos => Assert.False(manager.Chunks.ContainsKey(pos)));
    }

    [Fact]
    public void AnUnansweredColumnIsAskedForAgainAfterTheResendDelay()
    {
        var manager = new ChunkManager(null!);
        var columns = new List<(int X, int Z)>();
        var streamer = new ClientChunkStreamer(manager, (_, _, _) => { }, (x, z) => columns.Add((x, z)));

        streamer.Update(Vector3.Zero, 0.016);
        streamer.Update(Vector3.Zero, ClientChunkStreamer.ResendSeconds * 0.5);
        Assert.Equal(1, columns.Count(c => c == (0, 0)));

        streamer.Update(Vector3.Zero, ClientChunkStreamer.ResendSeconds);
        Assert.Equal(2, columns.Count(c => c == (0, 0)));

        // Once it is answered it is never asked again, however long its chunks stay missing
        streamer.ApplyColumn(0, 0, ChunkNetCodec.EncodeColumn(Terrain(0)));
        columns.Clear();
        for (var i = 0; i < 5; i++)
            streamer.Update(Vector3.Zero, ClientChunkStreamer.ResendSeconds * 2);
        Assert.DoesNotContain((0, 0), columns);
    }

    [Fact]
    public void ChangedNegativeColumnRedirtiesEveryYInItsNineColumnNeighborhood()
    {
        var manager = new ChunkManager(null!);
        var streamer = new ClientChunkStreamer(manager, (_, _, _) => { }, (_, _) => { });
        var before = Terrain(12);
        var after = Terrain(13);
        Assert.True(streamer.ApplyColumn(-2, -3, ChunkNetCodec.EncodeColumn(before)));

        // All nine neighboring XZ columns, at multiple Y levels, plus same-Y chunks outside
        // the neighborhood. Negative coordinates exercise floor-based chunk key packing.
        var expected = new HashSet<(int X, int Y, int Z)>();
        for (var x = -3; x <= -1; x++)
        for (var z = -4; z <= -2; z++)
        foreach (var y in new[] { -7, -1, 0, 4 })
        {
            var pos = new Vector3(x, y, z);
            manager.Chunks.SetPacked(ChunkKey.Pack(pos), new Chunk(null!, pos, generateBlockData: false));
            expected.Add((x, y, z));
        }

        foreach (var pos in new[] { new Vector3(-4, 0, -3), new Vector3(0, 0, -3), new Vector3(-2, 2, -5), new Vector3(-2, 2, -1) })
            manager.Chunks.SetPacked(ChunkKey.Pack(pos), new Chunk(null!, pos, generateBlockData: false));

        Assert.True(streamer.ApplyColumn(-2, -3, ChunkNetCodec.EncodeColumn(after)));
        Assert.Equal(expected.Count, manager.DirtyCount);
        foreach (var pos in expected)
            Assert.True(manager.IsChunkDirty(ChunkKey.Pack(pos.X, pos.Y, pos.Z)), $"missing dirty chunk {pos}");
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(-4, 0, -3)));
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(0, 0, -3)));
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(-2, 2, -5)));
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(-2, 2, -1)));
        Assert.True(streamer.TryGet(-2, -3, out var served));
        Assert.True(served.ContentEquals(after));
    }

    // A column of one height and one water level everywhere, with the given corner climate
    private static ColumnTerrain Terrain(int height, int water = TerrainGenerator.NoWater, float warmth = 0.5f, float wetness = 0.5f)
    {
        var heights = new int[Chunk.Size * Chunk.Size];
        Array.Fill(heights, height);
        var levels = new int[Chunk.Size * Chunk.Size];
        Array.Fill(levels, water);
        return new ColumnTerrain(heights, levels, warmth, wetness);
    }
}
