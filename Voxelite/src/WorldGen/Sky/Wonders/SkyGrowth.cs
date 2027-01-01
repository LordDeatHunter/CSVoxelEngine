using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// Everything a strange island carries beside its land (<see cref="SkyGrowths"/>): the plants and the chest of a hollow, the
/// trees, roots and vines of a grove, the stream and the fall of one that spills, the platforms hung under one, what grows in
/// the caves of a large one. Sorted by chunk, so a stamp reads its own
/// cells alone. Immutable.
/// </summary>
internal sealed class SkyGrowth
{
    internal static readonly SkyGrowth None = new([]);

    private readonly Dictionary<long, TreeCell[]> _chunks = [];

    internal SkyGrowth(IReadOnlyCollection<TreeCell> cells, (int X, int Y, int Z)? landing = null)
    {
        (Count, Landing) = (cells.Count, landing);
        MinX = MinY = MinZ = int.MaxValue;
        MaxX = MaxY = MaxZ = int.MinValue;
        var sorted = new Dictionary<long, List<TreeCell>>();
        foreach (var cell in cells)
        {
            (MinX, MaxX) = (Math.Min(MinX, cell.X), Math.Max(MaxX, cell.X));
            (MinY, MaxY) = (Math.Min(MinY, cell.Y), Math.Max(MaxY, cell.Y));
            (MinZ, MaxZ) = (Math.Min(MinZ, cell.Z), Math.Max(MaxZ, cell.Z));
            var key = KeyOf(cell.X, cell.Y, cell.Z);
            if (!sorted.TryGetValue(key, out var held)) sorted[key] = held = [];
            held.Add(cell);
        }

        foreach (var (key, held) in sorted) _chunks[key] = held.ToArray();
    }

    internal int Count { get; }

    /// <summary>This growth with the cells of <paramref name="other"/> that it leaves free.</summary>
    internal SkyGrowth With(SkyGrowth other)
    {
        if (Count == 0) return other;
        var taken = new HashSet<(int, int, int)>(Count);
        var cells = new List<TreeCell>(Count + other.Count);
        foreach (var cell in All())
        {
            taken.Add((cell.X, cell.Y, cell.Z));
            cells.Add(cell);
        }

        foreach (var cell in other.All())
            if (!taken.Contains((cell.X, cell.Y, cell.Z))) cells.Add(cell);
        return new SkyGrowth(cells, Landing);
    }

    /// <summary>The cell of a visitor's feet on the first ledge of a grove or the floor of a platform, null elsewhere.</summary>
    internal (int X, int Y, int Z)? Landing { get; }

    /// <summary>The box round every cell, inclusive; inside out when there are none.</summary>
    internal int MinX { get; }
    internal int MinY { get; }
    internal int MinZ { get; }
    internal int MaxX { get; }
    internal int MaxY { get; }
    internal int MaxZ { get; }

    /// <summary>The cells in the chunk holding world cell (x, y, z).</summary>
    internal ReadOnlySpan<TreeCell> InChunkOf(int x, int y, int z) =>
        _chunks.TryGetValue(KeyOf(x, y, z), out var cells) ? cells : default;

    /// <summary>Every cell, in no order.</summary>
    internal IEnumerable<TreeCell> All()
    {
        foreach (var cells in _chunks.Values)
        foreach (var cell in cells)
            yield return cell;
    }

    /// <summary>Whether any cell lies in the inclusive box.</summary>
    internal bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        if (minX > MaxX || maxX < MinX || minY > MaxY || maxY < MinY || minZ > MaxZ || maxZ < MinZ) return false;
        foreach (var cells in _chunks.Values)
        foreach (ref readonly var cell in cells.AsSpan())
            if (cell.X >= minX && cell.X <= maxX && cell.Y >= minY && cell.Y <= maxY && cell.Z >= minZ && cell.Z <= maxZ) return true;
        return false;
    }

    private static long KeyOf(int x, int y, int z) =>
        ChunkKey.Pack(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
}
