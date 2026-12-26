using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>
/// What lives in a Lost Garden, on the authoritative side: an unfinished room's mobs are set down when somebody comes near
/// and return until they are beaten, the boss stands in its hall while anybody is about, and its death alone conquers the
/// garden.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenLifeTests
{
    private readonly List<Mob> _mobs = [];
    private readonly List<IMobTarget> _players = [];
    private readonly List<string> _raised = [];
    private float[]? _raisedWith;
    private int _lettings;

    private GardenManager Gardens()
    {
        var gardens = new GardenManager(new TowerBlockWriter(new ChunkManager(null!), new FluidManager(),
            new LeafDecayManager(), new FallingBlockManager(), null));
        gardens.Garrisons!.SpawnMob = (_, feet) =>
        {
            _mobs.Add(new StillMob(feet));
            return _mobs[^1];
        };
        gardens.Halls!.RaiseBoss = (name, _, wounds) =>
        {
            _raised.Add(name);
            _raisedWith ??= wounds;
            return true;
        };
        gardens.Halls.LetBossGo = _ => _lettings++;
        return gardens;
    }

    // Long enough for a scan
    private void Visit(GardenManager gardens, Vector3 eye)
    {
        _players.Clear();
        _players.Add(new StubTarget(eye));
        for (var t = 0f; t <= GardenConfig.ScanSeconds; t += 0.1f) gardens.Update(0.1f, _players);
    }

    private static Vector3 EyeIn(GardenSite site, GardenSpace space) =>
        StubTarget.EyeAt(GardenSpots.MiddleOf(site, space));

    private static Vector3 FarFrom(GardenSite site) => new(site.CenterX + 150f, site.BaseY + 40f, site.CenterZ);

    [Fact]
    public void A_rooms_mobs_come_back_until_they_are_beaten_and_a_finished_room_gets_none() => TestGardens.WithFirst(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        var room = site.Layout.RoomsOf(1).First(r => r.Purpose == GardenRoomPurpose.Key);
        // In a corner: whoever stands at the pedestal takes the key, which finishes the room
        var (x, z) = site.ToWorld(room.FreeArea.U0, room.FreeArea.V0);
        var corner = StubTarget.EyeAt(new Vector3(x + 0.5f, room.FloorY + 1f, z + 0.5f));
        List<Mob> Guards() => _mobs.FindAll(m => !m.IsDead && !m.IsDying && InRoom(site, room, m.Position));

        Visit(gardens, FarFrom(site));
        Assert.Empty(_mobs);
        Visit(gardens, corner);
        var guards = Guards();
        Assert.NotEmpty(guards);
        Assert.All(guards, mob => Assert.True(gardens.Garrisons!.Owns(mob)));

        // One is beaten, the others fade once everybody has left
        guards[0].TakeDamage(1_000_000);
        foreach (var mob in guards.Skip(1)) mob.BeginDying();
        Visit(gardens, FarFrom(site));
        Assert.Empty(Guards());
        Visit(gardens, corner);
        Assert.Equal(guards.Count - 1, Guards().Count);

        record.Progress.FinishRoom(room.Index);
        foreach (var mob in Guards()) mob.BeginDying();
        Visit(gardens, corner);
        Assert.Empty(Guards());
    });

    [Fact]
    public void A_save_keeps_the_beaten_guards_beaten_and_a_wounded_bosss_wounds() => TestGardens.WithFirst(site =>
    {
        var gardens = Gardens();
        gardens.Track(site);
        var room = site.Layout.RoomsOf(1).First(r => r.Purpose == GardenRoomPurpose.Key);
        var (x, z) = site.ToWorld(room.FreeArea.U0, room.FreeArea.V0);
        var corner = StubTarget.EyeAt(new Vector3(x + 0.5f, room.FloorY + 1f, z + 0.5f));
        List<Mob> Guards() => _mobs.FindAll(m => !m.IsDead && !m.IsDying && InRoom(site, room, m.Position));

        Visit(gardens, corner);
        var guards = Guards();
        guards[0].TakeDamage(1_000_000);
        float[] wounds = [0.5f, 0f, 1f];
        gardens.Halls!.WoundsIn = arena => arena.Floor == GardenHalls.ArenaOf(site).Floor ? wounds : null;

        var save = gardens.Capture();
        _mobs.Clear();
        var reloaded = Gardens();
        Assert.Equal(0, reloaded.Restore(save));
        // Still in the save when nobody came by in between
        var again = Gardens();
        Assert.Equal(0, again.Restore(reloaded.Capture()));
        Visit(again, corner);
        Assert.Equal(guards.Count - 1, Guards().Count);
        Visit(again, EyeIn(site, site.Layout.BossHall));
        Assert.Equal(wounds, _raisedWith);
    });

    [Fact]
    public void Failing_at_the_flowers_again_only_replaces_the_thornlings_that_fell() => TestGardens.WithFirst(site =>
    {
        var garrisons = Gardens().Garrisons!;
        var record = new GardenRecord(site);
        var (hall, floor) = (site.Layout.HubOf(1).Box, site.Layout.HubOf(1).FloorY + 1);
        GardenCell[] flowers = [new(hall.U0, floor, hall.V0), new(hall.U1, floor, hall.V0), new(hall.U0, floor, hall.V1)];
        void Fail()
        {
            foreach (var flower in flowers) garrisons.HideThornling(record, flower);
            foreach (var flower in flowers) garrisons.WakeThornling(record, flower);
        }

        Fail();
        Assert.Equal(flowers.Length, _mobs.Count);
        Assert.All(_mobs, mob => Assert.True(garrisons.Owns(mob), "a save would keep it"));
        Fail();
        Assert.Equal(flowers.Length, _mobs.Count);

        _mobs[1].TakeDamage(1_000_000);
        var fallenAt = _mobs[1].Position;
        Fail();
        Assert.Equal(flowers.Length + 1, _mobs.Count);
        Assert.Equal(fallenAt, _mobs[^1].Position);

        garrisons.Abandon(record);
        Assert.All(_mobs, mob => Assert.True(mob.IsDead || mob.IsDying, "one outlived the garden's conquest"));
    });

    [Fact]
    public void Quiet_and_fight_rooms_are_left_alone_and_no_guard_spoils_a_puzzle() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(40))
        foreach (var room in site.Layout.Spaces)
        {
            var mobs = GardenGarrison.MobsOf(site, room);
            if (room.Purpose == GardenRoomPurpose.Key) Assert.NotEmpty(mobs);
            else if (room.Purpose != GardenRoomPurpose.Puzzle) Assert.Empty(mobs);
            else
            {
                Assert.DoesNotContain(GardenWaves.WokenStatue, mobs);
                if (site.Furniture.PuzzleOf(room.Index)?.Kind is SafePath or TallClimb) Assert.Empty(mobs);
            }
        }
    });

    [Fact]
    public void The_hall_has_its_boss_while_somebody_is_about_and_its_death_there_conquers_the_garden() => TestGardens.WithFirst(site =>
    {
        var gardens = Gardens();
        var record = gardens.Track(site);
        Visit(gardens, FarFrom(site));
        Assert.Empty(_raised);
        Assert.True(_lettings > 0, "a boss nobody is near stays");

        Visit(gardens, EyeIn(site, site.Layout.BossHall));
        Assert.All(_raised, name => Assert.Equal(GardenHalls.BossOf(site), name));
        Assert.NotEmpty(_raised);

        var hall = GardenHalls.ArenaOf(site);
        gardens.BossDefeated(hall with { Floor = GardenSpots.MiddleOf(site, site.Layout.HubOf(1)) });
        gardens.BossDefeated(hall with { Floor = FarFrom(site) });
        Assert.False(record.Conquered);
        gardens.BossDefeated(hall);
        Assert.True(record.Conquered);

        _raised.Clear();
        Visit(gardens, EyeIn(site, site.Layout.BossHall));
        Assert.Empty(_raised);
    });

    [Fact]
    public void The_bosss_hall_is_the_one_that_stands_there_whichever_way_the_garden_faces() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(8))
        {
            var hall = GardenHalls.ArenaOf(site);
            var space = site.Layout.BossHall;
            for (var u = space.Box.U0 + 3; u <= space.Box.U1 - 3; u++)
            for (var v = space.Box.V0 + 3; v <= space.Box.V1 - 3; v++)
            {
                var (x, z) = site.ToWorld(u, v);
                Assert.True(hall.Contains(new Vector3(x + 0.5f, space.FloorY + 1f, z + 0.5f)));
                var isPillar = BlockType.IsSolid(StructureCell.BlockOf(GardenCells.CellAt(site, x, space.FloorY + 3, z)));
                Assert.Equal(!isPillar, hall.IsOpen(new Vector2(x + 0.5f, z + 0.5f), 0f));
            }
        }
    });

    private static bool InRoom(GardenSite site, GardenSpace room, Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return site.SpaceAt(x, y, z) == room;
    }
}
