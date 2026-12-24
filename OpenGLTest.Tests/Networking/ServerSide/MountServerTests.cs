using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Mounts over a loopback server: a stranger's click and one from out of reach seat nobody, the owner's seats it on its
/// saddled camel, its states on the seat move the camel while a faster one is refused, every other client is told who
/// rides which mount and where, and a dismount stands the rider beside the camel on free ground.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MountServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, List<NetEntity>> _entities = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NetworkClient, int> _corrections = new(ReferenceEqualityComparer.Instance);

    public MountServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        var floorY = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, floorY,
            ContentRegistry.RequireBlock("stone").Id, Biome.Desert, warmth: 0.9f, wetness: 0.1f);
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
        _entities[client] = [];
        _corrections[client] = 0;
        return client;
    }

    private ServerPlayer PlayerOf(NetworkClient client)
    {
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return player;
    }

    private void Tick(double dt)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        foreach (var client in _entities.Keys)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                var message = reader.Message;
                if (message == NetMessage.PlayerCorrection) _corrections[client]++;
                if (message != NetMessage.EntityList) continue;
                var count = reader.ReadInt();
                var list = new List<NetEntity>(count);
                for (var i = 0; i < count; i++) list.Add(NetEntityCodec.Read(reader));
                _entities[client] = list;
            }
    }

    private void TickUntil(Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 15) Tick(0.02);
        Assert.True(done(), what);
    }

    private static void Send(NetworkClient client, NetMessage message, Action<PacketWriter> body)
    {
        using var writer = new PacketWriter(message);
        body(writer);
        client.Send(writer.ToArray());
    }

    private static int _seq = 100;

    private static void Intent(NetworkClient client, WorldIntent intent) =>
        Send(client, NetMessage.WorldIntent, w => WorldIntentCodec.Write(w, ++_seq, intent));

    private static void State(NetworkClient client, Vector3 eye) =>
        Send(client, NetMessage.PlayerState, w =>
        {
            w.Write(eye);
            w.Write(-90f);
            w.Write(0f);
            w.Write((byte)0);
            w.Write(0);
            w.Write((byte)0);
            w.Write((byte)0);
        });

    // The player stood a little from the camel, looking at its middle; the click it sends
    private static void ClickAt(NetworkClient client, ServerPlayer player, Animal camel, Vector3 eye)
    {
        player.Position = eye;
        Intent(client, WorldIntent.Use(eye, Vector3.Normalize(camel.Position - eye), null));
    }

    [Fact]
    public void OnlyTheOwnerInReachRidesAndEveryoneSeesTheRiderOnTheMount()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var feetY = MathF.Floor(anaPlayer.Position.Y - Camera.EyeHeight);
        var at = new Vector3(MathF.Floor(anaPlayer.Position.X) + 4.5f, feetY, MathF.Floor(anaPlayer.Position.Z) + 0.5f);
        var chunks = _world.GetChunkManager();
        TickUntil(() => chunks.ChunkAt((int)at.X, (int)at.Y - 1, (int)at.Z) != null, "the camel's chunk never loaded");
        Assert.True(_world.SpawnEntity(Deer.CamelName, at));
        var camel = _world.Mobs.OfType<Animal>().Single(m => m.Type.Name == Deer.CamelName);
        camel.Tame("Ana");
        camel.Bond!.Saddled = true;
        var near = camel.Position + new Vector3(-3f, 0.6f, 0f);
        boPlayer.Position = near + new Vector3(0f, 0f, 2f);

        // A stranger's click, and the owner's from out of reach, seat nobody
        ClickAt(bo, boPlayer, camel, near);
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.False(camel.IsRidden);
        ClickAt(ana, anaPlayer, camel, camel.Position + new Vector3(-TamingConfig.MountReachBlocks - 4f, 0.6f, 0f));
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.False(camel.IsRidden);

        // The owner in reach sits down
        ClickAt(ana, anaPlayer, camel, camel.Position + new Vector3(-3f, 0.6f, 0f));
        TickUntil(() => camel.IsRidden, "the owner's click never seated it");
        Assert.Equal(anaPlayer.Id, camel.Bond.RiderId);
        Assert.True(anaPlayer.Riding);

        // Its states from the seat move the camel; Bo is told who rides it and where
        var spec = camel.Type.Mount!;
        var eyeOver = new Vector3(0f, MountMotion.EyeOverFeet(spec), 0f);
        var seat = camel.Feet + eyeOver;
        for (var i = 1; i <= 10; i++)
        {
            State(ana, seat + new Vector3(0.8f * i, 0f, 0f));
            Tick(0.1);
        }
        Assert.True(camel.Feet.X > at.X + 4f, $"the camel did not move with its rider ({camel.Feet})");
        Assert.Equal(0, _corrections[ana]);
        TickUntil(() => _entities[bo].Any(e => e.Bond.RiderId == anaPlayer.Id
                                               && Vector3.Distance(e.Position, camel.Position) < 0.01f),
            $"Bo never saw Ana on the camel: {string.Join("; ", _entities[bo].Where(e => NetEntity.TryGetWildlife(e.Kind, out _)).Select(e => $"{e.Position} {e.Bond}"))} vs {camel.Position} rider {anaPlayer.Id}");
        Assert.True(Vector3.Distance(anaPlayer.Position, camel.Feet + eyeOver) < 0.01f);

        // A state far past the camel's pace is refused and the rider put back
        State(ana, anaPlayer.Position + new Vector3(30f, 0f, 0f));
        TickUntil(() => _corrections[ana] > 0, "an outrun state was never corrected");
        Assert.True(Vector3.Distance(anaPlayer.Position, camel.Feet + eyeOver) < 0.01f);

        // Getting off stands Ana beside the camel, clear of it
        Intent(ana, WorldIntent.Dismount(anaPlayer.Position, Vector3.UnitX));
        TickUntil(() => !camel.IsRidden, "the dismount never unseated the rider");
        Assert.False(anaPlayer.Riding);
        var body = new Vector3(PlayerPhysics.PlayerRadius, PlayerPhysics.PlayerHeight * 0.5f, PlayerPhysics.PlayerRadius);
        var center = anaPlayer.Position - new Vector3(0f, Camera.EyeHeight - body.Y, 0f);
        Assert.False(VoxelEngine.Chunks.BoxSweep.IsColliding(center, body, chunks));
        Assert.True(MathF.Abs(anaPlayer.Position.X - camel.Position.X) + MathF.Abs(anaPlayer.Position.Z - camel.Position.Z)
                    > camel.BodyHalfExtent);
    }
}
