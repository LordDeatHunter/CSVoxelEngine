using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Simulation.Tower;

namespace VoxelEngine.Simulation.Traps;

/// <summary>
/// The spike tiles of one structure at work, on the authoritative side: a tile somebody stepped on turns armed for
/// <see cref="TrapConfig.SpikeTellSeconds"/>, then the spikes stand in the cell over it (a block whose contact hurts) for
/// <see cref="TrapConfig.SpikeUpSeconds"/>, then sink, and the tile rests. A write refused for the frame's cap or an
/// unloaded chunk is tried again the next frame. Main thread only.
/// </summary>
internal sealed class SpikeTiles(SpikeBlocks blocks, TowerBlockWriter writer, Action<string, Vector3>? playSound)
{
    private readonly Dictionary<(int X, int Y, int Z), Cycle> _cycles = [];
    private readonly Dictionary<Mob, float> _hits = [];
    private readonly List<(int X, int Y, int Z)> _keys = [];

    internal bool IsTile(ushort block) => block == blocks.Tile || block == blocks.Armed;

    /// <summary>A step on the tile at <paramref name="cell"/>: sets it off unless it is under way.</summary>
    internal void Step((int X, int Y, int Z) cell)
    {
        if (_cycles.TryAdd(cell, new Cycle(Phase.Arming, TrapConfig.SpikeTellSeconds))) Sound(SfxLibrary.TrapRattleGroup, cell);
    }

    /// <summary>Runs every tile under way, and hurts the <paramref name="mobs"/> standing in spikes where
    /// <paramref name="holds"/> says the structure is, like a player.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob> mobs, Func<int, int, int, bool> holds)
    {
        _keys.Clear();
        _keys.AddRange(_cycles.Keys);
        foreach (var cell in _keys)
            if (Advance(cell, _cycles[cell], deltaTime) is { } next) _cycles[cell] = next;
            else _cycles.Remove(cell);
        HurtMobs(deltaTime, chunks, mobs, holds);
    }

    // The tile's next moment, or null when it has rested
    private Cycle? Advance((int X, int Y, int Z) cell, Cycle cycle, float deltaTime)
    {
        cycle = cycle with { Left = cycle.Left - deltaTime };
        var (x, y, z) = cell;
        switch (cycle.Phase)
        {
            // The tell: the tile shows armed until the spikes stand
            case Phase.Arming:
                if (!writer.TryReplace(x, y, z, blocks.Tile, blocks.Armed, 0).IsSettled() || cycle.Left > 0f
                    || !writer.TryReplace(x, y + 1, z, BlockType.Air, blocks.Spikes, 0).IsSettled()) return cycle;
                Sound(SfxLibrary.TrapSpikesGroup, cell);
                return new Cycle(Phase.Up, TrapConfig.SpikeUpSeconds);
            case Phase.Up:
                if (cycle.Left > 0f || !writer.TryClear(x, y + 1, z, blocks.Spikes).IsSettled()
                    || !writer.TryReplace(x, y, z, blocks.Armed, blocks.Tile, 0).IsSettled()) return cycle;
                return new Cycle(Phase.Resting, TrapConfig.SpikeRestSeconds);
            default:
                return cycle.Left > 0f ? cycle : null;
        }
    }

    private void HurtMobs(float deltaTime, ChunkManager chunks, IReadOnlyList<Mob> mobs, Func<int, int, int, bool> holds)
    {
        foreach (var mob in mobs)
        {
            if (mob.IsDying || mob.IsAmbient) continue;
            _hits.TryGetValue(mob, out var cooldown);
            if (cooldown > 0f)
            {
                _hits[mob] = cooldown - deltaTime;
                continue;
            }
            var (x, y, z) = (mob.Position - new Vector3(0f, mob.BodyHalfHeight - 0.1f, 0f)).BlockCell();
            if (!holds(x, y, z) || !chunks.TryGetCell(x, y, z, out var id, out _) || id != blocks.Spikes) continue;
            mob.TakeDamage(TrapConfig.SpikeDamage);
            _hits[mob] = TrapConfig.SpikeHitSeconds;
        }
        if (_hits.Count > 64) _hits.Clear();
    }

    private void Sound(string group, (int X, int Y, int Z) cell) =>
        playSound?.Invoke(group, new Vector3(cell.X + 0.5f, cell.Y + 0.5f, cell.Z + 0.5f));

    private enum Phase : byte { Arming, Up, Resting }

    private readonly record struct Cycle(Phase Phase, float Left);
}
