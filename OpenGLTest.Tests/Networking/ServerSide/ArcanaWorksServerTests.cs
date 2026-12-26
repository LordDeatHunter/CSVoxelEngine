using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Interaction;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The arcana works over a loopback server: a remote player's right-clicks feed an alembic and stir its glass on the
/// server (the gases fusing there), and a watching client's mirror of the station snapshot holds the same input, the same
/// layers and the stir that starts its swirl, and the orb table's aspect and orbs. A press on an orb table's screen is
/// judged there too (its reach, its block, what is carried), and every client's mirror shows what it did.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ArcanaWorksServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, byte[]?> _stations = new(ReferenceEqualityComparer.Instance);
    private int _seq;

    public ArcanaWorksServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        var floorY = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, floorY,
            ContentRegistry.RequireBlock("stone").Id, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: source);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        _world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    private NetworkClient Connect(string name)
    {
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 5.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 15)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        _stations[client] = null;
        return client;
    }

    private void Tick(double dt)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        foreach (var client in _stations.Keys.ToList())
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                if (reader.Message == NetMessage.StationState) _stations[client] = payload;
            }
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 15) Tick(0.02);
        Assert.True(done(), what);
    }

    private void SetCell((int X, int Y, int Z) cell, ushort id)
    {
        var chunk = _world.GetChunkManager().ChunkAt(cell.X, cell.Y, cell.Z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(cell.X, cell.Y, cell.Z);
        chunk.SetBlockRaw(lx, ly, lz, id, 0);
    }

    // A right-click on the cell by the client's player, with its selected slot
    private void Use(NetworkClient client, ServerPlayer player, (int X, int Y, int Z) cell)
    {
        var target = new Vector3(cell.X, cell.Y, cell.Z);
        var aim = Vector3.Normalize(target + new Vector3(0.5f) - player.Position);
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_seq, WorldIntent.Use(player.Position, aim, target));
        client.Send(writer.ToArray());
    }

    // A press on the orb table's screen, from the player's own eye
    private void Press(NetworkClient client, ServerPlayer player, (int X, int Y, int Z) table, OrbTableMove move)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_seq, WorldIntent.OrbTable(player.Position, Vector3.UnitX, table, move));
        client.Send(writer.ToArray());
    }

    // The watcher's view: a client-mode world mirroring its newest station snapshot
    private T Mirror<T>(NetworkClient watcher, Func<ArcanaWorks, T> read)
    {
        var mirror = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            mirror.GetChunkManager().Headless = true;
            using var reader = new PacketReader(_stations[watcher]!);
            Assert.Equal(NetMessage.StationState, reader.Message);
            mirror.ClientMirror.ApplyNetworkStations(reader);
            return read(mirror.Works);
        }
        finally
        {
            mirror.SaveAndDispose();
        }
    }

    [Fact]
    public void ARemotePlayerFeedsAndStirsAnAlembicAndAWatcherMirrorsItsGlassAndTheOrbTable()
    {
        using var alchemist = Connect("Alchemist");
        using var watcher = Connect("Watcher");
        Assert.True(_server.TryGetPlayer(alchemist.Server!.Value.PlayerId, out var player));
        var eye = alchemist.Server.Value.Spawn;
        var manager = _world.GetChunkManager();
        var lower = ((int)MathF.Floor(eye.X) + 2, (int)MathF.Floor(eye.Y) - 1, (int)MathF.Floor(eye.Z));
        var table = (lower.Item1, lower.Item2, lower.Item3 + 2);
        TickUntil(() => manager.TryGetCell(lower.Item1, lower.Item2, lower.Item3, out _, out _), "the alembic's chunk never loaded");
        SetCell(lower, Block("alembic"));
        SetCell((lower.Item1, lower.Item2 + 1, lower.Item3), Block("alembic_upper"));
        SetCell(table, Block("orb_table"));

        // Coal fed by hand through the intent
        var coal = ContentRegistry.RequireItem("coal").Id;
        var inventory = player.Inventory;
        inventory.Import(new PlayerSaveData.InventoryData());
        inventory.Add(coal, 3);
        inventory.Select(Enumerable.Range(0, Inventory.OffhandIndex).First(i => inventory.IdAt(i) == coal));
        Use(alchemist, player, lower);
        TickUntil(() => _world.Works.Alembics.StateAt(lower)?.InputCount == 3, "the server never took the coal");

        // Two gases that fuse lie in the glass; an empty hand stirs them on the server
        var fused = ArcanaRegistry.Catalog.All.First(a => a.IsFused && a.Parents!.Value.First.Opposite != a.Parents.Value.Second);
        var glass = _world.Works.Alembics.StateAt(lower)!.Gas;
        glass.Add(new ArcanaOrb(fused.Parents!.Value.First, 1), 10);
        glass.Add(new ArcanaOrb(fused.Parents.Value.Second, 1), 4);
        inventory.Select(Enumerable.Range(0, Inventory.OffhandIndex).First(i => inventory.IdAt(i) == 0));
        Use(alchemist, player, (lower.Item1, lower.Item2 + 1, lower.Item3));
        TickUntil(() => _world.Works.Alembics.StateAt(lower)!.Stirs == 1, "the server never stirred the glass");
        Assert.Contains(glass.Layers, l => l.Gas.Aspect == fused);

        // The orb table set and loaded on the server
        var empty = InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value;
        Assert.Equal(2, _world.Works.OrbTables.TryLoad(table, Block("orb_table"), empty, 2));
        _world.Works.OrbTables.Pick(table, Block("orb_table"), fused);

        var server = _world.Works.Alembics.StateAt(lower)!;
        bool Mirrored() => _stations[watcher] != null && Mirror(watcher, works =>
            works.Alembics.StateAt(lower) is { } a && a.Stirs == server.Stirs && a.InputId == coal
            && a.InputCount == server.InputCount && a.Gas.Layers.SequenceEqual(server.Gas.Layers)
            && works.OrbTables.StateAt(table) is { EmptyCount: 2 } t && t.Aspect == fused);
        TickUntil(Mirrored, "the watcher never mirrored the alembic's glass and the orb table");
    }

    [Fact]
    public void PressesOnAnOrbTablesScreenAreJudgedOnTheServerAndEveryClientSeesTheTable()
    {
        using var first = Connect("First");
        using var second = Connect("Second");
        Assert.True(_server.TryGetPlayer(first.Server!.Value.PlayerId, out var player));
        Assert.True(_server.TryGetPlayer(second.Server!.Value.PlayerId, out var other));
        var eye = first.Server.Value.Spawn;
        var manager = _world.GetChunkManager();
        var table = ((int)MathF.Floor(eye.X) + 2, (int)MathF.Floor(eye.Y) - 1, (int)MathF.Floor(eye.Z));
        // An alembic's glass two gas pipes from the table, at its height
        var glass = (table.Item1 - 2, table.Item2, table.Item3 + 1);
        var alembic = (glass.Item1, glass.Item2 - 1, glass.Item3);
        TickUntil(() => manager.TryGetCell(table.Item1, table.Item2, table.Item3, out _, out _)
                        && manager.TryGetCell(alembic.Item1, alembic.Item2, alembic.Item3, out _, out _), "the works' chunks never loaded");
        SetCell(table, Block("orb_table"));
        SetCell(alembic, Block("alembic"));
        SetCell(glass, Block("alembic_upper"));
        SetCell((table.Item1 - 1, table.Item2, table.Item3 + 1), Block("gas_pipe"));
        SetCell((table.Item1, table.Item2, table.Item3 + 1), Block("gas_pipe"));
        var gas = new ArcanaOrb(ArcanaRegistry.Catalog.Base[0], 1);
        _world.Works.Alembics.Ensure(alembic, Block("alembic")).Gas.Add(gas, OrbItem.Capacity(1) * 3);
        OrbTableState State() => _world.Works.OrbTables.StateAt(table)!;

        // Orbs the player does not carry never reach the table; the ones they carry do
        var empty = InventoryOrbLedger.IdOf(OrbItem.Empty(1))!.Value;
        foreach (var at in new[] { player, other }) at.Inventory.Import(new PlayerSaveData.InventoryData());
        player.Inventory.Add(empty, 3);
        Press(second, other, table, OrbTableMove.PutEmpties(empty, 2));
        Press(first, player, table, OrbTableMove.PutEmpties(empty, 2));
        TickUntil(() => _world.Works.OrbTables.StateAt(table) is { EmptyCount: > 0 }, "the server never took the orbs");
        Assert.Equal((2, 1), (State().EmptyCount, player.Inventory.CountFor(empty)));

        // A pick through a table out of reach, or of a block that is none, changes nothing
        var far = (table.Item1 + 30, table.Item2, table.Item3);
        Press(first, player, far, OrbTableMove.Pick(gas.Aspect));
        Press(first, player, alembic, OrbTableMove.Pick(gas.Aspect));
        Press(first, player, table, OrbTableMove.Pick(gas.Aspect));
        TickUntil(() => State().Aspect == gas.Aspect, "the server never picked the gas");
        Assert.Null(_world.Works.OrbTables.StateAt(far));
        Assert.Null(_world.Works.OrbTables.StateAt(alembic));

        // Both press INFUSE at once: one orb is filled
        Press(first, player, table, OrbTableMove.Infuse(true));
        Press(second, other, table, OrbTableMove.Infuse(true));
        bool Mirrored(NetworkClient client) => _stations[client] != null && Mirror(client, works =>
            works.OrbTables.StateAt(table) is { Infusing: true, EmptyCount: 1 } t && t.Aspect == gas.Aspect && t.Filling.Amount > 0);
        TickUntil(() => Mirrored(first), "the presser never saw the table infusing");
        TickUntil(() => Mirrored(second), "the other player never saw the table infusing");

        // Stopped, the orb comes off with its gas into the inventory of the one who takes it
        Press(second, other, table, OrbTableMove.Infuse(false));
        TickUntil(() => !State().Infusing, "the server never stopped the infusion");
        var held = State().Filling;
        Press(second, other, table, OrbTableMove.TakePartial());
        TickUntil(() => State().FillingTier == 0, "the orb never came off");
        Assert.Equal(held, Assert.Single(other.Inventory.Tools).Get<OrbFillComponent>());
        Assert.Equal(OrbItem.Capacity(1) * 3, _world.Works.Alembics.StateAt(alembic)!.Gas.AmountOf(gas) + held.Amount);

        // The empties left go back whole
        Press(first, player, table, OrbTableMove.TakeEmpties(0));
        TickUntil(() => State().EmptyCount == 0, "the empty orbs never came off");
        Assert.Equal(2, player.Inventory.CountFor(empty));
    }
}
