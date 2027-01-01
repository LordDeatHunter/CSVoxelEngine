using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities.Hazards;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>
/// The way a <see cref="ShrineFox"/> leads: the cells its feet pass, from beside it to the last one before the cache,
/// and the hidden spot itself. Found by walking out over the ground (<see cref="Find"/>), so the spot is always one the
/// fox, and whoever follows it, can reach on foot: on an island that is the same island. GL-free.
/// </summary>
internal sealed class FoxTrail
{
    /// <summary>The ground the cache may lie in: earth, as a sapling roots in.</summary>
    private const string EarthTag = "soil";

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    private FoxTrail(List<(int X, int Y, int Z)> steps, (int X, int Y, int Z) cache)
    {
        Steps = steps;
        Cache = cache;
    }

    /// <summary>The feet cells to pass, in order; never empty.</summary>
    public IReadOnlyList<(int X, int Y, int Z)> Steps { get; }

    /// <summary>The ground cell the cache lies in, beside the last step.</summary>
    public (int X, int Y, int Z) Cache { get; }

    /// <summary>The middle of the floor of a feet cell.</summary>
    public static Vector3 FloorOf((int X, int Y, int Z) cell) => new(cell.X + 0.5f, cell.Y, cell.Z + 0.5f);

    /// <summary>
    /// A trail from the feet cell <paramref name="start"/>, or null where there is no spot to lead to (bare rock, an
    /// islet a few steps across). The spots <see cref="ShrineFoxConfig.TrailMinSteps"/> to
    /// <see cref="ShrineFoxConfig.TrailMaxSteps"/> away come first, those of a small island
    /// (<see cref="ShrineFoxConfig.TrailShortSteps"/>) only when there are none; of <see cref="ShrineFoxConfig.TrailCandidates"/>
    /// drawn among them the best covered wins. It keeps clear of <paramref name="visitor"/>, or the fox would trot into
    /// them, unless the only way leads past them.
    /// </summary>
    public static FoxTrail? Find(ChunkManager chunks, (int X, int Y, int Z) start, Random random, Vector3? visitor = null)
    {
        // Its middle may hang over the edge of the block it stands on
        for (var drop = 0; !CanStand(chunks, start.X, start.Y, start.Z); drop++, start.Y--)
            if (drop == ShrineFoxConfig.TrailDropBlocks)
                return null;
        if (visitor is not { } eye) return Search(chunks, start, random, Vector3.Zero, 0f);
        var clear = Math.Clamp(Distance(start, eye) - 1f, ShrineFoxConfig.TrailMinClearBlocks, ShrineFoxConfig.TrailClearBlocks);
        return Search(chunks, start, random, eye, clear) ?? Search(chunks, start, random, eye, 0f);
    }

    private static FoxTrail? Search(ChunkManager chunks, (int X, int Y, int Z) start, Random random, Vector3 visitor, float clear)
    {
        var reached = new Dictionary<(int, int, int), int> { [start] = 0 };
        // Each cell with the index of the one it was reached from and its distance in steps
        var cells = new List<((int X, int Y, int Z) Cell, int From, int Steps)> { (start, -1, 0) };
        for (var i = 0; i < cells.Count && cells.Count < ShrineFoxConfig.TrailMaxCells; i++)
        {
            var (cell, _, steps) = cells[i];
            if (steps >= ShrineFoxConfig.TrailMaxSteps) continue;
            foreach (var (dx, dz) in Sides)
                if (StepTo(chunks, cell, cell.X + dx, cell.Z + dz) is { } next && Distance(next, visitor) >= clear
                                                                              && !IsAtEdge(chunks, next)
                                                                              && reached.TryAdd(next, cells.Count))
                    cells.Add((next, i, steps + 1));
        }

        var pick = PickSpot(chunks, cells, ShrineFoxConfig.TrailMinSteps, random)
                   ?? PickSpot(chunks, cells, ShrineFoxConfig.TrailShortSteps, random);
        if (pick is not { } spot) return null;

        var way = new List<(int X, int Y, int Z)>();
        for (var i = cells[spot].From; i > 0; i = cells[i].From) way.Add(cells[i].Cell);
        way.Reverse();
        var hidden = cells[spot].Cell;
        return way.Count == 0 ? null : new FoxTrail(way, (hidden.X, hidden.Y - 1, hidden.Z));
    }

    // Over the ground, from the middle of a feet cell
    private static float Distance((int X, int Y, int Z) feet, Vector3 to)
    {
        var way = FloorOf(feet) - to;
        return MathF.Sqrt(way.X * way.X + way.Z * way.Z);
    }

    private static int? PickSpot(ChunkManager chunks, List<((int X, int Y, int Z) Cell, int From, int Steps)> cells,
        int minSteps, Random random)
    {
        // The cells lie in order of their distance, so the far enough ones are the tail of the list
        var first = cells.FindIndex(c => c.Steps >= minSteps);
        if (first < 0) return null;
        int? best = null;
        var bestCover = -1;
        for (var n = 0; n < ShrineFoxConfig.TrailCandidates; n++)
        {
            var i = random.Next(first, cells.Count);
            var cell = cells[i].Cell;
            // Level with the step before it, so the fox stands beside what it digs up rather than over or under it
            if (cells[cells[i].From].Cell.Y != cell.Y || !CanHide(chunks, cell)) continue;
            var cover = Math.Min(CoverOf(chunks, cell), ShrineFoxConfig.TrailCoverCells);
            if (cover <= bestCover) continue;
            bestCover = cover;
            best = i;
        }
        return best;
    }

    // Earth nobody laid, under open air, with ground under it and to every side: a chest sunk in it shows its lid alone
    private static bool CanHide(ChunkManager chunks, (int X, int Y, int Z) feet)
    {
        var (x, y, z) = (feet.X, feet.Y - 1, feet.Z);
        if (!chunks.TryGetCell(x, y, z, out var ground, out _) || !ContentRegistry.IsInTag(EarthTag, ground)) return false;
        if (chunks.IsPlayerPlaced(x, y, z)) return false;
        if (!chunks.TryGetCell(x, y + 1, z, out var above, out _) || above != 0) return false;
        if (!IsSolidAt(chunks, x, y - 1, z)) return false;
        foreach (var (dx, dz) in Sides)
            if (!IsSolidAt(chunks, x + dx, y, z + dz))
                return false;
        return true;
    }

    // How many of the eight cells round it at its feet and its head are solid: rock, a trunk, a bush of leaves
    private static int CoverOf(ChunkManager chunks, (int X, int Y, int Z) feet)
    {
        var cover = 0;
        for (var dy = 0; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            if ((dx != 0 || dz != 0) && IsSolidAt(chunks, feet.X + dx, feet.Y + dy, feet.Z + dz))
                cover++;
        return cover;
    }

    // The feet cell a step from one cell into the neighbor column leads to: a block up, level, or a short drop
    private static (int X, int Y, int Z)? StepTo(ChunkManager chunks, (int X, int Y, int Z) from, int x, int z)
    {
        for (var y = from.Y + 1; y >= from.Y - ShrineFoxConfig.TrailDropBlocks; y--)
        {
            if (!CanStand(chunks, x, y, z)) continue;
            // Room to jump up from here, or to walk over the edge there
            var clear = y > from.Y ? IsOpenAt(chunks, from.X, from.Y + 2, from.Z) : IsOpenAt(chunks, x, from.Y + 1, z);
            return clear ? (x, y, z) : null;
        }
        return null;
    }

    // Near a drop a trotting walker's own caution (HazardSteering) stops it, so no trail runs within TrailEdgeCells of one
    private static bool IsAtEdge(ChunkManager chunks, (int X, int Y, int Z) feet)
    {
        foreach (var (dx, dz) in Sides)
        {
            var at = feet;
            for (var n = 0; n < ShrineFoxConfig.TrailEdgeCells; n++)
            {
                if (StepTo(chunks, at, at.X + dx, at.Z + dz) is { } next) at = next;
                // A wall there is no drop
                else if (IsSolidAt(chunks, at.X + dx, at.Y, at.Z + dz)) break;
                else return true;
            }
        }
        return false;
    }

    private static bool CanStand(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y - 1, z, out var ground, out _) && BlockType.IsSolid(ground) && !BlockType.SoftLandingAt(ground)
        && IsOpenAt(chunks, x, y, z) && IsOpenAt(chunks, x, y + 1, z) && !HarmProbe.IsHarmfulGround(chunks, x, y, z);

    private static bool IsOpenAt(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && !BlockType.IsSolid(id) && !BlockType.HoldsFluid(id);

    private static bool IsSolidAt(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsSolid(id);
}
