using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using VoxelEngine.Map;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// Every scanned column's far-LOD cells (plans/LOD.md), the one source region builds read. The scanner and the
/// stale-chunk refresh put records in from a worker thread, region builds read them from another and the main thread
/// drains <see cref="TryDequeueChanged"/> to re-dirty the regions a change reaches. With a folder the records persist
/// per world as groups of <see cref="LodConfig.GroupColumns"/>^2 columns under <c>lod/</c> (block names, not ids,
/// since ids are not stable across runs), a missing column loads its group on first ask, and groups far from every
/// focus that are already on disk are dropped from memory. Thread-safe.
/// </summary>
internal sealed class LodCellStore
{
    private const uint Magic = 0x44585643; // "CVXD"
    private const int Version = 3; // 3: snow and the wheat fields are in the cells (LodSnow)

    private readonly ConcurrentDictionary<long, LodColumnRecord> _columns = new();
    // A changed column and the levels it changed on (bit l for level l)
    private readonly ConcurrentQueue<(long Key, int Levels)> _changed = new();
    private readonly ConcurrentDictionary<long, byte> _dirtyGroups = new();
    private readonly HashSet<long> _groupsOnDisk = [];
    private readonly HashSet<long> _groupsLoaded = [];
    private readonly object _io = new();
    private readonly string? _folder;

    /// <summary>A store in memory only (tests, a world without a save folder).</summary>
    internal LodCellStore() { }

    /// <summary>A store persisted under <paramref name="worldFolder"/>/lod.</summary>
    internal LodCellStore(string worldFolder)
    {
        _folder = Path.Combine(worldFolder, "lod");
        Directory.CreateDirectory(_folder);
        foreach (var path in Directory.EnumerateFiles(_folder, "*.bin"))
            if (TryParseGroup(Path.GetFileNameWithoutExtension(path), out var group))
                _groupsOnDisk.Add(group);
    }

    internal static long ColumnKey(int cx, int cz) => ((long)cx << 32) | (uint)cz;

    private static void UnpackColumn(long key, out int cx, out int cz)
    {
        cx = (int)(key >> 32);
        cz = (int)key;
    }

    private static long GroupOf(int cx, int cz) => ColumnKey(FloorDiv(cx), FloorDiv(cz));

    private static int FloorDiv(int c) =>
        c >= 0 ? c / LodConfig.GroupColumns : (c - LodConfig.GroupColumns + 1) / LodConfig.GroupColumns;

    /// <summary>The record of column (<paramref name="cx"/>, <paramref name="cz"/>), loading its group from disk if
    /// it is saved there and not in memory yet.</summary>
    internal bool TryGet(int cx, int cz, out LodColumnRecord record)
    {
        var key = ColumnKey(cx, cz);
        if (_columns.TryGetValue(key, out record!)) return true;
        if (_folder == null) return false;
        LoadGroupIfSaved(GroupOf(cx, cz));
        return _columns.TryGetValue(key, out record!);
    }

    /// <summary>The record of a column in memory, never loading one.</summary>
    internal bool TryPeek(int cx, int cz, out LodColumnRecord record) => _columns.TryGetValue(ColumnKey(cx, cz), out record!);

    /// <summary>The records of group (<paramref name="gx"/>, <paramref name="gz"/>) by column (ci * side + cj), null where
    /// there is none: those in memory, and those only on disk without taking them into memory.</summary>
    internal LodColumnRecord?[] PeekGroup(int gx, int gz)
    {
        const int side = LodConfig.GroupColumns;
        var records = new LodColumnRecord?[side * side];
        var group = ColumnKey(gx, gz);
        lock (_io)
            if (_folder != null && _groupsOnDisk.Contains(group) && !_groupsLoaded.Contains(group))
                try
                {
                    foreach (var record in ReadGroup(GroupPath(group)))
                        records[(record.Cx - gx * side) * side + record.Cz - gz * side] = record;
                }
                catch (Exception e) when (e is IOException or InvalidDataException)
                {
                    // The scanner reports and rescans it once it gets there
                }

        for (var i = 0; i < records.Length; i++)
            if (TryPeek(gx * side + i / side, gz * side + i % side, out var record))
                records[i] = record;
        return records;
    }

    private const int AllLevels = (1 << LodChunkCells.Levels) - 1;

    /// <summary>Stores <paramref name="record"/> (replacing the column's old one) and reports the column changed on
    /// every level.</summary>
    internal void Put(LodColumnRecord record) => Put(record, AllLevels);

    private void Put(LodColumnRecord record, int levels)
    {
        var key = ColumnKey(record.Cx, record.Cz);
        _columns[key] = record;
        _dirtyGroups[GroupOf(record.Cx, record.Cz)] = 0;
        _changed.Enqueue((key, levels));
    }

    /// <summary>Replaces one chunk's cells in its column's record, reporting only the levels whose cells changed (a
    /// write that leaves every cell as it was reports nothing); a column not scanned yet is left to the scanner,
    /// which reads the chunk as it stands then.</summary>
    internal void ReplaceChunk(int cx, int cy, int cz, LodChunkCells? cells)
    {
        if (!TryGet(cx, cz, out var record)) return;
        var levels = LodChunkCells.ChangedLevels(record.Get(cy), cells);
        if (levels != 0) Put(record.WithChunk(cy, cells), levels);
    }

    /// <summary>A column whose record changed since the last call and the levels it changed on (bit <c>l</c> for
    /// level <c>l</c>); the main thread drains these.</summary>
    internal bool TryDequeueChanged(out int cx, out int cz, out int levels)
    {
        if (!_changed.TryDequeue(out var entry))
        {
            cx = cz = levels = 0;
            return false;
        }

        UnpackColumn(entry.Key, out cx, out cz);
        levels = entry.Levels;
        return true;
    }

    /// <summary>Writes every group holding a column changed since its last write. Any thread.</summary>
    internal void SaveDirty()
    {
        if (_folder == null || _dirtyGroups.IsEmpty) return;
        lock (_io)
        {
            var groups = new Dictionary<long, List<LodColumnRecord>>();
            foreach (var group in _dirtyGroups.Keys)
            {
                _dirtyGroups.TryRemove(group, out _);
                groups[group] = [];
            }

            foreach (var record in _columns.Values)
                if (groups.TryGetValue(GroupOf(record.Cx, record.Cz), out var list))
                    list.Add(record);

            foreach (var (group, records) in groups)
            {
                WriteGroup(group, records);
                _groupsOnDisk.Add(group);
                _groupsLoaded.Add(group);
            }
        }
    }

    /// <summary>
    /// Drops from memory every saved, unchanged group whose center lies farther than <paramref name="radiusChunks"/>
    /// (plus a group) from every focus in <paramref name="foci"/> (chunk positions). Without a folder nothing is ever
    /// dropped, since nothing could load it back.
    /// </summary>
    internal void EvictBeyond(ReadOnlySpan<Vector3> foci, int radiusChunks)
    {
        if (_folder == null || foci.IsEmpty) return;
        lock (_io)
        {
            var reach = (float)(radiusChunks + LodConfig.GroupColumns);
            var far = new HashSet<long>();
            foreach (var group in _groupsLoaded)
            {
                if (_dirtyGroups.ContainsKey(group)) continue;
                UnpackColumn(group, out var gx, out var gz);
                var center = new Vector2((gx + 0.5f) * LodConfig.GroupColumns, (gz + 0.5f) * LodConfig.GroupColumns);
                var near = false;
                foreach (var focus in foci)
                    near |= Vector2.DistanceSquared(center, new Vector2(focus.X, focus.Z)) <= reach * reach;
                if (!near) far.Add(group);
            }

            if (far.Count == 0) return;
            foreach (var key in _columns.Keys)
            {
                UnpackColumn(key, out var cx, out var cz);
                if (far.Contains(GroupOf(cx, cz))) _columns.TryRemove(key, out _);
            }

            _groupsLoaded.ExceptWith(far);
        }
    }

    private void LoadGroupIfSaved(long group)
    {
        lock (_io)
        {
            if (_groupsLoaded.Contains(group) || !_groupsOnDisk.Contains(group)) return;
            _groupsLoaded.Add(group);
            try
            {
                foreach (var record in ReadGroup(GroupPath(group)))
                {
                    var key = ColumnKey(record.Cx, record.Cz);
                    if (_columns.TryAdd(key, record)) _changed.Enqueue((key, AllLevels));
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or EndOfStreamException)
            {
                // A damaged group is rescanned: the scanner finds its columns missing
                Log.WriteLine($"[lod] could not read {GroupPath(group)}: {e.Message}; rescanning it");
            }
        }
    }

    private string GroupPath(long group)
    {
        UnpackColumn(group, out var gx, out var gz);
        return Path.Combine(_folder!, $"{gx}_{gz}.bin");
    }

    private static bool TryParseGroup(string name, out long group)
    {
        group = 0;
        var parts = name.Split('_');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var gx) || !int.TryParse(parts[1], out var gz)) return false;
        group = ColumnKey(gx, gz);
        return true;
    }

    private void WriteGroup(long group, List<LodColumnRecord> records)
    {
        var path = GroupPath(group);
        var temp = path + ".tmp";
        var palette = new LodPalette();
        Span<ushort> cells = stackalloc ushort[LodChunkCells.CellCount];
        Span<byte> tops = stackalloc byte[LodChunkCells.CellCount];

        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            using (var header = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                header.Write(Magic);
                header.Write(Version);
            }

            using var body = new MemoryStream();
            using (var writer = new BinaryWriter(body, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(records.Count);
                foreach (var record in records)
                {
                    writer.Write(record.Cx);
                    writer.Write(record.Cz);
                    writer.Write(record.CyMin);
                    writer.Write(record.CyMax - record.CyMin + 1);
                    for (var cy = record.CyMin; cy <= record.CyMax; cy++)
                        WriteChunk(writer, record.Get(cy), palette, cells, tops);
                }
            }

            using var deflate = new DeflateStream(file, CompressionLevel.Fastest);
            using var writerOut = new BinaryWriter(deflate);
            palette.Write(writerOut);
            writerOut.Write(body.GetBuffer(), 0, (int)body.Length);
        }

        File.Move(temp, path, overwrite: true);
    }

    private static void WriteChunk(BinaryWriter writer, LodChunkCells? chunk, LodPalette palette,
        Span<ushort> cells, Span<byte> tops)
    {
        if (chunk == null)
        {
            writer.Write((byte)0);
            return;
        }

        if (chunk.IsUniform(out var id))
        {
            writer.Write((byte)1);
            writer.Write(palette.IndexOf(id));
            return;
        }

        writer.Write((byte)2);
        var fluid = chunk.CopyTo(cells, tops);
        foreach (var cell in cells) writer.Write(palette.IndexOf(cell));
        writer.Write(fluid);
        if (fluid) writer.Write(tops);
    }

    private static List<LodColumnRecord> ReadGroup(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using (var header = new BinaryReader(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            if (header.ReadUInt32() != Magic || header.ReadInt32() != Version)
                throw new InvalidDataException("not a far-LOD group of this version");
        }

        using var deflate = new DeflateStream(file, CompressionMode.Decompress);
        using var reader = new BinaryReader(deflate);
        var ids = LodPalette.Read(reader);

        var records = new List<LodColumnRecord>();
        Span<ushort> cells = stackalloc ushort[LodChunkCells.CellCount];
        var tops = new byte[LodChunkCells.CellCount];
        var count = reader.ReadInt32();
        for (var c = 0; c < count; c++)
        {
            var cx = reader.ReadInt32();
            var cz = reader.ReadInt32();
            var cyMin = reader.ReadInt32();
            var chunks = new LodChunkCells?[reader.ReadInt32()];
            for (var i = 0; i < chunks.Length; i++)
            {
                switch (reader.ReadByte())
                {
                    case 0:
                        break;
                    case 1:
                        cells.Fill(ids[reader.ReadUInt16()]);
                        chunks[i] = LodChunkCells.FromCells(cells, FullFluidTops(cells[0], tops));
                        break;
                    default:
                        for (var k = 0; k < cells.Length; k++) cells[k] = ids[reader.ReadUInt16()];
                        var fluid = reader.ReadBoolean();
                        if (fluid) reader.BaseStream.ReadExactly(tops);
                        chunks[i] = LodChunkCells.FromCells(cells, fluid ? tops : default);
                        break;
                }
            }

            records.Add(new LodColumnRecord(cx, cz, cyMin, chunks));
        }

        return records;
    }

    // A uniform chunk written as one id: a fluid one is full at every level, anything else needs no tops.
    private static ReadOnlySpan<byte> FullFluidTops(ushort id, byte[] tops)
    {
        if (MapColors.KindOf(id) != MapCellKind.Fluid) return default;
        var i = 0;
        for (var level = 0; level < LodChunkCells.Levels; level++)
        {
            var side = LodChunkCells.Side(level);
            var full = (byte)(LodChunkCells.CellBlocks(level) - 1);
            for (var k = 0; k < side * side * side; k++) tops[i++] = full;
        }

        return tops;
    }
}
