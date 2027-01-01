using System;
using System.Runtime.CompilerServices;
using VoxelEngine.Chunks.Culling;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// A chunk's face-to-face visibility set for the cave cull (<see cref="ChunkVisibilityGraph"/>): which pairs of its
/// six faces are joined by a run of open (non-occluding) cells inside it, so a line of sight that enters through one
/// face can leave through the other. Built at mesh time from the chunk's own cells; bit
/// <c>a * 6 + b</c> is set for every joined pair, both ways. Faces are numbered by axis and sign, -X, +X, -Y, +Y,
/// -Z, +Z, so a face's opposite is <c>face ^ 1</c>. GL-free; thread-safe (its scratch is per thread).
/// </summary>
public static class ChunkVisibility
{
    /// <summary>The face count, and the number of face directions the cave cull walks.</summary>
    public const int Faces = 6;

    /// <summary>Every face sees every other: an all-air chunk, or one whose cells are not known.</summary>
    public const ulong All = (1UL << (Faces * Faces)) - 1;

    /// <summary>Whether a line of sight through face <paramref name="from"/> can leave through <paramref name="to"/>.</summary>
    public static bool Connected(ulong set, int from, int to) => (set >> (from * Faces + to) & 1UL) != 0;

    /// <summary>The (x, y, z) step of face <paramref name="face"/>, pointing out of the chunk.</summary>
    public static (int X, int Y, int Z) Step(int face) => face switch
    {
        0 => (-1, 0, 0),
        1 => (1, 0, 0),
        2 => (0, -1, 0),
        3 => (0, 1, 0),
        4 => (0, 0, -1),
        _ => (0, 0, 1),
    };

    // A z row holds at most every second cell as a run of its own
    private const int RowCount = Size * Size;
    private const int MaxRuns = RowCount * (Size / 2);

    // Per mask of faces: every pair of them joined, both ways (a face also reaches itself: a pocket against one face)
    private static readonly ulong[] Joined = BuildJoined();

    // Per run of open cells: its cells, the faces its component touches (kept at the root) and its parent run
    private sealed class Runs
    {
        public readonly ushort[] Cells = new ushort[MaxRuns];
        public readonly byte[] Touched = new byte[MaxRuns];
        public readonly ushort[] Parent = new ushort[MaxRuns];
    }

    [ThreadStatic] private static Runs? _runs;

    /// <summary>
    /// The visibility set of <paramref name="blocks"/> (one chunk's cells in <see cref="Chunk.Idx"/> order): finds
    /// every component of open cells and joins the faces each one touches. A chunk with no open cell sees
    /// through nothing (0), an all-open one through everything. The components are those of the open runs of each z
    /// row, joined with the runs they overlap in the rows beside them along x and y.
    /// </summary>
    [SkipLocalsInit]
    internal static ulong Compute(ChunkBlocks blocks)
    {
        Span<ushort> occluding = stackalloc ushort[RowCount];
        blocks.RowMasks(BlockType.OccludesById, occluding);

        var runs = _runs ??= new Runs();
        Span<ushort> firstRun = stackalloc ushort[RowCount];
        var count = 0;
        for (var row = 0; row < RowCount; row++)
        {
            firstRun[row] = (ushort)count;
            int x = row >> SizeShift, y = row & SizeMask;
            var sides = Touches(x, 0) | Touches(y, 2);
            for (var open = ~occluding[row] & ushort.MaxValue; open != 0;)
            {
                var rest = open & (open + (open & -open));
                var cells = open ^ rest;
                open = rest;
                runs.Cells[count] = (ushort)cells;
                runs.Touched[count] = (byte)(sides | (cells & 1) << 4 | cells >> SizeMask << 5);
                runs.Parent[count] = (ushort)count;
                if (x > 0) JoinOverlaps(runs, count, firstRun[row - Size], firstRun[row - Size + 1]);
                if (y > 0) JoinOverlaps(runs, count, firstRun[row - 1], firstRun[row]);
                count++;
            }
        }

        var set = 0UL;
        for (var run = 0; run < count; run++)
            if (runs.Parent[run] == run) set |= Joined[runs.Touched[run]];
        return set;
    }

    // Joins run with those of the runs from..to (a row beside its own) that share a z with it
    private static void JoinOverlaps(Runs runs, int run, int from, int to)
    {
        for (var other = from; other < to; other++)
        {
            if ((runs.Cells[run] & runs.Cells[other]) == 0) continue;
            int a = Root(runs.Parent, run), b = Root(runs.Parent, other);
            if (a == b) continue;
            // The older root stays, so a parent always lies before its child
            if (a < b) (a, b) = (b, a);
            runs.Parent[a] = (ushort)b;
            runs.Touched[b] |= runs.Touched[a];
        }
    }

    private static int Root(ushort[] parent, int run)
    {
        while (parent[run] != run)
            run = parent[run] = parent[parent[run]];
        return run;
    }

    // The low/high face bit of an axis whose first face is axisFace, for a cell at coordinate c
    private static int Touches(int c, int axisFace) =>
        c == 0 ? 1 << axisFace : c == Size - 1 ? 1 << (axisFace + 1) : 0;

    private static ulong[] BuildJoined()
    {
        var joined = new ulong[1 << Faces];
        for (var mask = 0; mask < joined.Length; mask++)
        for (var a = 0; a < Faces; a++)
        for (var b = 0; b < Faces; b++)
            if ((mask >> a & 1) != 0 && (mask >> b & 1) != 0) joined[mask] |= 1UL << (a * Faces + b);
        return joined;
    }
}
