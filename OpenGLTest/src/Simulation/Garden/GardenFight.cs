using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// One running fight of a garden's fight room: thorn vines over its doorway, then its waves (<see cref="GardenWaves"/>),
/// each sent when the last is beaten. It ends won, when the last wave is, or called off, when no living player is left in
/// the room or a wave cannot be placed; a fight called off starts over from its first wave. Owned by
/// <see cref="GardenFights"/>; authoritative side and main thread only.
/// </summary>
internal sealed class GardenFight
{
    private readonly GardenFights _owner;
    private readonly List<Mob> _mobs = [];
    private readonly Queue<string> _toSpawn = new();
    private readonly int _waves;
    private int _wave = -1;
    private int _placed;
    private float _wait;
    private float _refused;

    internal GardenFight(GardenFights owner, GardenRecord record, GardenSpace room, GardenLink door)
    {
        _owner = owner;
        Record = record;
        Room = room;
        Door = door;
        _waves = GardenWaves.CountOf(record.Site, room);
    }

    internal GardenRecord Record { get; }
    internal GardenSpace Room { get; }

    /// <summary>The doorway the room is reached by, where the vines stand.</summary>
    internal GardenLink Door { get; }

    /// <summary>The fight's living mobs.</summary>
    internal IReadOnlyList<Mob> Mobs => _mobs;

    /// <summary>Runs the fight on; <paramref name="inside"/> are the living players in the room.</summary>
    internal GardenFightState Update(float deltaTime, List<IMobTarget> inside)
    {
        if (inside.Count == 0) return GardenFightState.CalledOff;
        Muster();

        if (_toSpawn.Count > 0)
        {
            _wait -= deltaTime;
            if (_wait > 0f) return GardenFightState.Running;
            if (_owner.TrySpawn(_toSpawn.Peek(), SpotFor(inside)) is { } mob)
            {
                _toSpawn.Dequeue();
                _placed++;
                _refused = 0f;
                _wait = GardenPlayConfig.SpawnGapSeconds;
                mob.WanderAnchor = Middle();
                _mobs.Add(mob);
            }
            else
            {
                _wait = GardenPlayConfig.SpawnGapSeconds;
                _refused += _wait;
                if (_refused < GardenPlayConfig.SpawnGiveUpSeconds) return GardenFightState.Running;
                // The world takes no more mobs: do without the rest, and without the fight when none could be placed
                _toSpawn.Clear();
                _refused = 0f;
                if (_placed == 0) return GardenFightState.CalledOff;
            }
            return GardenFightState.Running;
        }
        if (_mobs.Count > 0) return GardenFightState.Running;
        if (_wave + 1 >= _waves) return GardenFightState.Won;

        _wave++;
        _placed = 0;
        _wait = _wave == 0 ? GardenPlayConfig.FirstWaveSeconds : GardenPlayConfig.NextWaveSeconds;
        foreach (var name in GardenWaves.MobsOf(Record.Site, Room, _wave, inside.Count)) _toSpawn.Enqueue(name);
        return GardenFightState.Running;
    }

    /// <summary>Lets the fight's mobs fade away, without loot.</summary>
    internal void Disband()
    {
        foreach (var mob in _mobs) mob.BeginDying();
        _mobs.Clear();
    }

    // Forgets the beaten mobs. Every way out is shut, so one that is outside all the same was pushed through a wall: it fades
    // rather than keep the fight open from where nobody can reach it
    private void Muster()
    {
        for (var i = _mobs.Count - 1; i >= 0; i--)
        {
            var mob = _mobs[i];
            if (!mob.IsDead && !mob.IsDying && !IsInRoom(mob.Position)) mob.BeginDying();
            if (mob.IsDead || mob.IsDying) _mobs.RemoveAt(i);
        }
    }

    private bool IsInRoom(Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        var (u, v) = Record.Site.ToLocal(x, z);
        return y >= Room.FloorY && y <= Room.CeilingY + 1 && Room.Box.Holds(u, v);
    }

    private Vector3 Middle()
    {
        var (x, z) = Record.Site.ToWorld(Room.Box.CenterU, Room.Box.CenterV);
        return new Vector3(x + 0.5f, Room.FloorY + 1f, z + 0.5f);
    }

    // A spot of the free floor away from every player, the farthest of a few tries when none is
    private Vector3 SpotFor(List<IMobTarget> inside)
    {
        var area = Room.FreeArea;
        var best = Middle();
        var bestGap = -1f;
        for (var i = 0; i < 12; i++)
        {
            int u = area.U0 + Random.Shared.Next(area.Width), v = area.V0 + Random.Shared.Next(area.Depth);
            var rise = GardenRelief.RiseAt(Record.Site, Room, u, v);
            if (rise < 0) continue;
            var (x, z) = Record.Site.ToWorld(u, v);
            var spot = new Vector3(x + 0.5f, Room.FloorY + 1f + rise, z + 0.5f);
            var gap = float.PositiveInfinity;
            foreach (var target in inside)
                gap = MathF.Min(gap, Vector3.Distance(spot, target.Eye - new Vector3(0f, Camera.EyeHeight, 0f)));
            if (gap >= GardenPlayConfig.SpawnClearBlocks) return spot;
            if (gap <= bestGap) continue;
            bestGap = gap;
            best = spot;
        }
        return best;
    }
}
