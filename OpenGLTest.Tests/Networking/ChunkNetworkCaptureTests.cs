using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>
/// The server's network capture must not clear a chunk's save-dirty flag (unlike the save
/// snapshot) and must carry the current blocks, which is what lets a server stream chunks to
/// clients without pretending it saved them. It also names the site-locked blocks players placed, so a client's site
/// lock answers for them as its server's does.
/// </summary>
public sealed class ChunkNetworkCaptureTests
{
    public ChunkNetworkCaptureTests() => TestContent.EnsureLoaded();

    [Fact]
    public void CaptureForNetworkKeepsTheSaveDirtyFlagAndCarriesTheBlocks()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.SetBlockRaw(1, 1, 1, stone, 0);
        Assert.True(chunk.ModifiedSinceSave);

        var snapshot = chunk.CaptureForNetwork();

        Assert.Equal(stone, snapshot.Storage.Get(Chunk.Idx(1, 1, 1)));
        // A network read must not make the server think the chunk was saved.
        Assert.True(chunk.ModifiedSinceSave);
    }

    [Fact]
    public void AStreamedChunkTellsWhichSiteLockedBlocksPlayersPlaced()
    {
        var turf = ContentRegistry.RequireBlock("garden_turf").Id;
        var server = StreamedManager(new ushort[Chunk.BlockCount]);
        var chunk = server.ChunkAt(0, 0, 0)!;
        // One the garden was built of, one a player set beside it, and a plain block of theirs
        chunk.SetBlockRaw(2, 2, 2, turf, 0);
        Assert.True(chunk.PlaceBlockAt(new Vector3(3, 2, 2), turf, server));
        Assert.True(chunk.PlaceBlockAt(new Vector3(4, 2, 2), ContentRegistry.RequireBlock("stone").Id, server));

        Assert.True(server.TryCaptureChunk(0, 0, 0, out var snapshot));
        Assert.Equal((ushort)Chunk.Idx(3, 2, 2), Assert.Single(snapshot.PlayerPlaced!));
        var client = new ChunkManager(null!) { SiteLock = (_, _, _) => true };
        client.ApplyStreamedChunk(Vector3.Zero, ChunkNetCodec.Decode(ChunkNetCodec.Encode(snapshot)));

        Assert.True(client.IsUnbreakableAt(turf, 2, 2, 2));
        Assert.False(client.IsUnbreakableAt(turf, 3, 2, 2));
    }

    private static ChunkManager StreamedManager(ushort[] blocks)
    {
        var manager = new ChunkManager(null!) { SiteLock = (_, _, _) => true };
        manager.ApplyStreamedChunk(Vector3.Zero, new ChunkSnapshot(blocks, null, playerPlaced: null));
        return manager;
    }

    [Fact]
    public void AnAbsentChunkIsNotCaptured()
    {
        var manager = new ChunkManager(null!);
        Assert.False(manager.TryCaptureChunk(0, 0, 0, out _));
    }
}
