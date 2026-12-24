using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Tests.Magic;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// The field forms over a loopback server with a caster and a watcher: a thrown singularity, a slam on the ground and a
/// held spray that glows hurt a mob on the server while the watcher is sent their bodies in their own shapes; a bubble
/// slows the mob inside it and never its caster; a maw that finds nothing bites its own caster; a repeated spell falls
/// once more and never again, discovered once; and a pulse shatters the glass the world generated and leaves the glass a
/// player placed.
/// </summary>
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

    private void TickFor(double seconds)
    {
        for (var t = 0.0; t < seconds; t += 0.02) Tick(0.02);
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

    private Mob SlimeAhead(ServerPlayer player, float ahead)
    {
        var eye = player.Position;
        Assert.True(_world.SpawnEntity("slime", new Vector3(eye.X + ahead, _floorY + 1f, eye.Z), SlimeSize.Max));
        return Assert.Single(_world.Slimes);
    }

    private static Vector3 AimAt(ServerPlayer player, Mob mob) => mob.Position + new Vector3(0f, 0.4f, 0f) - player.Position;

    // Casts a thrown form at a slime once and waits for it to be hurt and for the watcher to be shown `shape`
    private void ThrownFormHurtsAndIsShown(string circle, SpellBodyShape shape, float ahead)
    {
        using var watcher = Connect("Watcher");
        var (client, player) = Mage(circle);
        var slime = SlimeAhead(player, ahead);
        var health = slime.Health;
        Cast(client, player.Position, AimAt(player, slime));
        TickUntil(() => _shapes[watcher].Contains(shape), $"the watcher was never shown the {shape}");
        TickUntil(() => slime.Health < health || slime.IsDead, $"the {shape} never hurt the slime");
    }

    [Fact]
    public void AThrownSingularityHurtsAMobAndTheWatcherIsShownIt() =>
        ThrownFormHurtsAndIsShown("void:_,_,_,_", SpellBodyShape.Singularity, 4f);

    [Fact]
    public void AGroundSlamHurtsAMobAndTheWatcherIsShownItsRing() =>
        ThrownFormHurtsAndIsShown("gravity:_,_,_,_", SpellBodyShape.Slam, 4f);

    [Fact]
    public void AHeldGlowingSprayHurtsAMobAndLeavesMotesTheWatcherIsShown()
    {
        using var watcher = Connect("Watcher");
        var (client, player) = Mage("fire:light,_,_,_");
        var slime = SlimeAhead(player, 2.5f);
        var health = slime.Health;
        var sw = Stopwatch.StartNew();
        while (!((slime.Health < health || slime.IsDead) && _shapes[watcher].Contains(SpellBodyShape.Mote)) && sw.Elapsed.TotalSeconds < 60)
        {
            if (!slime.IsDead) Cast(client, player.Position, AimAt(player, slime));
            Tick(0.02);
        }
        Assert.True(slime.Health < health || slime.IsDead, "the spray never hurt the slime");
        Assert.Contains(SpellBodyShape.Mote, _shapes[watcher]);
        // Glow blinds what it hits
        Assert.True(slime.IsDead || slime.IsBlinded);
    }

    [Fact]
    public void ABubbleSlowsTheMobInsideAndNeverItsCaster()
    {
        var (client, player) = Mage("time:_,_,_,_");
        var slime = SlimeAhead(player, 3f);
        Assert.True(StatusEffectRegistry.TryGet(FieldFormsConfig.BubbleEffect, out var slowed));
        Cast(client, player.Position, AimAt(player, slime));
        TickUntil(() => slime.Effects.IsActive(slowed!), "the mob in the bubble was never slowed");
        Assert.Contains(_world.Circles.Bodies, b => b is BubbleBody);
        Assert.False(player.Effects.IsActive(slowed!));
    }

    [Fact]
    public void AMawThatFindsNothingBitesItsOwnCaster()
    {
        var (client, player) = Mage("hunger:_,_,_,_");
        var health = player.Context.Health!.Health;
        // Up into the empty sky: no mob and no plant to eat
        Cast(client, player.Position, Vector3.Normalize(new Vector3(0.3f, 1f, 0f)));
        TickUntil(() => _world.Circles.Bodies.Any(b => b is MawBody), "no maw was cast");
        TickUntil(() => player.Context.Health!.Health < health, "the starved maw never bit its caster");
    }

    [Fact]
    public void ARepeatedBoulderFallsOnceMoreAndNeverAgainAndIsDiscoveredOnce()
    {
        var (client, player) = Mage("earth:time,_,_,_");
        var boulders = new HashSet<int>();
        Cast(client, player.Position, Vector3.Normalize(new Vector3(1f, -0.2f, 0f)));
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < 30 && (boulders.Count < 2 || _world.Circles.Bodies.Count > 0))
        {
            foreach (var body in _world.Circles.Bodies)
                if (body is BoulderBody) boulders.Add(body.Id);
            Tick(0.02);
        }
        TickFor(2.0);
        foreach (var body in _world.Circles.Bodies)
            if (body is BoulderBody) boulders.Add(body.Id);
        // The cast and its one echo (time carries repeat 1), and nothing after
        Assert.Equal(2, boulders.Count);
        Assert.Single(_discoveries);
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
