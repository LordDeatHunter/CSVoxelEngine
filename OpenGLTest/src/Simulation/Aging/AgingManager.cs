using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;

namespace VoxelEngine.Simulation.Aging;

/// <summary>
/// The timers of the blocks that age by themselves (every block with a <see cref="BlockType.Aging"/> profile, a salted
/// cheese), keyed by cell. A block starts aging as it is worked out of its first stage (<see cref="Track"/>); one found
/// past that stage without a timer (an older save, a scenario) is picked up by a sweep at the start of its stage. The
/// state byte follows the timer. Main thread only; the authoritative world ticks it, saves it with the world and mirrors
/// it to clients like the other stations. A timer whose block is gone is dropped, and one in an unloaded chunk waits.
/// </summary>
public sealed class AgingManager
{
    // One aging block: what it is and the seconds it has aged
    private sealed class Timer
    {
        public ushort BlockId;
        public float Seconds;
    }

    private static BlockIdMask? _agingIds;

    private readonly Dictionary<(int X, int Y, int Z), Timer> _timers = new();
    private readonly List<(int X, int Y, int Z)> _ended = new();
    private float _sweepClock;

    private static BlockIdMask AgingIds =>
        _agingIds ??= new BlockIdMask(BlockType.Types.Values.Where(t => t.Aging != null).Select(t => t.Id));

    /// <summary>Whether anything is aging.</summary>
    public bool HasAny => _timers.Count > 0;

    /// <summary>How many times faster than the clock it all ages (the <c>tickspeed</c> scenario op).</summary>
    internal float Speed { get; set; } = 1f;

    /// <summary>Starts the timer of the block in <paramref name="cell"/> at the start of its stage, if it ages, is past its
    /// first stage and has none yet.</summary>
    public void Track((int X, int Y, int Z) cell, ushort blockId, byte state)
    {
        if (state == 0 || BlockType.ById[blockId] is not { Aging: { } aging } type) return;
        if (_timers.TryGetValue(cell, out var timer) && timer.BlockId == blockId) return;
        _timers[cell] = new Timer { BlockId = blockId, Seconds = aging.StartOf(state, type.StageCount) };
    }

    /// <summary>How far the block in this cell has aged, 0..1, or null when nothing ages there.</summary>
    public float? Progress01At(int x, int y, int z) =>
        _timers.TryGetValue((x, y, z), out var timer) && BlockType.ById[timer.BlockId]?.Aging is { } aging
            ? Math.Clamp(timer.Seconds / aging.Seconds, 0f, 1f)
            : null;

    /// <summary>
    /// Ages every tracked block for one frame. <paramref name="replace"/> writes a cell's new block and state through the
    /// edit path: a stage on, and at the end what the block turns into.
    /// </summary>
    internal void Update(float deltaTime, ChunkManager chunks, Action<(int X, int Y, int Z), ushort, byte> replace)
    {
        if (deltaTime <= 0f) return;
        _sweepClock -= deltaTime;
        if (_sweepClock <= 0f)
        {
            _sweepClock = SimulationConfig.AgingSweepSeconds;
            foreach (var (cell, id) in PaletteSweep.CellsHolding(chunks, AgingIds))
                Track(cell, id, chunks.GetStateGlobal(cell.X, cell.Y, cell.Z));
        }

        _ended.Clear();
        foreach (var (cell, timer) in _timers)
        {
            if (chunks.ChunkAt(cell.X, cell.Y, cell.Z) == null
                || !chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state))
                continue;
            // Broken, blasted, or set down anew and not worked yet
            if (id != timer.BlockId || state == 0 || BlockType.ById[id] is not { Aging: { } aging } type)
            {
                _ended.Add(cell);
                continue;
            }

            timer.Seconds += deltaTime * Speed;
            if (timer.Seconds >= aging.Seconds)
            {
                _ended.Add(cell);
                replace(cell, aging.BecomesId, 0);
                continue;
            }
            var stage = aging.StageAt(timer.Seconds, type.StageCount);
            if (stage != state) replace(cell, id, stage);
        }
        foreach (var cell in _ended) _timers.Remove(cell);
    }

    /// <summary>Every timer, by content name, for <c>stations.json</c>.</summary>
    internal List<StationSaveData.AgingData> Capture()
    {
        var result = new List<StationSaveData.AgingData>();
        foreach (var ((x, y, z), timer) in _timers)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (SaveNames.NameOf(timer.BlockId) is not { } block) continue;
            result.Add(new StationSaveData.AgingData { Cell = [x, y, z], Block = block, Seconds = timer.Seconds });
        }
        return result;
    }

    /// <summary>Adds the timers saved by <see cref="Capture"/>. One whose block no longer ages, or whose time is no time, is
    /// dropped; returns how many were.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.AgingData>? saved)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (!StationSaveCodec.TryCell(data.Cell, out var key) || !SaveNames.TryResolve(data.Block, out var block)
                || BlockType.ById[block]?.Aging == null || !float.IsFinite(data.Seconds) || data.Seconds < 0f)
            {
                skipped++;
                continue;
            }
            _timers[key] = new Timer { BlockId = block, Seconds = data.Seconds };
        }
        return skipped;
    }

    /// <summary>Writes every timer, for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_timers.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), timer) in _timers)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(timer.BlockId);
            writer.Write(timer.Seconds);
        }
    }

    /// <summary>Replaces the timers with a snapshot written by <see cref="WriteNet"/> (a client's mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        _timers.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var timer = new Timer { BlockId = BlockTables.RequireAssigned(reader.ReadId()), Seconds = StationNetCodec.ReadFinite(reader) };
            if (timer.Seconds < 0f || BlockType.ById[timer.BlockId]?.Aging == null)
                throw new InvalidDataException("aging snapshot out of range");
            _timers[key] = timer;
        }
    }
}
