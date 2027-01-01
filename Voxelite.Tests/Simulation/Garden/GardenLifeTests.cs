using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>What lives in a Lost Garden, on the authoritative side.</summary>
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
    public void A_rooms_mobs_come_back_until_they_are_beaten_and_a_finished_room_gets_none() => TestGardens.WithKeysInTheOpen(site =>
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
    public void A_save_keeps_the_beaten_guards_beaten_and_a_wounded_bosss_wounds() => TestGardens.WithKeysInTheOpen(site =>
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

    private static bool InRoom(GardenSite site, GardenSpace room, Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return site.SpaceAt(x, y, z) == room;
    }
}
