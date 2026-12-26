using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// The small local search a mob pays for only when its straight way is closed: A* over the columns within
/// <see cref="HazardConfig.SearchRadiusBlocks"/> of it, eight neighbors each (a diagonal only between two open sides),
/// stepping as a walker does (<see cref="HarmProbe.Under"/>), at most <see cref="HazardConfig.SearchMaxCells"/> expanded.
/// It finds either the way round to the first good ground past what closed the way (<see cref="TryRound"/>) or the
/// nearest good ground for a body standing in harm (<see cref="TryEscape"/>). A column is entered at the height it was
/// first reached at. Fixed buffers, one instance per thread, nothing random: the same cells give the same way.
/// </summary>
internal sealed class HazardSearch
{
    private const int Radius = HazardConfig.SearchRadiusBlocks;
    private const int Side = 2 * Radius + 1;
    private const float Diagonal = 1.41421356f;

    // How far past the start a column counts as past what closed the way, when no closed column was met before it
    private const int ClearBlocks = 3;

    // The four sides, then the four diagonals, each between sides (i - 4) and (i - 3) % 4
    private static readonly (int X, int Z)[] Steps = [(1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (-1, -1), (1, -1)];

    [ThreadStatic] private static HazardSearch? _shared;

    /// <summary>This thread's search.</summary>
    public static HazardSearch Shared => _shared ??= new HazardSearch();

    private readonly Column[] _columns = new Column[Side * Side];
    private readonly PriorityQueue<int, float> _open = new();
    private int _run;

    private struct Column
    {
        // The search that wrote the rest
        public int Run;
        public int Level;
        public int Parent;
        public float Cost;
        public bool Harmful;
        public bool Closed;
    }

    /// <summary>
    /// Fills <paramref name="path"/> with the cells to stand in, one after another, round what closes the way of
    /// <paramref name="body"/> along the horizontal unit <paramref name="direction"/>: to the first good ground past it,
    /// no farther than <paramref name="distance"/>. False when there is none within reach.
    /// </summary>
    public bool TryRound(in HazardBody body, Vector3 direction, float distance, ChunkManager chunks, List<Vector3> path)
    {
        path.Clear();
        return TryFindFarSide(body, direction, distance, chunks, out var x, out var z)
               && Find(body, (x, z), chunks, path);
    }

    /// <summary>Fills <paramref name="path"/> with the cells from a body standing in harm to the nearest good ground, over
    /// harm where it must. False when there is none within reach.</summary>
    public bool TryEscape(in HazardBody body, ChunkManager chunks, List<Vector3> path)
    {
        path.Clear();
        return Find(body, null, chunks, path);
    }

    // The first column on the straight way where the body can stand again, past the ones where it cannot
    private static bool TryFindFarSide(in HazardBody body, Vector3 direction, float distance, ChunkManager chunks,
        out int x, out int z)
    {
        var level = body.Level;
        var met = false;
        var last = Math.Min(Radius - 1, (int)MathF.Ceiling(distance));
        for (var i = 1; i <= last; i++)
        {
            var at = body.Feet + direction * MathF.Min(i, distance);
            x = MathUtils.FloorToInt(at.X);
            z = MathUtils.FloorToInt(at.Z);
            var footing = HarmProbe.Under(body.Harm, at.X, at.Z, level, chunks);
            // A wall is no harm: the way may lead round that too
            if (footing.Kind == FootingKind.Wall) continue;
            if (footing.Kind != FootingKind.Open || !Stands(body, x, footing.Level, z, chunks))
            {
                met = true;
                continue;
            }
            level = footing.Level;
            if (met || i >= ClearBlocks) return true;
        }
        x = z = 0;
        return false;
    }

    private static bool Stands(in HazardBody body, int x, int level, int z, ChunkManager chunks) =>
        Fits(body, x, level, z, chunks) && !HarmProbe.Hurts(body, HazardBody.StandingIn(x, level, z), chunks);

    // Whether the body has room in the middle of the cell
    private static bool Fits(in HazardBody body, int x, int level, int z, ChunkManager chunks)
    {
        const float slack = 0.02f;
        var half = new Vector3(body.HalfWidth - slack, body.Height * 0.5f - slack, body.HalfWidth - slack);
        return !BoxSweep.IsColliding(HazardBody.StandingIn(x, level, z) + new Vector3(0f, body.Height * 0.5f, 0f), half, chunks);
    }

    // Toward the goal column, or with none to the first column that does not hurt, through ones that do
    private bool Find(in HazardBody body, (int X, int Z)? goal, ChunkManager chunks, List<Vector3> path)
    {
        _run++;
        _open.Clear();
        var originX = MathUtils.FloorToInt(body.Feet.X) - Radius;
        var originZ = MathUtils.FloorToInt(body.Feet.Z) - Radius;
        const int start = Radius * Side + Radius;
        _columns[start] = new Column { Run = _run, Level = StartLevel(body, chunks), Parent = -1, Harmful = goal == null };
        _open.Enqueue(start, 0f);

        Span<bool> sides = stackalloc bool[4];
        for (var expanded = 0; expanded < HazardConfig.SearchMaxCells && _open.TryDequeue(out var at, out _);)
        {
            ref var column = ref _columns[at];
            if (column.Closed) continue;
            column.Closed = true;
            expanded++;
            var cx = at / Side;
            var cz = at % Side;
            if (goal is { } end ? originX + cx == end.X && originZ + cz == end.Z : !column.Harmful)
                return Trace(at, start, originX, originZ, path);

            var (level, cost) = (column.Level, column.Cost);
            for (var i = 0; i < Steps.Length; i++)
            {
                // No corner is cut: a body as wide as a cell would brush what the closed side holds
                if (i >= 4 && !(sides[i - 4] && sides[(i - 3) % 4])) continue;
                var nx = cx + Steps[i].X;
                var nz = cz + Steps[i].Z;
                var reached = nx is >= 0 and < Side && nz is >= 0 and < Side
                              && TryEnter(body, nx * Side + nz, originX + nx, originZ + nz, level, goal == null, chunks);
                if (i < 4) sides[i] = reached;
                if (!reached) continue;
                Relax(nx * Side + nz, at, cost + (i < 4 ? 1f : Diagonal), originX + nx, originZ + nz, goal, chunks);
            }
        }
        return false;
    }

    // A body sunk in a fluid floats up to its top before it climbs anywhere
    private static int StartLevel(in HazardBody body, ChunkManager chunks)
    {
        var level = body.Level;
        var x = MathUtils.FloorToInt(body.Feet.X);
        var z = MathUtils.FloorToInt(body.Feet.Z);
        for (var i = 0; i < Radius && IsFluid(chunks, x, level, z) && IsFluid(chunks, x, level + 1, z); i++) level++;
        return level;
    }

    private static bool IsFluid(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsFluid(id);

    // Whether the body can step from a cell at height `level` into the column, reading the column's cells on the first
    // visit only; one that hurts is entered only by a body on its way out of harm
    private bool TryEnter(in HazardBody body, int index, int x, int z, int level, bool throughHarm, ChunkManager chunks)
    {
        ref var column = ref _columns[index];
        if (column.Run == _run)
            return (throughHarm || !column.Harmful) && column.Level <= level + 1
                                                    && column.Level >= level - (int)MobConfig.MobLedgeMaxDropBlocks;

        var footing = HarmProbe.Under(body.Harm, x + 0.5f, z + 0.5f, level, chunks);
        if (footing.Kind is FootingKind.Wall or FootingKind.Drop) return false;
        if (!Fits(body, x, footing.Level, z, chunks)) return false;
        var harmful = footing.Kind == FootingKind.Harmful
                      || HarmProbe.Hurts(body, HazardBody.StandingIn(x, footing.Level, z), chunks);
        column = new Column { Run = _run, Level = footing.Level, Parent = -1, Cost = float.PositiveInfinity, Harmful = harmful };
        return throughHarm || !harmful;
    }

    private void Relax(int index, int from, float cost, int x, int z, (int X, int Z)? goal, ChunkManager chunks)
    {
        ref var column = ref _columns[index];
        if (column.Closed) return;
        if (column.Harmful) cost += HazardConfig.HarmStepCost;
        else if (IsFluid(chunks, x, column.Level, z)) cost += HazardConfig.WaterStepCost;
        if (cost >= column.Cost) return;
        column.Cost = cost;
        column.Parent = from;
        _open.Enqueue(index, cost + (goal is { } end ? Octile(x - end.X, z - end.Z) : 0f));
    }

    private static float Octile(int dx, int dz)
    {
        var (ax, az) = (Math.Abs(dx), Math.Abs(dz));
        return Math.Max(ax, az) + (Diagonal - 1f) * Math.Min(ax, az);
    }

    private bool Trace(int end, int start, int originX, int originZ, List<Vector3> path)
    {
        for (var at = end; at != start; at = _columns[at].Parent)
            path.Add(HazardBody.StandingIn(originX + at / Side, _columns[at].Level, originZ + at % Side));
        path.Reverse();
        return path.Count > 0;
    }
}
