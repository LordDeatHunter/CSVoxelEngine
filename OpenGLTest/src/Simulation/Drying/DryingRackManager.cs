using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Weather;

namespace VoxelEngine.Simulation.Drying;

/// <summary>
/// Block-entity registry for drying racks (every block with a <see cref="BlockType.Drying"/> profile), keyed by the rack's
/// cell. A right-click hangs one held thing on a bare peg, and takes the dry ones off; everything on it dries by
/// <see cref="DryingRules"/>. Main thread only; the authoritative world ticks it, saves it with the world and mirrors it to
/// clients like the other stations. An entry whose block is gone is swept and what hung on it dropped.
/// </summary>
public sealed class DryingRackManager
{
    private readonly Dictionary<(int X, int Y, int Z), RackState> _racks = new();
    private readonly List<(int X, int Y, int Z)> _stale = new();

    /// <summary>Whether any rack is tracked.</summary>
    public bool HasAny => _racks.Count > 0;

    /// <summary>Registers the rack of block <paramref name="blockId"/> at the cell, if it is not known yet. False when the
    /// block is no rack.</summary>
    public bool Ensure(Vector3 cell, ushort blockId)
    {
        if (BlockType.ById[blockId]?.Drying is not { } profile) return false;
        var key = VoxelCoords.BlockCellOf(cell);
        if (!_racks.TryGetValue(key, out var rack) || rack.BlockId != blockId) _racks[key] = new RackState(blockId, profile);
        return true;
    }

    /// <summary>Live state of the rack at this cell, or null when none is tracked.</summary>
    public RackState? StateAt(int x, int y, int z) => _racks.GetValueOrDefault((x, y, z));

    /// <summary>Every tracked rack, for the render pass.</summary>
    public IEnumerable<(Vector3 Cell, RackState State)> View()
    {
        foreach (var (key, rack) in _racks)
            yield return (new Vector3(key.X, key.Y, key.Z), rack);
    }

    /// <summary>
    /// One right-click on the rack with <paramref name="heldId"/> in hand (0 for an empty hand). A thing the rack dries is
    /// hung on the first bare peg. Otherwise what is dry comes off, all of one kind at a time, whatever is in hand; with
    /// nothing dry on it an empty hand takes the fresh ones back down. False when the click does nothing.
    /// </summary>
    public bool TryUse(Vector3 cell, ushort heldId, out RackUse use)
    {
        use = default;
        if (!_racks.TryGetValue(VoxelCoords.BlockCellOf(cell), out var rack)) return false;
        if (rack.Profile.RecipeFor(heldId) != null && Array.FindIndex(rack.Pegs, p => p.InputId == 0) is >= 0 and var bare)
        {
            rack.Pegs[bare] = new RackPeg(heldId, 0f);
            use = new RackUse(true);
            return true;
        }
        return TryTake(rack, dry: true, out use) || (heldId == 0 && TryTake(rack, dry: false, out use));
    }

    // Takes down every dry (or every fresh) thing of the first kind found
    private static bool TryTake(RackState rack, bool dry, out RackUse use)
    {
        ushort kind = 0;
        var count = 0;
        for (var i = 0; i < rack.Pegs.Length; i++)
        {
            var item = rack.ItemOn(i);
            if (item == 0 || rack.IsDry(i) != dry || (kind != 0 && item != kind)) continue;
            kind = item;
            count++;
            rack.Pegs[i] = default;
        }
        use = new RackUse(false, kind, count);
        return count > 0;
    }

    /// <summary>Takes everything still drying, of every kind, down into <paramref name="output"/>; what is dry stays.</summary>
    public void TakeInputs(Vector3 cell, List<ushort> output)
    {
        if (!_racks.TryGetValue(VoxelCoords.BlockCellOf(cell), out var rack)) return;
        for (var i = 0; i < rack.Pegs.Length; i++)
        {
            if (rack.Pegs[i].InputId == 0 || rack.IsDry(i)) continue;
            output.Add(rack.Pegs[i].InputId);
            rack.Pegs[i] = default;
        }
    }

    /// <summary>
    /// Dries every rack for one frame under <paramref name="weather"/> and sweeps racks whose block is gone (broken, blasted
    /// or replaced): what hung on them drops where they stood. A rack in an unloaded chunk is left alone.
    /// </summary>
    public void Update(float deltaTime, ChunkManager chunks, DropManager drops, in WeatherState weather)
    {
        if (deltaTime <= 0f || _racks.Count == 0) return;
        _stale.Clear();
        foreach (var (key, rack) in _racks)
        {
            if (chunks.ChunkAt(key.X, key.Y, key.Z) == null) continue;
            if (!chunks.TryGetCell(key.X, key.Y, key.Z, out var id, out _) || id != rack.BlockId)
            {
                _stale.Add(key);
                continue;
            }
            if (rack.IsEmpty) continue;
            rack.NextAirCheck -= deltaTime;
            if (rack.NextAirCheck <= 0f)
            {
                rack.NextAirCheck = DryingConfig.AirCheckSeconds;
                rack.Air = DryingRules.AirAt(chunks, weather, key.X, key.Y, key.Z);
            }
            if (rack.Air == DryingAir.Dry) DryingRules.Step(rack, deltaTime);
        }

        foreach (var key in _stale)
        {
            if (!_racks.Remove(key, out var rack)) continue;
            foreach (var hung in Enumerable.Range(0, rack.Pegs.Length).Select(rack.ItemOn).Where(id => id != 0).GroupBy(id => id))
                drops.Spawn(hung.Key, new Vector3(key.X, key.Y, key.Z), hung.Count());
        }
    }

    /// <summary>Every tracked rack that holds anything, by content name, for <c>stations.json</c>.</summary>
    internal List<StationSaveData.RackData> Capture()
    {
        var result = new List<StationSaveData.RackData>();
        foreach (var ((x, y, z), rack) in _racks)
        {
            if (result.Count >= StationNetCodec.MaxEntries) break;
            if (rack.IsEmpty || SaveNames.NameOf(rack.BlockId) is not { } block) continue;
            result.Add(new StationSaveData.RackData
            {
                Cell = [x, y, z],
                Block = block,
                Hung = rack.Pegs.Select(p => p.InputId == 0 ? null : SaveNames.NameOf(p.InputId)).ToArray(),
                Seconds = rack.Pegs.Select(p => p.Seconds).ToArray(),
            });
        }
        return result;
    }

    /// <summary>Adds the racks saved by <see cref="Capture"/>. An entry whose block is no rack any more, or whose fields do
    /// not fit together, is dropped, and a peg whose item the rack no longer dries is bare; returns how many entries were
    /// dropped.</summary>
    internal int Restore(IReadOnlyList<StationSaveData.RackData>? saved)
    {
        var skipped = 0;
        if (saved == null) return 0;
        foreach (var data in saved.Take(StationNetCodec.MaxEntries))
        {
            if (!StationSaveCodec.TryCell(data.Cell, out var key) || !SaveNames.TryResolve(data.Block, out var block)
                || BlockType.ById[block]?.Drying is not { } profile
                || data.Hung is not { } hung || data.Seconds is not { } seconds || hung.Length != seconds.Length
                || seconds.Any(s => !float.IsFinite(s) || s < 0f))
            {
                skipped++;
                continue;
            }
            var rack = new RackState(block, profile);
            for (var i = 0; i < Math.Min(hung.Length, rack.Pegs.Length); i++)
                if (hung[i] != null && SaveNames.TryResolve(hung[i], out var input) && profile.RecipeFor(input) is { } recipe)
                    rack.Pegs[i] = new RackPeg(input, Math.Min(seconds[i], recipe.Seconds));
            _racks[key] = rack;
        }
        return skipped;
    }

    /// <summary>Writes every tracked rack, for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        var left = Math.Min(_racks.Count, StationNetCodec.MaxEntries);
        writer.Write(left);
        foreach (var ((x, y, z), rack) in _racks)
        {
            if (left-- == 0) break;
            StationNetCodec.WriteCell(writer, x, y, z);
            writer.WriteId(rack.BlockId);
            foreach (var peg in rack.Pegs)
            {
                writer.WriteId(peg.InputId);
                if (peg.InputId != 0) writer.Write(peg.Seconds);
            }
        }
    }

    /// <summary>Replaces the tracked racks with a snapshot written by <see cref="WriteNet"/> (a client's mirror).</summary>
    internal void ReadNet(PacketReader reader)
    {
        _racks.Clear();
        var count = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < count; i++)
        {
            var key = StationNetCodec.ReadCell(reader);
            var block = BlockTables.RequireAssigned(reader.ReadId());
            if (BlockType.ById[block]?.Drying is not { } profile) throw new InvalidDataException("drying rack snapshot of a block that is no rack");
            var rack = new RackState(block, profile);
            for (var peg = 0; peg < rack.Pegs.Length; peg++)
            {
                var input = BlockTables.RequireAssigned(reader.ReadId());
                if (input == 0) continue;
                var seconds = StationNetCodec.ReadFinite(reader);
                if (profile.RecipeFor(input) == null || seconds < 0f) throw new InvalidDataException("drying rack snapshot out of range");
                rack.Pegs[peg] = new RackPeg(input, seconds);
            }
            _racks[key] = rack;
        }
    }
}
