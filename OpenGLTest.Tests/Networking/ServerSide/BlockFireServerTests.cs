using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Block fires over the wire, on a loopback server: a client's mirror (fed nothing but the frames the server sends)
/// sees a fire start, spread and end exactly where the server's burns, a player joining into a burning scene is sent
/// it, a burnt chest's content lies on the server's ground, and a player standing on the fire burns.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BlockFireServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly int _top;
    private readonly BlockFireManager _mirror = new();
    private readonly List<FireChange> _changes = [];
    private readonly List<FireEnd> _mirrorEnds = [];

    public BlockFireServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        _top = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, _top,
            ContentRegistry.RequireBlock("stone").Id, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: source);
        // A dry sky for as long as the test runs, held since before it began so that no fade in from the cycle's
        // weather is left: rain would put the fires out by its own chance
        _world.Weather.Force(VoxelEngine.Weather.WeatherKind.Clear, 1f, _world.LightingTime - WeatherConfig.TransitionSeconds, 1e6);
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
        return client;
    }

    // One server step; every block fire frame the client was sent goes into its mirror, as ClientSession applies it
    private void Tick(double dt, NetworkClient client)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        Drain(client);
    }

    private void Drain(NetworkClient client)
    {
        while (client.Inbound.TryDequeue(out var payload))
        {
            using var reader = new PacketReader(payload);
            if (reader.Message != NetMessage.BlockFire) continue;
            BlockFireCodec.Read(reader, _changes);
            foreach (var change in _changes)
            {
                _mirror.ApplyNet(change);
                if (change.Cell == null) _mirrorEnds.Add(change.End);
            }
        }
    }

    private bool Await(NetworkClient client, Func<bool> holds, double seconds = 30, double dt = 0.25)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            Tick(dt, client);
            if (holds()) return true;
        }
        return false;
    }

    private static HashSet<long> Keys(BlockFireManager fires) => fires.Cells.Keys.ToHashSet();

    private bool MirrorMatches() => Keys(_mirror).SetEquals(Keys(_world.Fires));

    // With the world held still, whether the frames on their way bring the mirror level with the server
    private bool MirrorSettles(NetworkClient client)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 5)
        {
            _server.Pump(0.05);
            Thread.Sleep(5);
            Drain(client);
            if (MirrorMatches()) return true;
        }
        return false;
    }

    private void SetCell(int x, int y, int z, ushort id, byte state = 0)
    {
        var chunk = _world.GetChunkManager().ChunkAt(x, y, z)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
        chunk.SetBlockRaw(lx, ly, lz, id, state);
    }

    // Ticks until the spawn's ground is loaded; returns the spawn column
    private (int X, int Z) AwaitGround(NetworkClient client)
    {
        var spawn = client.Server!.Value.Spawn;
        var (x, z) = ((int)MathF.Floor(spawn.X), (int)MathF.Floor(spawn.Z));
        var manager = _world.GetChunkManager();
        var sw = Stopwatch.StartNew();
        while (manager.ChunkAt(x + 6, _top, z + 6) == null && sw.Elapsed.TotalSeconds < 30) Tick(0.05, client);
        Assert.NotNull(manager.ChunkAt(x + 6, _top, z + 6));
        return (x, z);
    }

    private bool Strike(int x, int y, int z) => _world.Fires.Strike(_world.GetChunkManager(), _world.FireHost, x, y, z,
        FireRules.FaceOf(Vector3.UnitY), new Random(3));

    [Fact]
    public void AClientSeesAFireStartSpreadAndEndWhereTheServersBurns()
    {
        using var client = Connect("Watcher");
        var (x, z) = AwaitGround(client);
        // A block of leaves and planks four cells off the spawn: fire runs through it
        for (var dx = 3; dx <= 6; dx++)
        for (var dy = 1; dy <= 3; dy++)
        for (var dz = 3; dz <= 6; dz++)
            SetCell(x + dx, _top + dy, z + dz, Block((dx + dz) % 2 == 0 ? "oak_leaves" : "oak_planks"));
        var struck = (X: x + 4, Y: _top + 1, Z: z + 4);
        SetCell(struck.X, struck.Y, struck.Z, Block("oak_planks"));

        Assert.True(Strike(struck.X, struck.Y, struck.Z));
        Assert.True(Await(client, () => _mirror.IsBurning(struck.X, struck.Y, struck.Z)), "the client never saw the fire start");

        Assert.True(Await(client, () => _world.Fires.Count > 2, seconds: 60), "the fire never spread on the server");
        Assert.True(MirrorSettles(client), "the client's fires differ from the server's after a spread");
        Assert.True(_mirror.Count > 2);

        Assert.True(Await(client, () => _world.Fires.Count == 0, seconds: 120, dt: 0.5), "the fire never ended");
        Assert.True(MirrorSettles(client), "the client still shows a fire the server ended");
        Assert.Contains(FireEnd.Burnt, _mirrorEnds);
        Assert.Equal(BlockType.Air, _world.GetChunkManager().GetBlockGlobal(struck.X, struck.Y, struck.Z));
    }

    [Fact]
    public void APlayerJoiningABurningSceneIsSentItsFires()
    {
        using var first = Connect("Host");
        var (x, z) = AwaitGround(first);
        _world.Fires.SpreadEnabled = false;
        SetCell(x + 4, _top + 1, z + 4, Block("oak_log"));
        SetCell(x + 5, _top + 1, z + 4, Block("stone"));
        Assert.True(Strike(x + 4, _top + 1, z + 4));
        Assert.True(Strike(x + 5, _top + 1, z + 4));
        for (var i = 0; i < 4; i++) Tick(0.25, first);
        Assert.True(_world.Fires.IsBurning(x + 4, _top + 1, z + 4));

        // The newcomer's mirror starts empty and hears only what it is sent on joining
        _mirror.Clear();
        using var late = Connect("Latecomer");
        Assert.True(Await(late, () => _mirror.IsBurning(x + 4, _top + 1, z + 4), seconds: 10, dt: 0.01),
            "the joining client was not sent the burning log");
        Assert.True(_mirror.At(x + 4, _top + 1, z + 4)!.Elapsed > 0f);
    }

    [Fact]
    public void ABurntChestsContentSurvivesOnTheServerAndTheClientSeesTheFireEnd()
    {
        using var client = Connect("Keeper");
        var (x, z) = AwaitGround(client);
        _world.Fires.SpreadEnabled = false;
        var cell = (X: x + 4, Y: _top + 1, Z: z + 4);
        var flint = ContentRegistry.RequireItem("flint").Id;
        SetCell(cell.X, cell.Y, cell.Z, Block("wooden_chest"));
        var chest = _world.Chests.Open(_world.GetChunkManager(), cell.X, cell.Y, cell.Z)!;
        Assert.Equal(9, ChestTransfer.Place(chest, flint, 9));

        Assert.True(Strike(cell.X, cell.Y, cell.Z));
        Assert.True(Await(client, () => _mirror.IsBurning(cell.X, cell.Y, cell.Z)));
        Assert.True(Await(client, () => _world.Fires.Count == 0, seconds: 120, dt: 0.5));
        Assert.True(MirrorSettles(client));

        Assert.Equal(BlockType.Air, _world.GetChunkManager().GetBlockGlobal(cell.X, cell.Y, cell.Z));
        Assert.Equal(9, _world.Drops.Where(d => d.BlockId == flint).Sum(d => d.Count)
                        + _world.ServerPlayers.Sum(p => p.Inventory.CountFor(flint)));
        Assert.Contains(FireEnd.Burnt, _mirrorEnds);
    }

    [Fact]
    public void APlayerStandingOnABurningBlockCatchesFire()
    {
        using var client = Connect("Careless");
        var (x, z) = AwaitGround(client);
        _world.Fires.SpreadEnabled = false;
        var burning = StatusEffectRegistry.Require("burning");
        var player = _world.ServerPlayers[0];
        for (var i = 0; i < 8; i++) Tick(0.25, client);
        Assert.False(player.Effects.IsActive(burning));

        // The floor under the player's feet turns to wood and is struck
        var feet = player.Position;
        var (fx, fy, fz) = ((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Y - Camera.EyeHeight - 0.5f), (int)MathF.Floor(feet.Z));
        SetCell(fx, fy, fz, Block("oak_log"));
        Assert.True(Strike(fx, fy, fz));

        Assert.True(Await(client, () => player.Effects.IsActive(burning), seconds: 10), "the player never caught fire");
    }
}
