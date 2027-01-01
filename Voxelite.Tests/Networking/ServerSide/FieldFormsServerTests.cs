using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Tests.Magic;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The field forms over a loopback server with a caster and a watcher.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FieldFormsServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly int _floorY;
    private readonly Dictionary<NetworkClient, HashSet<SpellBodyShape>> _shapes = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _discoveries = [];

    public FieldFormsServerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        var spawn = SpawnOverrides.SpawnPosition();
        _floorY = (int)MathF.Floor(spawn.Y - Camera.EyeHeight) - 1;
        var source = new FlatWorldSource(int.MinValue, int.MaxValue, int.MinValue, int.MaxValue, _floorY,
            Stone, Biome.Forest, warmth: 0.5f, wetness: 0.5f);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true, worldSource: source);
        _server = new GameServer(_world, "Test World", WorldSeed.Default, 0);
        _server.Start();
    }

    public void Dispose()
    {
        foreach (var client in _shapes.Keys) client.Dispose();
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

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    private static ushort Glass => ContentRegistry.RequireBlock("glass").Id;

    private NetworkClient Connect(string name)
    {
        var client = new NetworkClient(new ServerAddress("127.0.0.1", _server.BoundPort), name, 30.0);
        new Thread(client.Connect) { IsBackground = true, Name = "test-connect" }.Start();
        var sw = Stopwatch.StartNew();
        while (client.Status == NetworkStatus.Connecting && sw.Elapsed.TotalSeconds < 30)
        {
            _server.Pump(0.01);
            Thread.Sleep(5);
        }
        Assert.Equal(NetworkStatus.Handshaken, client.Status);
        _shapes[client] = [];
        return client;
    }

    private void Tick(double dt)
    {
        _world.Update(dt, null);
        _server.Pump(dt);
        Thread.Sleep(2);
        var views = new List<SpellBodyView>();
        foreach (var (client, shapes) in _shapes)
            while (client.Inbound.TryDequeue(out var payload))
            {
                using var reader = new PacketReader(payload);
                switch (reader.Message)
                {
                    case NetMessage.SpellBodies:
                        SpellBodiesCodec.Read(reader, views);
                        foreach (var view in views) shapes.Add(view.Shape);
                        break;
                    case NetMessage.SpellDiscovered:
                        _discoveries.Add(reader.ReadString());
                        break;
                }
            }
    }

    private void TickUntil(Func<bool> done, string what, double seconds = 60)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < seconds) Tick(0.02);
        Assert.True(done(), what);
    }

    private ServerPlayer PlayerOf(NetworkClient client)
    {
        Assert.True(_server.TryGetPlayer(client.Server!.Value.PlayerId, out var player));
        return player;
    }

    // A joined player holding a crystal staff with `circle` bound in slot 0, the floor under it loaded
    private (NetworkClient Client, ServerPlayer Player) Mage(string circle)
    {
        var client = Connect("Mage");
        var player = PlayerOf(client);
        StaffFixture.Hold(player.Inventory, "crystal_staff", out _, out _);
        Assert.True(SpellCircle.TryParse(circle, out var parsed), circle);
        Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(player.Inventory, 0, parsed, creative: true));
        var feet = player.Position;
        TickUntil(() => _world.GetChunkManager().GetBlockGlobal((int)MathF.Floor(feet.X), _floorY, (int)MathF.Floor(feet.Z)) == Stone,
            "the floor under the mage loaded");
        return (client, player);
    }

    private int _seq;

    private void Cast(NetworkClient client, Vector3 eye, Vector3 aim)
    {
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, ++_seq, WorldIntent.Cast(eye, Vector3.Normalize(aim), 0));
        client.Send(writer.ToArray());
    }

    [Fact]
    public void APulseShattersGeneratedGlassAndLeavesGlassAPlayerPlaced()
    {
        var (client, player) = Mage("echo:_,_,_,_");
        var eye = player.Position;
        var y = (int)MathF.Floor(eye.Y);
        var chunks = _world.GetChunkManager();
        var generated = ((int)MathF.Floor(eye.X) + 3, y, (int)MathF.Floor(eye.Z));
        var placed = ((int)MathF.Floor(eye.X) + 5, y, (int)MathF.Floor(eye.Z));
        foreach (var (x, cy, z) in new[] { generated, placed })
        {
            var chunk = chunks.ChunkAt(x, cy, z)!;
            chunk.SetBlockRaw(x & Chunk.SizeMask, cy & Chunk.SizeMask, z & Chunk.SizeMask, Glass, 0);
        }
        chunks.MarkPlayerPlaced(placed.Item1, placed.Item2, placed.Item3);

        // Along the row, a little off its middle, so the ring's rim crosses both cells
        Cast(client, eye, Vector3.Normalize(new Vector3(1f, 0f, 0.0f)));
        TickUntil(() => chunks.GetBlockGlobal(generated.Item1, generated.Item2, generated.Item3) != Glass,
            "the pulse never shattered the generated glass");
        TickUntil(() => _world.Circles.Bodies.Count == 0, "the pulse never ended");
        Assert.Equal(Glass, chunks.GetBlockGlobal(placed.Item1, placed.Item2, placed.Item3));
    }
}
