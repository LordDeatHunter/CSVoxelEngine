using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// Mounts over a loopback server: a stranger's click and one from out of reach seat nobody, the owner's seats it on its
/// saddled camel, its states on the seat move the camel while a faster one is refused, every other client is told who
/// rides which mount and where, a player in the owner's group rides it like the owner, and a dismount stands the rider
/// beside the camel on free ground.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MountServerTests : IDisposable
{
    private readonly World _world;
    private readonly GameServer _server;
    private readonly Dictionary<NetworkClient, List<NetEntity>> _entities = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<NetworkClient, GroupStateData> _groups = new(ReferenceEqualityComparer.Instance);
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
                if (message == NetMessage.GroupState) _groups[client] = GroupNetCodec.ReadState(reader);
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

    private static void State(NetworkClient client, Vector3 eye, NetPlayerFlags flags = NetPlayerFlags.None,
        float mountStamina = float.NaN, bool exhausted = false) =>
        Send(client, NetMessage.PlayerState, w =>
        {
            w.Write(eye);
            w.Write(-90f);
            w.Write(0f);
            w.Write((byte)flags);
            w.Write(0);
            w.Write((byte)0);
            w.Write(mountStamina);
            w.Write((byte)(exhausted ? 1 : 0));
            // No hook out, no glider open
            w.Write((byte)0);
            w.Write((byte)0);
        });

    [Fact]
    public void AnOperatorSummonsTheirOwnAnimalsFromPlayAndFromAfarAndNobodyElses()
    {
        var ana = Connect("Ana");
        var owner = PlayerOf(ana);
        var near = CamelOf(owner);
        var far = CamelOf(owner);
        var bos = CamelOf(owner);
        bos.Tame("Bo");

        void Summon() => Send(ana, NetMessage.ChatSend, w => w.Write("/tamed summon"));
        float Gap(Animal animal) => Vector3.Distance(animal.Position, owner.Position);

        // Refused to anybody who is no operator
        var before = near.Position + new Vector3(9f, 0f, 0f);
        near.TeleportTo(before);
        Summon();
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.True(Vector3.Distance(before, near.Position) < 2f, "a player who is no operator summoned a camel");

        // One goes far out of everybody's play, where it is set aside
        far.TeleportTo(far.Position + new Vector3(4000f, 0f, 0f));
        TickUntil(() => !_world.Wildlife.Contains(far), "the far camel was never set aside");

        _server.Operators.Add("Ana");
        var othersAt = bos.Position;
        Summon();
        TickUntil(() => Gap(near) < 6f, "the camel in play never came");
        TickUntil(() => _world.Wildlife.Count(a => a.Bond is { } b && b.IsOwnedBy("Ana") && Gap(a) < 6f) == 2,
            "the camel set aside never came");
        Assert.True(Vector3.Distance(othersAt, bos.Position) < 2f, "somebody else's camel came");
    }

    // A tamed camel of Ana's under one saddle, a few blocks from her, once its chunk is in
    private Animal CamelOf(ServerPlayer owner)
    {
        var feetY = MathF.Floor(owner.Position.Y - Camera.EyeHeight);
        var at = new Vector3(MathF.Floor(owner.Position.X) + 4.5f, feetY, MathF.Floor(owner.Position.Z) + 0.5f);
        var chunks = _world.GetChunkManager();
        TickUntil(() => chunks.ChunkAt((int)at.X, (int)at.Y - 1, (int)at.Z) != null, "the camel's chunk never loaded");
        Assert.True(_world.SpawnEntity(Deer.CamelName, at));
        var camel = _world.Mobs.OfType<Animal>().Last(m => m.Type.Name == Deer.CamelName);
        camel.Tame(owner.Name);
        camel.Bond!.Saddles = 1;
        return camel;
    }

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
        camel.Bond!.Saddles = 1;
        var near = camel.Position + new Vector3(-3f, 0.6f, 0f);
        boPlayer.Position = near + new Vector3(0f, 0f, 2f);

        // A stranger's click, and the owner's from out of reach, seat nobody
        ClickAt(bo, boPlayer, camel, near);
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.False(camel.IsRidden);
        ClickAt(ana, anaPlayer, camel, camel.Position + new Vector3(-TamingConfig.MountReachBlocks - 4f, 0.6f, 0f));
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.False(camel.IsRidden);

        // Nor does the owner's in reach while it already sits somewhere else (a minecart)
        anaPlayer.Riding = true;
        ClickAt(ana, anaPlayer, camel, camel.Position + new Vector3(-3f, 0.6f, 0f));
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.False(camel.IsRidden);
        anaPlayer.Riding = false;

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

    [Fact]
    public void TwoRidersShareACamelOnlyTheFrontOneSteersAndEitherGetsOffAlone()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var camel = CamelOf(anaPlayer);
        var spec = camel.Type.Mount!;
        var side = camel.Position + new Vector3(-3f, 0.6f, 0f);

        // Bo may not sit behind an empty camel; once Ana sits in front, Bo takes the seat behind her
        ClickAt(bo, boPlayer, camel, side + new Vector3(0f, 0f, 1f));
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.False(camel.IsRidden);
        ClickAt(ana, anaPlayer, camel, side);
        TickUntil(() => camel.IsDriven, "Ana's click never seated her");
        Assert.Equal(0, camel.Bond!.SeatOf(anaPlayer.Id));
        // Ana's client reports from her seat as a client does, while she sits still
        var still = MountMotion.SeatEye(camel.Type.Mount!, 0, camel.Feet, camel.Facing);
        State(ana, still);
        ClickAt(bo, boPlayer, camel, side + new Vector3(0f, 0f, 1f));
        TickUntil(() =>
        {
            State(ana, still);
            return camel.Bond.SeatOf(boPlayer.Id) == 1;
        }, "Bo's click never seated him behind Ana");
        Assert.True(boPlayer.Riding);
        TickUntil(() => { State(ana, still); return _entities[ana].Any(e => e.Bond.RiderAt(0) == anaPlayer.Id && e.Bond.RiderAt(1) == boPlayer.Id); },
            "the clients were never told who sits where");

        // Bo's states move nothing: he is held on his seat; Ana's move the camel, and Bo with it
        var start = camel.Feet;
        for (var i = 1; i <= 10; i++)
        {
            State(bo, boPlayer.Position + new Vector3(0f, 0f, 0.8f * i));
            State(ana, still);
            Tick(0.1);
        }
        Assert.True(Vector3.Distance(camel.Feet, start) < 0.05f, $"the rear rider moved the camel to {camel.Feet}");
        Assert.True(Vector3.Distance(boPlayer.Position, MountMotion.SeatEye(spec, 1, camel.Feet, camel.Facing)) < 0.01f);
        var seat = MountMotion.SeatEye(spec, 0, camel.Feet, camel.Facing);
        for (var i = 1; i <= 10; i++)
        {
            State(ana, seat + new Vector3(0.8f * i, 0f, 0f));
            State(bo, boPlayer.Position);
            Tick(0.1);
        }
        Assert.True(camel.Feet.X > start.X + 4f, $"the front rider did not move the camel ({camel.Feet})");
        State(bo, boPlayer.Position);
        Tick(0.1);
        Assert.True(Vector3.Distance(boPlayer.Position, MountMotion.SeatEye(spec, 1, camel.Feet, camel.Facing)) < 0.01f,
            "the rear rider did not go along");

        // Ana gets off: Bo stays behind, steering nothing, and the camel stands
        Intent(ana, WorldIntent.Dismount(anaPlayer.Position, Vector3.UnitX));
        TickUntil(() => !anaPlayer.Riding, "Ana's dismount never took her off");
        Assert.Equal(1, camel.Bond.SeatOf(boPlayer.Id));
        Assert.False(camel.IsDriven);
        // It comes to a stop from the pace it had under her first
        for (var i = 0; i < 20; i++)
        {
            State(bo, boPlayer.Position);
            Tick(0.1);
        }
        var left = camel.Feet;
        for (var i = 1; i <= 10; i++)
        {
            State(bo, boPlayer.Position + new Vector3(0.8f * i, 0f, 0f));
            Tick(0.1);
        }
        Assert.True(Vector3.Distance(camel.Feet with { Y = 0f }, left with { Y = 0f }) < 0.3f,
            $"the rear rider steered the camel to {camel.Feet}");

        // Bo gets off on his own
        Intent(bo, WorldIntent.Dismount(boPlayer.Position, Vector3.UnitX));
        TickUntil(() => !camel.IsRidden, "Bo's dismount never took him off");
        Assert.False(boPlayer.Riding);
    }

    [Fact]
    public void APlayerInTheOwnersGroupSteersTheirMountEvenWhileTheOwnerIsAway()
    {
        var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var camel = CamelOf(anaPlayer);
        var side = camel.Position + new Vector3(-3f, 0.6f, 0f);

        Send(ana, NetMessage.GroupAction, w => GroupNetCodec.WriteAction(w, NetGroupAction.Create));
        TickUntil(() => _groups.GetValueOrDefault(ana)?.Code != null, "Ana never got a group code");
        Send(bo, NetMessage.GroupAction, w => GroupNetCodec.WriteAction(w, NetGroupAction.Join, _groups[ana].Code!));
        TickUntil(() => _groups.GetValueOrDefault(bo)?.Includes("Ana") == true, "Bo never joined");
        ana.Dispose();
        _entities.Remove(ana);
        TickUntil(() => !_server.TryGetPlayer(anaPlayer.Id, out _), "Ana never left");

        // Bo's client can tell the camel is his group's although Ana is away
        TickUntil(() => _entities[bo].Any(e => e.Bond.OwnerName == "Ana"), "Bo's client was never told whose camel it is");
        Assert.True(_groups[bo].Includes(_entities[bo].Single(e => e.Bond.Flags != 0).Bond.OwnerName!));

        ClickAt(bo, boPlayer, camel, side);
        TickUntil(() => camel.IsDriven, "Bo's click never seated him in front");
        Assert.Equal(0, camel.Bond!.SeatOf(boPlayer.Id));
    }

    [Fact]
    public void ACrouchedClickTakesTheSaddleOffWhateverIsInHandAndNeverWhileRidden()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var camel = CamelOf(anaPlayer);
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var saddle = ContentRegistry.RequireItem(MountItems.SaddleItem).Id;
        Assert.True(anaPlayer.Inventory.Add(dirt, 5));
        Assert.Equal(dirt, anaPlayer.Inventory.SelectedBlockId);
        var side = camel.Position + new Vector3(-3f, 0.6f, 0f);

        // A stranger's crouched click takes nothing
        State(bo, side + new Vector3(0f, 0f, 1f), NetPlayerFlags.Sneaking);
        Tick(0.05);
        ClickAt(bo, boPlayer, camel, side + new Vector3(0f, 0f, 1f));
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.True(camel.IsSaddled);

        // Ana's, with dirt in hand, takes the saddle into her pack, and places no dirt
        anaPlayer.Position = side;
        State(ana, side, NetPlayerFlags.Sneaking);
        Tick(0.05);
        ClickAt(ana, anaPlayer, camel, side);
        TickUntil(() => !camel.IsSaddled, "the crouched click never took the saddle off");
        for (var i = 0; i < 10; i++) Tick(0.02);
        Assert.Equal(1, anaPlayer.Inventory.CountFor(saddle));
        Assert.Equal(5, anaPlayer.Inventory.CountFor(dirt));

        // Not while somebody sits on it
        camel.Bond!.Saddles = 1;
        camel.Bond.Seat(0, boPlayer.Id);
        State(ana, side, NetPlayerFlags.Sneaking);
        Tick(0.05);
        ClickAt(ana, anaPlayer, camel, side);
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.True(camel.IsSaddled);
    }

    [Fact]
    public void ACrouchedClickTellsABarePetToStayAndEveryoneSeesItSettle()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var camel = CamelOf(anaPlayer);
        camel.Bond!.Saddles = 0;
        camel.Bond.Staying = false;
        bool Shown(NetworkClient client) => _entities[client].Any(e =>
            e.Kind == NetEntityKind.Camel && (e.Bond.Flags & TameBond.SettledBit) != 0);
        var side = camel.Position + new Vector3(-3f, 0.6f, 0f);

        anaPlayer.Position = side;
        State(ana, side, NetPlayerFlags.Sneaking);
        Tick(0.05);
        ClickAt(ana, anaPlayer, camel, side);
        TickUntil(() => camel.Bond.Staying, "the crouched click never told the camel to stay");
        TickUntil(() => Shown(ana) && Shown(bo), "a client never saw the camel settle");
    }

    [Fact]
    public void TheFrontRidersStaminaReachesTheServerAndEveryClient()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var camel = CamelOf(anaPlayer);
        ClickAt(ana, anaPlayer, camel, camel.Position + new Vector3(-3f, 0.6f, 0f));
        TickUntil(() => camel.IsDriven, "Ana's click never seated her");

        // The front rider's client simulates the ride: its report is the server's value, and the server's goes to Bo
        State(ana, anaPlayer.Position, mountStamina: 0.4f, exhausted: true);
        TickUntil(() => camel.Stamina!.IsExhausted, "the server never took the rider's stamina");
        Assert.Equal(0.4f, camel.Stamina!.Fraction, 3);
        TickUntil(() => _entities[bo].Any(e => e.Bond.RiderId == anaPlayer.Id
                                               && (e.Bond.Flags & TameBond.ExhaustedBit) != 0
                                               && MathF.Abs(e.Bond.Stamina - camel.Stamina.Fraction) < 1e-3f),
            "Bo never saw the camel's stamina");
        var entry = _entities[bo].First(e => e.Bond.RiderId == anaPlayer.Id);
        var mirror = Assert.IsAssignableFrom<Animal>(
            new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require))
                .Spawn(Deer.CamelName, camel.Position, spawnIn: false));
        mirror.MirrorBond(entry.Bond);
        Assert.Equal(camel.Stamina.Fraction, mirror.Stamina!.Fraction, 3);
        Assert.True(mirror.Stamina.IsExhausted);

        // A rider who does not steer reports nothing that counts
        State(bo, PlayerOf(bo).Position, mountStamina: 1f);
        for (var i = 0; i < 10; i++) Tick(0.02);
        Assert.Equal(0.4f, camel.Stamina.Fraction, 1);
    }
}
