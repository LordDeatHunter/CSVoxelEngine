using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Shrines;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Shrines;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Shrines;

/// <summary>A jungle shrine's one core rule: its bowls can be filled right, that opens the way for good, and a save and a
/// client know it.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class JungleShrineManagerTests : IDisposable
{
    public JungleShrineManagerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void FillingTheBowlsOpensTheDoorsForGoodInTheSaveAndOnAClient()
    {
        var site = ShrineSites.First(1)[0];
        var features = site.Features;
        var chunks = ChunksOf(site, features.Bowls.Concat(features.DoorCells));
        var shrines = new JungleShrineManager(Writer(chunks));
        var record = shrines.Track(site);
        var (doorX, doorY, doorZ) = features.DoorCells[0];
        Assert.True(shrines.IsLocked(doorX, doorY, doorZ));

        // Whoever takes stones on from a bowl that has too many gets there, whatever the start
        for (var clicks = 0; clicks < 60 && !record.Opened; clicks++)
        {
            shrines.Pass(record, Enumerable.Range(0, features.Bowls.Count).First(i => Held(i) > features.Wanted[i]), back: false);
            Tick(1);
        }
        Assert.True(record.Opened);
        Assert.False(shrines.IsLocked(doorX, doorY, doorZ));
        Tick(200);
        Assert.All(features.DoorCells, c => Assert.Equal(BlockType.Air, BlockAt(c)));

        var reloaded = new JungleShrineManager(Writer(chunks));
        Assert.Equal(0, reloaded.Restore(shrines.Capture()));
        Assert.True(reloaded.IsOpened(site.Key));

        var client = new JungleShrineManager(null);
        Assert.True(client.IsLocked(doorX, doorY, doorZ));
        using (var packet = new PacketWriter(NetMessage.StationState))
        {
            shrines.WriteNet(packet);
            using var reader = new PacketReader(packet.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            client.ReadNet(reader);
        }
        Assert.False(client.IsLocked(doorX, doorY, doorZ));

        ushort BlockAt((int X, int Y, int Z) c) => chunks.TryGetCell(c.X, c.Y, c.Z, out var id, out _) ? id : ushort.MaxValue;
        int Held(int bowl)
        {
            var (x, y, z) = features.Bowls[bowl];
            Assert.True(chunks.TryGetCell(x, y, z, out _, out var state));
            return state;
        }
        void Tick(int frames)
        {
            for (var i = 0; i < frames; i++) shrines.Update(0.05f, chunks, [], []);
        }
    }

    [Fact]
    public void SomebodyFromBelowForcesTheDoorsForGood()
    {
        var site = ShrineSites.First(1)[0];
        var (features, run) = (site.Features, site.Pieces[0]);
        var before = run.Frame.At(0, 1, run.Size - 3);
        var chunks = ChunksOf(site, features.DoorCells.Append(before));
        var shrines = new JungleShrineManager(Writer(chunks));
        var record = shrines.Track(site);
        var player = new PlayerContext(Inventory.Empty())
        {
            Eye = new Vector3(before.X + 0.5f, before.Y + 0.5f, before.Z + 0.5f), Forward = new Vector3(run.DX, 0f, run.DZ),
        };

        // A shrine saved before its door had a bolt: plain door, which nobody can work, until the bolt is fitted
        var (x, y, z) = features.Bolt;
        Writer(chunks).TryReplace(x, y, z, ShrinePalette.DoorBolt, ShrinePalette.Door, 0);
        Assert.False(shrines.TryUse(player, 5f, chunks));
        DoorBolt.Fit(Writer(chunks), record);

        // One click is not enough, and neither are many at once
        for (var i = 0; i < 50; i++) Assert.True(shrines.TryUse(player, 5f, chunks));
        shrines.Update(0.05f, chunks, [], []);
        Assert.False(record.Opened);
        for (var i = 0; i < 1000 && !record.Opened; i++)
        {
            shrines.TryUse(player, 5f, chunks);
            shrines.Update(0.05f, chunks, [], []);
        }
        Assert.True(shrines.IsOpened(site.Key));
        Assert.False(shrines.IsLocked(x, y, z));
        for (var i = 0; i < 200; i++) shrines.Update(0.05f, chunks, [], []);
        Assert.All(features.DoorCells, c => Assert.True(chunks.TryGetCell(c.X, c.Y, c.Z, out var id, out _) && id == BlockType.Air));
        Assert.True(Assert.Single(shrines.Capture()!).Opened);
    }

    // The chunks round the cells, with nothing in them but the shrine
    private static ChunkManager ChunksOf(JungleShrineSite site, IEnumerable<(int X, int Y, int Z)> cells)
    {
        var chunks = new ChunkManager(null!);
        foreach (var key in cells.Select(c => VoxelCoords.ChunkPosOf(new Vector3(c.X, c.Y, c.Z))).Distinct())
            chunks.ApplyStreamedChunk(key, ShrinePartOf(site, key));
        return chunks;
    }

    // The shrine's own cells of a chunk, with nothing round them
    private static ChunkSnapshot ShrinePartOf(JungleShrineSite site, Vector3 key)
    {
        var blocks = new ushort[Chunk.BlockCount];
        byte[]? state = null;
        site.Stamp(blocks, ref state, (int)key.X * Chunk.Size, (int)key.Y * Chunk.Size, (int)key.Z * Chunk.Size);
        return new ChunkSnapshot(blocks, state, playerPlaced: null);
    }

    private static TowerBlockWriter Writer(ChunkManager chunks) =>
        new(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(), null);
}
