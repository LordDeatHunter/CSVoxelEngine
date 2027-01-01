using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// The fights of the gardens' fight rooms (<see cref="GardenRoomPurpose.Fight"/>), on the authoritative side. One starts
/// once a living player stands well inside an unfinished fight room and nobody in its doorway; winning it finishes the room,
/// and it never starts again. The mobs come from the world's garden mob manager through two hooks
/// (<see cref="SpawnMob"/>, <see cref="LivingMobs"/>): without them no fight starts. Nothing of a running fight is saved: the
/// vines it left in the world are cleared when the garden is tracked again. Main thread only.
/// </summary>
public sealed class GardenFights
{
    private readonly GardenGates _gates;
    private readonly List<GardenFight> _running = [];
    private readonly Dictionary<(GardenRecord Record, int Room), float> _resting = [];
    private readonly List<IMobTarget> _inside = [];

    internal GardenFights(GardenGates gates)
    {
        _gates = gates;
    }

    /// <summary>Spawns one garden mob of the named kind with its feet at a point; false when the world takes none (its mob
    /// cap). <c>GardenMobManager.TrySpawn</c>.</summary>
    public Func<string, Vector3, bool>? SpawnMob { get; set; }

    /// <summary>Every garden mob in the world, the one <see cref="SpawnMob"/> just placed included.
    /// <c>GardenMobManager.Mobs</c>.</summary>
    public Func<IReadOnlyList<Mob>>? LivingMobs { get; set; }

    /// <summary>How many fights are running.</summary>
    public int RunningCount => _running.Count;

    /// <summary>Whether <paramref name="mob"/> belongs to a running fight: it fades with the fight, so no save keeps it and
    /// no manager despawns it.</summary>
    public bool Owns(Mob mob)
    {
        foreach (var fight in _running)
            foreach (var own in fight.Mobs)
                if (own == mob) return true;
        return false;
    }

    /// <summary>Whether the room at <paramref name="room"/> is being fought in.</summary>
    internal bool IsRunning(GardenRecord record, int room) => Find(record, room) != null;

    internal void Update(float deltaTime, GardenRecord record, IReadOnlyList<IMobTarget> targets)
    {
        if (SpawnMob == null || LivingMobs == null) return;
        foreach (var room in record.Site.Layout.Spaces)
        {
            if (room.Purpose != GardenRoomPurpose.Fight) continue;
            var fight = Find(record, room.Index);
            if (record.Progress.IsFinished(room.Index))
            {
                // Finished some other way (the conquest, a command) while it ran
                if (fight != null) End(fight);
                continue;
            }
            if (fight == null)
            {
                TryStart(deltaTime, record, room, targets);
                continue;
            }

            FindInside(record.Site, room, targets);
            _gates.GrowVines(record, fight.Door);
            var state = fight.Update(deltaTime, _inside);
            if (state == GardenFightState.Running) continue;
            End(fight);
            if (state == GardenFightState.Won) record.Progress.FinishRoom(room.Index);
            else if (_inside.Count > 0) _resting[(record, room.Index)] = GardenPlayConfig.CalledOffSeconds;
        }
    }

    /// <summary>Places one mob of the named kind and gives it back; null when the world takes none.</summary>
    internal Mob? TrySpawn(string name, Vector3 feet)
    {
        var before = new HashSet<Mob>(LivingMobs!());
        if (!SpawnMob!(name, feet)) return null;
        foreach (var mob in LivingMobs())
            if (!before.Contains(mob)) return mob;
        return null;
    }

    private void TryStart(float deltaTime, GardenRecord record, GardenSpace room, IReadOnlyList<IMobTarget> targets)
    {
        var key = (record, room.Index);
        if (_resting.TryGetValue(key, out var left))
        {
            if (left > deltaTime) _resting[key] = left - deltaTime;
            else _resting.Remove(key);
            return;
        }
        FindInside(record.Site, room, targets);
        if (!_inside.Exists(target => !target.IsFlying && IsWellInside(record.Site, room, target.Eye))) return;
        var door = DoorOf(record.Site.Layout, room);
        if (_gates.AreVinesFalling(record, door) || IsAnyoneIn(record, door, targets)) return;
        _running.Add(new GardenFight(this, record, room, door));
        _gates.RaiseVines(record, door);
        _gates.GrowVines(record, door);
    }

    /// <summary>Ends the record's fights: its garden was conquered.</summary>
    internal void Abandon(GardenRecord record)
    {
        foreach (var fight in _running.FindAll(f => f.Record == record)) End(fight);
    }

    private void End(GardenFight fight)
    {
        fight.Disband();
        _running.Remove(fight);
        _gates.DropVines(fight.Record, fight.Door);
    }

    private GardenFight? Find(GardenRecord record, int room)
    {
        foreach (var fight in _running)
            if (fight.Record == record && fight.Room.Index == room) return fight;
        return null;
    }

    /// <summary>The doorway the room is reached by.</summary>
    internal static GardenLink DoorOf(GardenLayout layout, GardenSpace room)
    {
        foreach (var link in layout.Links)
            if (link.B == room.Index) return link;
        throw new InvalidOperationException($"Garden space {room.Index} has no doorway.");
    }

    // The living players in the room
    private void FindInside(GardenSite site, GardenSpace room, IReadOnlyList<IMobTarget> targets)
    {
        _inside.Clear();
        for (var i = 0; i < targets.Count; i++)
        {
            if (targets[i].IsDead) continue;
            var (x, y, z) = targets[i].Eye.BlockCell();
            var (u, v) = site.ToLocal(x, z);
            if (room.Holds(u, y, v)) _inside.Add(targets[i]);
        }
    }

    private static bool IsWellInside(GardenSite site, GardenSpace room, Vector3 eye)
    {
        var (x, _, z) = eye.BlockCell();
        var (u, v) = site.ToLocal(x, z);
        return room.FreeArea.Holds(u, v);
    }

    // Whether a living player's body reaches into a cell the vines will fill
    private static bool IsAnyoneIn(GardenRecord record, GardenLink door, IReadOnlyList<IMobTarget> targets)
    {
        foreach (var (u, y, v, _) in GardenGates.VineCells(door))
        {
            var (x, z) = record.Site.ToWorld(u, v);
            var middle = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            for (var i = 0; i < targets.Count; i++)
                if (!targets[i].IsDead && MobTargets.BodyTouches(targets[i].Eye, middle, 0.5f)) return true;
        }
        return false;
    }
}
