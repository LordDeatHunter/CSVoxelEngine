using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using VoxelEngine.Lod.Cells;

namespace VoxelEngine.Lod.Distant;

/// <summary>
/// The outermost ring's tiles: in memory around the players, and with a world folder one small file each under
/// <c>lod/far/</c> (block names, not ids), written as soon as a tile is made and read back on first ask. The tile
/// threads put them in, region builds read them and the main thread drains <see cref="TryDequeueChanged"/>.
/// Thread-safe.
/// </summary>
internal sealed class DistantTileStore
{
    private const uint Magic = 0x46585643; // "CVXF"
    private const int Version = 3; // 3: snow and the wheat fields are in the cells (LodSnow)

    private readonly ConcurrentDictionary<(int X, int Z), DistantTile> _tiles = new();
    private readonly ConcurrentDictionary<(int X, int Z), byte> _onDisk = new();
    private readonly ConcurrentQueue<(int X, int Z)> _changed = new();
    private readonly string? _folder;

    /// <summary>A store in memory only, or persisted under <paramref name="worldFolder"/>/lod/far.</summary>
    internal DistantTileStore(string? worldFolder = null)
    {
        if (worldFolder == null) return;
        _folder = Path.Combine(worldFolder, "lod", "far");
        Directory.CreateDirectory(_folder);
        foreach (var path in Directory.EnumerateFiles(_folder, "*.bin"))
        {
            var parts = Path.GetFileNameWithoutExtension(path).Split('_');
            if (parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var z))
                _onDisk[(x, z)] = 0;
        }
    }

    /// <summary>Tile (<paramref name="x"/>, <paramref name="z"/>), read from disk when it is only there.</summary>
    internal bool TryGet(int x, int z, out DistantTile tile)
    {
        if (_tiles.TryGetValue((x, z), out tile!)) return true;
        if (!_onDisk.ContainsKey((x, z))) return false;
        try
        {
            tile = _tiles.GetOrAdd((x, z), Read(x, z));
            return true;
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            Log.WriteLine($"[lod] could not read {PathOf(x, z)}: {e.Message}; making it again");
            _onDisk.TryRemove((x, z), out _);
            return false;
        }
    }

    /// <summary>Stores <paramref name="tile"/> in place of the one at its square, writes it and reports it changed.</summary>
    internal void Put(DistantTile tile)
    {
        _tiles[(tile.X, tile.Z)] = tile;
        if (_folder != null)
        {
            Write(tile);
            _onDisk[(tile.X, tile.Z)] = 0;
        }

        _changed.Enqueue((tile.X, tile.Z));
    }

    /// <summary>A tile stored since the last call; the main thread drains these.</summary>
    internal bool TryDequeueChanged(out (int X, int Z) tile) => _changed.TryDequeue(out tile);

    /// <summary>Drops from memory every written tile farther than <paramref name="radius"/> tiles from every focus (chunk
    /// positions).</summary>
    internal void EvictBeyond(ReadOnlySpan<Vector3> foci, int radius)
    {
        if (_folder == null || foci.IsEmpty) return;
        foreach (var key in _tiles.Keys)
            if (DistanceTiles(key, foci) > radius && _onDisk.ContainsKey(key))
                _tiles.TryRemove(key, out _);
    }

    /// <summary>How far tile <paramref name="tile"/>'s nearest point lies from the nearest focus (chunk positions), in
    /// tiles.</summary>
    internal static float DistanceTiles((int X, int Z) tile, ReadOnlySpan<Vector3> foci)
    {
        var best = float.MaxValue;
        foreach (var focus in foci)
        {
            var (x, z) = (focus.X / DistantTile.Columns, focus.Z / DistantTile.Columns);
            var dx = MathF.Max(0f, MathF.Max(tile.X - x, x - tile.X - 1));
            var dz = MathF.Max(0f, MathF.Max(tile.Z - z, z - tile.Z - 1));
            best = MathF.Min(best, MathF.Sqrt(dx * dx + dz * dz));
        }

        return best;
    }

    private string PathOf(int x, int z) => Path.Combine(_folder!, $"{x}_{z}.bin");

    private void Write(DistantTile tile)
    {
        var palette = new LodPalette();
        using var body = new MemoryStream();
        using (var writer = new BinaryWriter(body, Encoding.UTF8, leaveOpen: true))
            for (var i = 0; i < DistantTile.Columns * DistantTile.Columns; i++)
            {
                var cells = tile.CellsOf(i);
                writer.Write((short)tile.Floor(i));
                writer.Write((ushort)cells.Length);
                foreach (var cell in cells)
                {
                    writer.Write(cell.Cy);
                    writer.Write(palette.IndexOf(cell.Id));
                    writer.Write(cell.FluidTop);
                }
            }

        var path = PathOf(tile.X, tile.Z);
        var temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            using (var header = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true))
            {
                header.Write(Magic);
                header.Write(Version);
            }

            using var writer = new BinaryWriter(new DeflateStream(file, CompressionLevel.Fastest));
            palette.Write(writer);
            writer.Write(body.GetBuffer(), 0, (int)body.Length);
        }

        File.Move(temp, path, overwrite: true);
    }

    private DistantTile Read(int x, int z)
    {
        using var file = new FileStream(PathOf(x, z), FileMode.Open, FileAccess.Read, FileShare.Read);
        using (var header = new BinaryReader(file, Encoding.UTF8, leaveOpen: true))
            if (header.ReadUInt32() != Magic || header.ReadInt32() != Version)
                throw new InvalidDataException("not a far tile of this version");

        using var reader = new BinaryReader(new DeflateStream(file, CompressionMode.Decompress));
        var ids = LodPalette.Read(reader);
        var builder = new DistantTile.Builder(x, z);
        var cells = new List<DistantTile.Cell>();
        for (var i = 0; i < DistantTile.Columns * DistantTile.Columns; i++)
        {
            var floor = reader.ReadInt16();
            cells.Clear();
            for (var count = reader.ReadUInt16(); count > 0; count--)
            {
                var (cy, index, top) = (reader.ReadInt16(), reader.ReadUInt16(), reader.ReadByte());
                if (index >= ids.Length) throw new InvalidDataException("a cell names no block");
                if (ids[index] != 0) cells.Add(new DistantTile.Cell(cy, ids[index], top));
            }

            builder.Add(floor, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(cells));
        }

        return builder.Build();
    }
}
