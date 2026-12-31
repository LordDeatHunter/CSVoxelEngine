using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Content.Quests;
using VoxelEngine.Entities.Dinosaurs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Riding;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>Mounts over a loopback server.</summary>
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

    // A tamed camel of Ana's under one saddle, a few blocks from her, once its chunk is in
    private Animal CamelOf(ServerPlayer owner)
    {
        var camel = WildCamelNear(owner);
        camel.Tame(owner.Name);
        camel.Bond!.Saddles = 1;
        return camel;
    }

    private Animal WildCamelNear(ServerPlayer owner)
    {
        var feetY = MathF.Floor(owner.Position.Y - Camera.EyeHeight);
        var at = new Vector3(MathF.Floor(owner.Position.X) + 4.5f, feetY, MathF.Floor(owner.Position.Z) + 0.5f);
        var chunks = _world.GetChunkManager();
        TickUntil(() => chunks.ChunkAt((int)at.X, (int)at.Y - 1, (int)at.Z) != null, "the camel's chunk never loaded");
        Assert.True(_world.Director.SpawnEntity(Deer.CamelName, at));
        return _world.Mobs.OfType<Animal>().Last(m => m.Type.Name == Deer.CamelName);
    }

    // The player stood a little from the camel, looking at its middle; the click it sends
    private static void ClickAt(NetworkClient client, ServerPlayer player, Animal camel, Vector3 eye)
    {
        player.Position = eye;
        Intent(client, WorldIntent.Use(eye, Vector3.Normalize(camel.Position - eye), null));
    }

    [Fact]
    public void TheChestsOfAMountAreItsOwnersAndSpillTheirLoadOnceAndItsRamSparesPlayersAndPets()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var (anaPlayer, boPlayer) = (PlayerOf(ana), PlayerOf(bo));
        var feetY = MathF.Floor(anaPlayer.Position.Y - Camera.EyeHeight);
        var at = new Vector3(MathF.Floor(anaPlayer.Position.X) + 6.5f, feetY, MathF.Floor(anaPlayer.Position.Z) + 0.5f);
        var chunks = _world.GetChunkManager();
        TickUntil(() => chunks.ChunkAt((int)at.X, (int)at.Y - 1, (int)at.Z) != null, "the mount's chunk never loaded");
        Animal Put(string name, Vector3 feet)
        {
            Assert.True(_world.Director.SpawnEntity(name, feet));
            return _world.Mobs.OfType<Animal>().Last(m => m.Type.Name == name);
        }
        var mount = Put(Triceratops.EntityName, at);
        mount.Tame("Ana");
        mount.Bond!.Saddles = 1;
        mount.Bond.Chests = new ChestState(mount.Type.Mount!.Chests!.Slots);
        var target = ChestTarget.OfMount(mount.Bond.ChestId);
        var hide = ContentRegistry.RequireItem("hide").Id;

        // Ana's open is granted, a stranger's is not
        anaPlayer.Position = mount.Position + new Vector3(-3f, 0.6f, 0f);
        boPlayer.Position = mount.Position + new Vector3(-3f, 0.6f, 2f);
        Send(ana, NetMessage.ChestOpen, w => ChestNetCodec.WriteOpen(w, target));
        Send(bo, NetMessage.ChestOpen, w => ChestNetCodec.WriteOpen(w, target));
        TickUntil(() => anaPlayer.OpenChest != null, "the owner's chests never opened");
        for (var i = 0; i < 20; i++) Tick(0.02);
        Assert.Null(boPlayer.OpenChest);

        anaPlayer.Inventory.Add(hide, 20);
        Send(ana, NetMessage.ChestMove, w => ChestNetCodec.WriteMove(w, ChestMove.DepositStack(hide, 0)));
        TickUntil(() => !mount.Bond.Chests.IsEmpty, "the hides never went in");
        Assert.Equal(0, anaPlayer.Inventory.CountFor(hide));

        // Ridden, it rams the wild animal before it, and neither the player nor the pet beside that one
        var ahead = mount.FacingDirection;
        var side = new Vector3(-ahead.Z, 0f, ahead.X);
        var wild = Put(Deer.CowName, mount.Feet + ahead * 3f);
        var pet = Put(Deer.CowName, mount.Feet + ahead * 3f + side * 0.8f);
        pet.Tame("Bo");
        ClickAt(ana, anaPlayer, mount, mount.Position - ahead * 3f + new Vector3(0f, 0.6f, 0f));
        TickUntil(() => mount.IsRidden, "the owner's click never seated it");
        boPlayer.Position = mount.Feet + ahead * 3f - side * 0.8f + new Vector3(0f, Camera.EyeHeight, 0f);
        var health = boPlayer.Health;
        Intent(ana, WorldIntent.MountRam(anaPlayer.Position, ahead));
        TickUntil(() => wild.IsDying || wild.Health < wild.MaxHealth, "the ram struck nothing");
        for (var i = 0; i < 10; i++) Tick(0.02);
        Assert.Equal(pet.MaxHealth, pet.Health);
        Assert.Equal(health, boPlayer.Health);

        // It dies with the screen open: the load lies there once, and nothing comes out of the screen after it
        Intent(ana, WorldIntent.Dismount(anaPlayer.Position, ahead));
        TickUntil(() => !mount.IsRidden, "the dismount never unseated the rider");
        anaPlayer.Position = boPlayer.Position = mount.Position + new Vector3(0f, 0.6f, 60f);
        mount.TakeDamage(mount.MaxHealth * 10);
        Send(ana, NetMessage.ChestMove, w => ChestNetCodec.WriteMove(w, ChestMove.Withdraw(0, 20)));
        TickUntil(() => !_world.Mobs.Contains(mount), "the dead mount never went");
        Assert.Equal(0, anaPlayer.Inventory.CountFor(hide));
        Assert.InRange(_world.Drops.CountOf(hide), 20, 20 + 6);
        Assert.Equal(1, _world.Drops.CountOf(mount.Type.Mount.Chests.Item));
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
        Assert.True(_world.Director.SpawnEntity(Deer.CamelName, at));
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
    public void TheServerCountsATameAndARideOnceForWhoeverDidIt()
    {
        using var ana = Connect("Ana");
        using var bo = Connect("Bo");
        var anaPlayer = PlayerOf(ana);
        var boPlayer = PlayerOf(bo);
        var (tame, ride) = (Asking(QuestRequirementKind.Tame), Asking(QuestRequirementKind.Ride));
        foreach (var log in new[] { anaPlayer.Quests, boPlayer.Quests })
        foreach (var parent in tame.Quest.Parents.Concat(ride.Quest.Parents).Select(p => QuestRegistry.Book.Quests[p]).Where(p => p != tame.Quest))
            log.ForceComplete(parent);
        var camel = WildCamelNear(anaPlayer);
        var date = ContentRegistry.RequireItem("date").Id;
        for (var i = 0; i < 60; i++) Assert.True(anaPlayer.Inventory.AddToHand(date));
        var near = new Vector3(-3f, 0.6f, 0f);

        TickUntil(() =>
        {
            if (!camel.IsTamed) ClickAt(ana, anaPlayer, camel, camel.Position + near);
            return camel.IsTamed;
        }, "no date ever tamed the camel");
        Assert.True(anaPlayer.Quests.IsComplete(tame.Quest));
        Assert.False(boPlayer.Quests.IsComplete(tame.Quest));

        Assert.Equal(0, anaPlayer.Quests.ProgressOf(ride.Quest, ride.Index));

        // Clicks still under way feed it, which is neither a tame nor a ride
        for (var i = 0; i < 20; i++) Tick(0.02);
        anaPlayer.Inventory.RemoveAll(date);
        camel.Bond!.Saddles = 1;
        ClickAt(ana, anaPlayer, camel, camel.Position + near);
        TickUntil(() => camel.IsRidden, "the owner's click never seated it");
        Assert.Equal(1, anaPlayer.Quests.ProgressOf(ride.Quest, ride.Index));
        Assert.Equal(0, boPlayer.Quests.ProgressOf(ride.Quest, ride.Index));
    }

    // The shipped quest that asks for any animal's tame or ride, and where in its list
    private static (QuestType Quest, int Index) Asking(QuestRequirementKind kind) =>
        QuestRegistry.Book.Quests.SelectMany(q => q.Requirements.Select((r, i) => (Quest: q, Index: i, r)))
            .Where(x => x.r.Kind == kind && x.r.Entity == null).Select(x => (x.Quest, x.Index)).First();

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
}
