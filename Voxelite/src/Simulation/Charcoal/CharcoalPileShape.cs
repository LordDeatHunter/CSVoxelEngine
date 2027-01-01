using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Simulation.Charcoal;

/// <summary>
/// The shape rules of a log pile, GL-free and read from cells alone, so a client's mirror answers the same: which blocks
/// are its logs (the <c>log</c> tag, whole logs only: <see cref="IsLog"/>), which seal a face of it (the <c>charcoal_cover</c> tag: dirt, sand,
/// gravel, clay and their kin; under the pile any full solid block, the ground it stands on), the logs joined face to
/// face from a cell, and how many faces round them stand open. An unloaded cell is never a verdict: every query that meets
/// one says so.
/// </summary>
public static class CharcoalPileShape
{
    /// <summary>The tag of the blocks a pile is stacked from.</summary>
    public const string LogTag = "log";

    /// <summary>The tag of the blocks that seal a pile's face.</summary>
    public const string CoverTag = "charcoal_cover";

    /// <summary>The six face offsets; the last is down.</summary>
    public static readonly (int X, int Y, int Z)[] Faces = [(1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0), (0, -1, 0)];

    private const int Down = 5;

    /// <summary>Whether a cell of <paramref name="id"/> and <paramref name="state"/> is a log a pile is stacked from: a
    /// whole log (a placed one, or a full-girth trunk cell), never a branch or a twig of a tree.</summary>
    public static bool IsLog(ushort id, byte state) => ContentRegistry.IsInTag(LogTag, id) && WoodState.IsFullCube(state);

    /// <summary>Whether <paramref name="id"/> seals the face <paramref name="face"/> (an index into <see cref="Faces"/>) of
    /// a pile: a cover block, or on the underside any full solid block.</summary>
    public static bool Seals(ushort id, int face) =>
        ContentRegistry.IsInTag(CoverTag, id)
        || (face == Down && BlockType.SolidById[id] && BlockType.FullCubeById[id]);

    /// <summary>
    /// The logs joined face to face to the log at <paramref name="start"/>, the start first and then by distance from it,
    /// into <paramref name="logs"/> (cleared first), stopping once it holds more than <see cref="CharcoalConfig.MaxLogs"/>.
    /// False when the start is no log or a cell on the way is unloaded.
    /// </summary>
    public static bool TryGather(ChunkManager chunks, (int X, int Y, int Z) start, List<(int X, int Y, int Z)> logs)
    {
        logs.Clear();
        if (!chunks.TryGetCell(start.X, start.Y, start.Z, out var id, out var state) || !IsLog(id, state)) return false;
        var seen = new HashSet<(int X, int Y, int Z)> { start };
        var queue = new Queue<(int X, int Y, int Z)>();
        queue.Enqueue(start);
        while (queue.Count > 0 && seen.Count <= CharcoalConfig.MaxLogs)
        {
            var cell = queue.Dequeue();
            foreach (var (dx, dy, dz) in Faces)
            {
                var next = (cell.X + dx, cell.Y + dy, cell.Z + dz);
                if (seen.Contains(next)) continue;
                if (!chunks.TryGetCell(next.Item1, next.Item2, next.Item3, out var nextId, out var nextState)) return false;
                if (!IsLog(nextId, nextState)) continue;
                seen.Add(next);
                queue.Enqueue(next);
            }
        }
        logs.AddRange(seen.OrderBy(c => DistanceSquared(c, start)).ThenBy(c => c.X).ThenBy(c => c.Y).ThenBy(c => c.Z));
        return true;
    }

    /// <summary>
    /// How many faces round the <paramref name="logs"/> that are still logs stand open: neither another of them nor a
    /// block that seals it (<see cref="Seals"/>). Null when a cell it needs is unloaded. <paramref name="remaining"/> is
    /// how many of the logs still stand.
    /// </summary>
    public static int? OpenFaces(ChunkManager chunks, IReadOnlyList<(int X, int Y, int Z)> logs,
        HashSet<(int X, int Y, int Z)> set, out int remaining)
    {
        remaining = 0;
        var open = 0;
        foreach (var cell in logs)
        {
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state)) return null;
            if (!IsLog(id, state)) continue;
            remaining++;
            for (var face = 0; face < Faces.Length; face++)
            {
                var (dx, dy, dz) = Faces[face];
                var next = (cell.X + dx, cell.Y + dy, cell.Z + dz);
                if (!chunks.TryGetCell(next.Item1, next.Item2, next.Item3, out var nextId, out var nextState)) return null;
                if (set.Contains(next) && IsLog(nextId, nextState)) continue;
                if (!Seals(nextId, face)) open++;
            }
        }
        return open;
    }

    /// <summary>Whether <paramref name="cell"/> is one of the pile's logs or a block against one: what the look-at label
    /// names the pile for.</summary>
    public static bool Touches(HashSet<(int X, int Y, int Z)> set, (int X, int Y, int Z) cell)
    {
        if (set.Contains(cell)) return true;
        foreach (var (dx, dy, dz) in Faces)
            if (set.Contains((cell.X + dx, cell.Y + dy, cell.Z + dz))) return true;
        return false;
    }

    private static int DistanceSquared((int X, int Y, int Z) a, (int X, int Y, int Z) b) =>
        (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z);
}
