using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Player.Scenes;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>
/// A Lost Garden as its players play it, on the authoritative side: a hand on a key gate spends a key of the ring, a fight
/// shuts its doorway, starts over once nobody is left in it and is won once, a finished floor's scene spares everyone inside
/// until it is over, and what was done survives a save and reaches a client.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenPlayTests
{
    private const float Step = 0.05f;

    private readonly List<Mob> _mobs = [];
    private readonly List<IMobTarget> _players = [];
    private readonly SceneStage _stage = new();
    private ChunkManager _chunks = null!;

    // A garden's authoritative side whose fights take their mobs from _mobs
    private GardenManager Gardens()
    {
        _chunks = new ChunkManager(null!);
        var gardens = new GardenManager(new TowerBlockWriter(_chunks, new FluidManager(), new LeafDecayManager(),
            new FallingBlockManager(), null), _stage);
        gardens.Scenes!.ShotOf = (site, floor) => GardenSceneShot.Of(site, floor, _chunks);
        gardens.Fights!.LivingMobs = () => _mobs;
        gardens.Fights.SpawnMob = (_, feet) =>
        {
            _mobs.Add(new StillMob(feet));
            return true;
        };
        return gardens;
    }

    private void Tick(GardenManager gardens)
    {
        _stage.Update(Step, _players);
        gardens.Update(Step, _players);
    }

    private void Run(GardenManager gardens, float seconds)
    {
        for (var t = 0f; t < seconds; t += Step) Tick(gardens);
    }

    private void RunUntil(GardenManager gardens, Func<bool> done, string what)
    {
        for (var t = 0f; t < 60f && !done(); t += Step) Tick(gardens);
        Assert.True(done(), what);
    }

    private static Vector3 StandIn(GardenSite site, GardenSpace space)
    {
        var (x, z) = site.ToWorld(space.Box.CenterU, space.Box.CenterV);
        return StubTarget.EyeAt(new Vector3(x + 0.5f, space.FloorY + 1f, z + 0.5f));
    }

    private StubTarget PlayerIn(GardenSite site, GardenSpace space)
    {
        var player = new StubTarget(StandIn(site, space));
        _players.Add(player);
        return player;
    }

    private static void FinishFloor(GardenRecord record, int floor)
    {
        foreach (var room in record.Site.Layout.RoomsOf(floor)) record.Progress.FinishRoom(room.Index);
    }

    [Fact]
    public void A_hand_on_a_key_gate_spends_a_key_and_without_one_leaves_it_shut() => TestGardens.WithKeysInTheOpen(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        var gate = site.Layout.Links.First(l => l.Kind == GardenGateKind.Key);
        var floor = site.Layout.Spaces[gate.A].Floor;
        var (u, y, v) = gate.GateCells.First();
        var (x, z) = site.ToWorld(u, v);

        Assert.Equal(GardenGateAnswer.NeedsKey, gardens.UseGate(x, y, z));
        Assert.False(record.Progress.HasOpened(gate.Index));

        var giver = site.Layout.RoomsOf(floor).First(r => r.Purpose == GardenRoomPurpose.Key);
        Assert.True(gardens.TakeKey(record, giver.Index));
        Assert.Equal(GardenGateAnswer.Unlocked, gardens.UseGate(x, y, z));
        Assert.True(record.Progress.HasOpened(gate.Index));
        Assert.Equal(0, record.Progress.KeysOn(floor));
        Assert.Equal(GardenGateAnswer.Opening, gardens.UseGate(x, y, z));
    });

    [Fact]
    public void A_floating_key_goes_to_whoever_comes_up_to_it_and_a_quiet_room_is_finished_by_walking_in() => TestGardens.WithKeysInTheOpen(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        var room = site.Layout.RoomsOf(1).First(r => r.Purpose == GardenRoomPurpose.Key);
        var player = PlayerIn(site, site.Layout.HubOf(1));
        Run(gardens, 1f);
        Assert.Equal(0, record.Progress.KeysOn(1));

        player.Eye = StandIn(site, room);
        Run(gardens, Step);
        Assert.Equal(1, record.Progress.KeysOn(1));
        Assert.True(record.Progress.IsFinished(room.Index));

        if (site.Layout.Spaces.FirstOrDefault(s => s.Purpose == GardenRoomPurpose.Rest) is not { } rest) return;
        player.Eye = StandIn(site, rest);
        Run(gardens, Step);
        Assert.True(record.Progress.IsFinished(rest.Index));
    });

    [Fact]
    public void A_fight_shuts_its_doorway_starts_over_when_everybody_left_and_is_won_once() => TestGardens.WithFirst(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        var room = site.Layout.RoomsOf(1).First(r => r.Purpose == GardenRoomPurpose.Fight);
        var vines = GardenGates.VineCells(GardenFights.DoorOf(site.Layout, room)).Select(c =>
        {
            var (x, z) = site.ToWorld(c.U, c.V);
            return (x, c.Y, z);
        }).ToList();
        StampedTree.LoadAround(_chunks, vines, 1);
        bool IsShut() => vines.TrueForAll(c => BlockType.IsSolid(_chunks.GetBlockGlobal(c.x, c.Y, c.z)));
        bool IsClear() => vines.TrueForAll(c => _chunks.GetBlockGlobal(c.x, c.Y, c.z) == BlockType.Air);

        // Flying over it starts nothing, standing in it does
        var player = PlayerIn(site, room);
        player.IsFlying = true;
        Run(gardens, 1f);
        Assert.Equal(0, gardens.Fights!.RunningCount);
        player.IsFlying = false;
        RunUntil(gardens, () => _mobs.Count > 0, "no fight started");
        Assert.True(IsShut());
        Assert.True(gardens.Fights.Owns(_mobs[0]));

        // Nobody living is left in it: the mobs fade, the vines fall and nothing is won
        player.IsDead = true;
        RunUntil(gardens, () => gardens.Fights.RunningCount == 0 && IsClear(), "the fight never let go");
        Assert.All(_mobs, mob => Assert.True(mob.IsDying));
        Assert.False(record.Progress.IsFinished(room.Index));

        // Back again it starts from its first wave, and is won by beating them all
        player.IsDead = false;
        _mobs.Clear();
        RunUntil(gardens, () =>
        {
            foreach (var mob in _mobs) mob.BeginDying();
            return record.Progress.IsFinished(room.Index);
        }, "the fight was never won");
        Assert.True(_mobs.Count > 1, "one blow won the fight");

        var sent = _mobs.Count;
        RunUntil(gardens, IsClear, "the vines outlived the fight");
        Run(gardens, 15f);
        Assert.Equal((0, sent), (gardens.Fights.RunningCount, _mobs.Count));
    });

    [Fact]
    public void A_scene_spares_everyone_inside_until_it_is_over_and_opens_the_gate() => TestGardens.WithFirst(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        var gate = site.Layout.SymbolGateOf(1);
        var hub = site.Layout.HubOf(1);
        StubTarget patient = PlayerIn(site, hub), hasty = PlayerIn(site, hub), fallen = PlayerIn(site, hub);
        var outside = new StubTarget(new Vector3(site.CenterX, site.TopY + 40f, site.CenterZ));
        _players.Add(outside);
        var told = new List<(IMobTarget Player, bool Playing)>();
        _stage.Watching += (player, shots) => told.Add((player, shots.Count > 0));

        FinishFloor(record, 1);
        RunUntil(gardens, () => patient.InScene, "no scene began");
        Assert.True(hasty.InScene && fallen.InScene && !outside.InScene);
        Assert.False(record.Progress.HasOpened(gate.Index));
        Assert.False(MobTargets.Notices(patient, patient.Eye, 10f));

        // One leaves it, one is lost to it, and neither ends it for the third
        _stage.Skip(hasty);
        fallen.IsDead = true;
        Run(gardens, 2f * Step);
        Assert.True(patient.InScene && !hasty.InScene && !fallen.InScene);

        RunUntil(gardens, () => !patient.InScene, "the scene never ended");
        Assert.True(record.Progress.HasOpened(gate.Index));
        // Everyone who was taken was given back, once, and nobody is taken again
        Run(gardens, 10f);
        foreach (var player in new[] { patient, hasty, fallen })
            Assert.Equal(new[] { true, false }, told.Where(t => t.Player == player).Select(t => t.Playing));
        Assert.DoesNotContain(told, t => t.Player == outside);
    });

    [Fact]
    public void A_floor_finished_with_nobody_inside_opens_without_a_scene() => TestGardens.WithFirst(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        _stage.Watching += (_, _) => Assert.Fail("a scene for nobody");
        FinishFloor(record, 1);
        RunUntil(gardens, () => record.Progress.HasOpened(site.Layout.SymbolGateOf(1).Index), "the gate stayed shut");
    });

    [Fact]
    public void A_save_and_a_client_keep_what_was_done() => TestGardens.WithKeysInTheOpen(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        FinishFloor(record, 1);
        Assert.True(record.Progress.TryOpenSymbolGate(1));
        foreach (var room in site.Layout.RoomsOf(1).Where(r => r.GivesKey)) Assert.True(gardens.TakeKey(record, room.Index));
        Assert.True(gardens.TakeKey(record, site.Layout.RoomsOf(2).First(r => r.Purpose == GardenRoomPurpose.Key).Index));

        var reloaded = Gardens();
        Assert.Equal(0, reloaded.Restore(gardens.Capture()));
        AssertSame(reloaded.Track(site));
        Assert.False(reloaded.IsConquered(site.Key));

        var client = new GardenManager(null);
        using var writer = new PacketWriter(NetMessage.StationState);
        gardens.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        client.ReadNet(reader);
        AssertSame(client.Find(site.Key)!);

        void AssertSame(GardenRecord other)
        {
            var (rooms, keys, gates) = record.Progress.Capture();
            var (otherRooms, otherKeys, otherGates) = other.Progress.Capture();
            Assert.Equal(rooms, otherRooms);
            Assert.Equal(keys, otherKeys);
            Assert.Equal(gates, otherGates);
        }
    });

    [Fact]
    public void The_scenes_camera_stands_on_the_near_side_of_what_players_built_before_the_gate() => TestGardens.WithFirst(site =>
    {
        const int wallAt = 4;
        var gate = site.Layout.SymbolGateOf(1);
        var chunks = new ChunkManager(null!);
        var open = GardenSceneShot.Of(site, 1, chunks);
        var clear = Vector3.Distance(open.From, open.LookAt);
        Assert.True(clear > wallAt, $"the open hub leaves the camera {clear} blocks");
        Assert.True(Vector3.Distance(open.To, open.LookAt) < clear, "it does not push in");

        // A wall right across the way, the camera has to stay between it and the gate
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var cells = new List<(int X, int Y, int Z)>();
        for (var across = -12; across <= 12; across++)
        for (var h = 0; h <= 8; h++)
        {
            var (u, v) = gate.ColumnAt(-wallAt, across);
            var (x, z) = site.ToWorld(u, v);
            cells.Add((x, gate.FloorY + h, z));
        }
        StampedTree.LoadAround(chunks, cells, 1);
        foreach (var cell in cells) StampedTree.WriteCell(chunks, cell, stone, 0);

        var shot = GardenSceneShot.Of(site, 1, chunks);
        foreach (var eye in new[] { shot.From, shot.To })
        {
            Assert.False(CameraSight.IsBlocked(eye, chunks));
            Assert.True(Vector3.Distance(eye, shot.LookAt) < wallAt + 1f, "the camera stands behind the wall");
        }
    });
}
