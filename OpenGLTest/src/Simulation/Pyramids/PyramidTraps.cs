using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Pyramids;

/// <summary>
/// One pyramid's traps at work, on the authoritative side (<see cref="PyramidManager"/>). A player's step sets them off
/// (a mob's never does, but a mob caught in one is hurt like a player); each has a tell before it bites:
/// <list type="bullet">
/// <item>a dart hall's pressure tile: after <see cref="PyramidConfig.DartTellSeconds"/> its row's wall trap shoots a dart
/// across the hall at chest height (a missile every client sees), then rests for <see cref="PyramidConfig.DartRearmSeconds"/>;</item>
/// <item>a spike tile: it turns armed (its rattle-and-dust tile) for <see cref="PyramidConfig.SpikeTellSeconds"/>, then the
/// spikes stand in the cell over it (a block whose contact hurts) for <see cref="PyramidConfig.SpikeUpSeconds"/>, then
/// sink and the tile rests;</item>
/// <item>a cracked tile over a crumbling floor's pit gives way <see cref="PyramidConfig.CrumbleSeconds"/> after the first
/// step, dropping whoever stands there onto the spikes below;</item>
/// <item>a sand room's first step wakes its sarcophagi at once and, after <see cref="PyramidConfig.SandTellSeconds"/>, opens
/// its ceiling hatches row by row: the sand stored over them falls in (the falling-block hook of every write);</item>
/// <item>a boulder lane's plates loose its boulder after <see cref="PyramidConfig.BoulderTellSeconds"/>: it rolls down the
/// lane toward the entrance at <see cref="PyramidConfig.BoulderCellsPerSecond"/>, striking every body it meets once, and
/// shatters at the near wall.</item>
/// </list>
/// The sand room and the boulder go off once (<see cref="PyramidRecord.Sprung"/>, saved). Every cell write goes through the
/// tower's sanctioned writer (<see cref="TowerBlockWriter"/>, its edit hooks and frame cap); a write refused for the cap
/// or an unloaded chunk is retried the next frame. Every stage is heard through <paramref name="playSound"/>, by everybody
/// near. Main thread only.
/// </summary>
internal sealed class PyramidTraps(PyramidRecord record, TowerBlockWriter writer, Action<string, Vector3>? playSound = null)
{
    private readonly Dictionary<(int Room, int Row), float> _darts = [];
    private readonly Dictionary<(int X, int Y, int Z), SpikeCycle> _spikes = [];
    private readonly Dictionary<(int X, int Y, int Z), float> _crumbles = [];
    private readonly Dictionary<int, SandRun> _sand = [];
    private readonly Dictionary<int, BoulderRoll> _boulders = [];
    private readonly Dictionary<Mob, float> _spikeHits = [];
    private readonly List<(int X, int Y, int Z)> _keys = [];
    private readonly List<int> _rooms = [];
    private readonly List<(int Room, int Row)> _rows = [];
    private static readonly ushort DartItemId = ContentRegistry.RequireItem("flint_arrow").Id;

    private PyramidFeatures Features => record.Site.Features;

    /// <summary>
    /// Sets off what each player stands on, then runs every trap under way one frame against <paramref name="targets"/>
    /// and <paramref name="mobs"/> (only those near the pyramid matter), flying the darts in
    /// <paramref name="darts"/>. Returns the damage it dealt to players.
    /// </summary>
    internal int Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs,
        MobMissiles darts, Action<int> sandSprung)
    {
        foreach (var target in targets)
            Step(chunks, target, sandSprung);

        var dealt = 0;
        TickDarts(deltaTime, darts);
        TickSpikes(deltaTime, chunks, mobs);
        TickCrumbles(deltaTime);
        TickSand(deltaTime);
        dealt += TickBoulders(deltaTime, targets, mobs);
        return dealt;
    }

    // What the player's feet rest on, and the trap it sets off
    private void Step(ChunkManager chunks, IMobTarget target, Action<int> sandSprung)
    {
        if (target.IsImmune || target.IsDead || !target.IsGrounded) return;
        var feet = target.Eye - new Vector3(0f, Camera.EyeHeight, 0f);
        var (x, y, z) = (feet - new Vector3(0f, 0.05f, 0f)).BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _)) return;
        var room = Features.RoomAt(x, y, z);
        if (room == null || y != room.FloorY) return;
        var (u, v) = record.Site.ToLocal(x, z);
        var (a, _) = room.ToRoom(u, v);
        switch (room.Kind)
        {
            case PyramidRoomKind.DartHall when id == PyramidPalette.PressureTile:
                for (var row = 0; row < PyramidRoomCells.DartRows.Length; row++)
                    if (PyramidRoomCells.DartRows[row].A == a && _darts.TryAdd((room.Index, row), PyramidConfig.DartTellSeconds))
                        Sound(SfxLibrary.TrapClickGroup, (x, y, z));
                break;
            case PyramidRoomKind.SpikeHall when id == PyramidPalette.SpikeTrap || id == PyramidPalette.SpikeTrapArmed:
                if (_spikes.TryAdd((x, y, z), new SpikeCycle(SpikePhase.Arming, PyramidConfig.SpikeTellSeconds)))
                    Sound(SfxLibrary.TrapRattleGroup, (x, y, z));
                break;
            case PyramidRoomKind.CrumbleFloor when id == PyramidPalette.CrackedTiles:
                if (_crumbles.TryAdd((x, y, z), PyramidConfig.CrumbleSeconds)) Sound(SfxLibrary.TrapCrumbleGroup, (x, y, z));
                break;
            case PyramidRoomKind.SandTrap when record.Sprung.Add(room.Index):
                _sand[room.Index] = new SandRun(PyramidConfig.SandTellSeconds, 1);
                sandSprung(room.Index);
                Sound(SfxLibrary.TrapClickGroup, (x, y, z));
                break;
            case PyramidRoomKind.BoulderRun when id == PyramidPalette.PressureTile && PyramidRoomCells.IsBoulderPlate(room, a)
                                                && record.Sprung.Add(room.Index):
                _boulders[room.Index] = new BoulderRoll(PyramidConfig.BoulderTellSeconds,
                    PyramidRoomCells.BoulderCenter(room).A, []);
                Sound(SfxLibrary.TrapClickGroup, (x, y, z));
                SoundBoulder(SfxLibrary.TrapBoulderLooseGroup, room, PyramidRoomCells.BoulderCenter(room).A);
                break;
        }
    }

    private void Sound(string group, (int X, int Y, int Z) cell) =>
        playSound?.Invoke(group, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f));

    private void SoundBoulder(string group, PyramidRoom room, int a)
    {
        var (_, cb, ch) = PyramidRoomCells.BoulderCenter(room);
        Sound(group, Features.CellOf(room, a, cb, ch));
    }

    // An armed row counts its tell down and shoots; a fired one rests until it counts back up to zero
    private void TickDarts(float deltaTime, MobMissiles darts)
    {
        _rows.Clear();
        _rows.AddRange(_darts.Keys);
        foreach (var key in _rows)
        {
            var before = _darts[key];
            var after = before > 0f ? before - deltaTime : before + deltaTime;
            if (before > 0f && after <= 0f)
            {
                Fire(Features.Site.Layout.Rooms[key.Room], key.Row, darts);
                after = -PyramidConfig.DartRearmSeconds;
            }
            if (before < 0f && after >= 0f) _darts.Remove(key);
            else _darts[key] = after;
        }
    }

    // A dart from the row's wall trap, out of the wall's face across the hall at chest height
    private void Fire(PyramidRoom room, int row, MobMissiles darts)
    {
        var (a, side) = PyramidRoomCells.DartRows[row];
        var (x, y, z) = Features.CellOf(room, a, side < 0 ? -1 : room.Width, 2);
        var (dx, dz) = Features.DirectionOf(room, 0, side < 0 ? 1 : -1);
        var dir = new Vector3(dx, 0f, dz);
        var origin = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) + dir * 0.7f;
        darts.Launch(DartItemId, origin, dir * PyramidConfig.DartSpeed, PyramidConfig.DartDamage, gravityScale: 0f);
        playSound?.Invoke(SfxLibrary.TrapDartGroup, origin);
    }

    private void TickSpikes(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob> mobs)
    {
        _keys.Clear();
        _keys.AddRange(_spikes.Keys);
        foreach (var cell in _keys)
        {
            var cycle = _spikes[cell];
            cycle = cycle with { Left = cycle.Left - deltaTime };
            var (x, y, z) = cell;
            switch (cycle.Phase)
            {
                // The tell: the tile shows armed until the spikes stand
                case SpikePhase.Arming:
                    if (!Done(writer.TryReplace(x, y, z, PyramidPalette.SpikeTrap, PyramidPalette.SpikeTrapArmed, 0)))
                        break;
                    if (cycle.Left > 0f) break;
                    if (!Done(writer.TryReplace(x, y + 1, z, BlockType.Air, PyramidPalette.Spikes, 0))) break;
                    cycle = new SpikeCycle(SpikePhase.Up, PyramidConfig.SpikeUpSeconds);
                    Sound(SfxLibrary.TrapSpikesGroup, cell);
                    break;
                case SpikePhase.Up:
                    if (cycle.Left > 0f) break;
                    if (!Done(writer.TryClear(x, y + 1, z, PyramidPalette.Spikes))) break;
                    if (!Done(writer.TryReplace(x, y, z, PyramidPalette.SpikeTrapArmed, PyramidPalette.SpikeTrap, 0))) break;
                    cycle = new SpikeCycle(SpikePhase.Resting, PyramidConfig.SpikeRestSeconds);
                    break;
                case SpikePhase.Resting:
                    if (cycle.Left <= 0f)
                    {
                        _spikes.Remove(cell);
                        continue;
                    }
                    break;
            }
            _spikes[cell] = cycle;
        }
        HurtMobsOnSpikes(deltaTime, chunks, mobs);
    }

    // A mob standing in a cell of spikes (a spike tile's, or a crumbling floor's pit) is hurt now and then, like a player
    private void HurtMobsOnSpikes(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob> mobs)
    {
        foreach (var mob in mobs)
        {
            if (mob.IsDying || mob.IsAmbient) continue;
            _spikeHits.TryGetValue(mob, out var cooldown);
            if (cooldown > 0f)
            {
                _spikeHits[mob] = cooldown - deltaTime;
                continue;
            }
            var (x, y, z) = (mob.Position - new Vector3(0f, mob.BodyHalfHeight - 0.1f, 0f)).BlockCell();
            if (!record.Site.Holds(x, y, z)) continue;
            if (!chunks.TryGetCell(x, y, z, out var id, out _) || id != PyramidPalette.Spikes) continue;
            mob.TakeDamage(PyramidConfig.SpikeDamage);
            _spikeHits[mob] = PyramidConfig.SpikeHitSeconds;
        }
        if (_spikeHits.Count > 64) _spikeHits.Clear();
    }

    private void TickCrumbles(float deltaTime)
    {
        _keys.Clear();
        _keys.AddRange(_crumbles.Keys);
        foreach (var cell in _keys)
        {
            var left = _crumbles[cell] - deltaTime;
            if (left > 0f)
            {
                _crumbles[cell] = left;
                continue;
            }
            if (!Done(writer.TryClear(cell.X, cell.Y, cell.Z, PyramidPalette.CrackedTiles)))
            {
                _crumbles[cell] = 0f;
                continue;
            }
            _crumbles.Remove(cell);
            Sound(SfxLibrary.TrapFloorFallGroup, cell);
        }
    }

    // After the tell the hatches open a row at a time from the entered wall; the stored sand falls through
    private void TickSand(float deltaTime)
    {
        _rooms.Clear();
        _rooms.AddRange(_sand.Keys);
        foreach (var index in _rooms)
        {
            var run = _sand[index];
            var room = Features.Site.Layout.Rooms[index];
            run = run with { Left = run.Left - deltaTime };
            if (run.Left > 0f)
            {
                _sand[index] = run;
                continue;
            }
            var opened = true;
            for (var b = 1; b < room.Width - 1; b++)
            {
                var (x, y, z) = Features.CellOf(room, run.Row, b, room.Height + 1);
                opened &= Done(writer.TryClear(x, y, z, PyramidPalette.SandHatch));
            }
            if (!opened)
            {
                _sand[index] = run with { Left = 0f };
                continue;
            }
            Sound(SfxLibrary.TrapSandGroup, Features.CellOf(room, run.Row, room.Width / 2, room.Height));
            if (run.Row + 1 >= room.Length - 1) _sand.Remove(index);
            else _sand[index] = new SandRun(PyramidConfig.SandRowSeconds, run.Row + 1);
        }
    }

    // The boulder rolls a cell at a time toward the entered wall: its cells move through the writer, and every body
    // inside its new cells is struck once
    private int TickBoulders(float deltaTime, IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        var dealt = 0;
        _rooms.Clear();
        _rooms.AddRange(_boulders.Keys);
        foreach (var index in _rooms)
        {
            var roll = _boulders[index];
            var room = Features.Site.Layout.Rooms[index];
            roll = roll with { Left = roll.Left - deltaTime };
            if (roll.Left > 0f)
            {
                _boulders[index] = roll;
                continue;
            }
            var (_, cb, ch) = PyramidRoomCells.BoulderCenter(room);
            var next = roll.A - 1;
            // At the near wall it shatters: every cell cleared
            var shatter = next < 1;
            if (!MoveBoulder(room, roll.A, shatter ? int.MinValue : next, cb, ch))
            {
                _boulders[index] = roll with { Left = 0f };
                continue;
            }
            if (shatter)
            {
                _boulders.Remove(index);
                SoundBoulder(SfxLibrary.BoulderBurstGroup, room, roll.A);
                continue;
            }
            // A stretch of rumble after another for as long as it rolls
            if ((PyramidRoomCells.BoulderCenter(room).A - roll.A) % PyramidConfig.BoulderRollSoundCells == 0)
                SoundBoulder(SfxLibrary.TrapBoulderRollGroup, room, next);
            dealt += StrikeBodies(room, next, cb, ch, roll.Struck, targets, mobs);
            _boulders[index] = new BoulderRoll(1f / PyramidConfig.BoulderCellsPerSecond, next, roll.Struck);
        }
        return dealt;
    }

    // Moves the boulder from center a = from to a = to (int.MinValue: gone): clears its old cells the new one leaves and
    // fills the new ones; false when any write must wait (the rest is retried the next frame, a done write reads as gone)
    private bool MoveBoulder(PyramidRoom room, int from, int to, int cb, int ch)
    {
        var done = true;
        for (var da = -1; da <= 1; da++)
        for (var db = -1; db <= 1; db++)
        for (var dh = -1; dh <= 1; dh++)
        {
            if (!PyramidRoomCells.BoulderCell(from + da, cb + db, ch + dh, from, cb, ch)) continue;
            if (to != int.MinValue && PyramidRoomCells.BoulderCell(from + da, cb + db, ch + dh, to, cb, ch)) continue;
            var (x, y, z) = Features.CellOf(room, from + da, cb + db, ch + dh);
            done &= Done(writer.TryClear(x, y, z, PyramidPalette.Rubble));
        }
        if (to == int.MinValue) return done;
        for (var da = -1; da <= 1; da++)
        for (var db = -1; db <= 1; db++)
        for (var dh = -1; dh <= 1; dh++)
        {
            if (!PyramidRoomCells.BoulderCell(to + da, cb + db, ch + dh, to, cb, ch)) continue;
            if (PyramidRoomCells.BoulderCell(to + da, cb + db, ch + dh, from, cb, ch)) continue;
            var (x, y, z) = Features.CellOf(room, to + da, cb + db, ch + dh);
            done &= Done(writer.TryReplace(x, y, z, BlockType.Air, PyramidPalette.Rubble, 0));
        }
        return done;
    }

    private int StrikeBodies(PyramidRoom room, int a, int cb, int ch, HashSet<object> struck,
        IReadOnlyList<IMobTarget> targets, IReadOnlyList<Mob> mobs)
    {
        var (cx, cy, cz) = Features.CellOf(room, a, cb, ch);
        var center = new Vector3(cx + 0.5f, cy + 0.5f, cz + 0.5f);
        var (dx, dz) = Features.DirectionOf(room, -1, 0);
        var away = new Vector3(dx, 0f, dz);
        var dealt = 0;
        foreach (var target in targets)
        {
            if (target.IsImmune || struck.Contains(target)) continue;
            if (!MobTargets.BodyTouches(target.Eye, center, 1.5f)) continue;
            struck.Add(target);
            if (target.TakeHit(PyramidConfig.BoulderDamage, HitKind.Area, away, PyramidConfig.BoulderKnockbackSpeed, 2f,
                    "a rolling boulder"))
                dealt += PyramidConfig.BoulderDamage;
        }
        foreach (var mob in mobs)
        {
            if (mob.IsDying || mob.IsAmbient || struck.Contains(mob) || !mob.OverlapsBox(center, 1.5f)) continue;
            struck.Add(mob);
            mob.TakeDamage(PyramidConfig.BoulderDamage);
            mob.Shove(away, PyramidConfig.BoulderKnockbackSpeed);
        }
        return dealt;
    }

    /// <summary>Whether a write is settled: written now, or the cell no longer holds what it expected.</summary>
    private static bool Done(TowerWriteResult result) => result is TowerWriteResult.Written or TowerWriteResult.Gone;

    private enum SpikePhase : byte { Arming, Up, Resting }

    private readonly record struct SpikeCycle(SpikePhase Phase, float Left);

    private readonly record struct SandRun(float Left, int Row);

    private readonly record struct BoulderRoll(float Left, int A, HashSet<object> Struck);
}
