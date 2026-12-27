using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// Walks the floors of an island's caves as a player does, never more than a block up or down and with room for a body, to
/// tell whether every chamber is reached from the mouth and left again. Pure.
/// </summary>
internal static class SkyCaveWalk
{
    /// <summary>The cells of air a body needs.</summary>
    private const int Body = 2;

    /// <summary>Whether the floor at <paramref name="from"/> (the cell of a visitor's feet) joins the middle of every chamber.</summary>
    internal static bool ReachesAll(SkyCaves caves, (int X, int Y, int Z) from)
    {
        var seen = Reach(caves, from);
        foreach (var chamber in caves.Chambers)
        {
            var reached = false;
            foreach (ref readonly var space in caves.At(chamber.X, chamber.Z))
                reached |= space.HasFloor && Math.Abs(space.Floor - chamber.Y) <= 3 && seen.Contains((chamber.X, space.Floor, chamber.Z));
            if (!reached) return false;
        }

        return true;
    }

    /// <summary>Every floor a walk from the visitor's cell reaches, by its highest cell.</summary>
    internal static HashSet<(int X, int Y, int Z)> Reach(SkyCaves caves, (int X, int Y, int Z) from)
    {
        (int X, int Y, int Z) start = (from.X, from.Y - 1, from.Z);
        var seen = new HashSet<(int X, int Y, int Z)> { start };
        var open = new Queue<(int X, int Y, int Z)>(seen);
        while (open.TryDequeue(out var at))
        {
            var ceiling = CeilingOver(caves, at);
            foreach (var (x, z) in (ReadOnlySpan<(int, int)>)[(at.X + 1, at.Z), (at.X - 1, at.Z), (at.X, at.Z + 1), (at.X, at.Z - 1)])
                foreach (ref readonly var space in caves.At(x, z))
                {
                    if (!space.HasFloor || Math.Abs(space.Floor - at.Y) > 1) continue;
                    var over = Math.Min(ceiling, space.HasCeiling ? space.Ceiling : int.MaxValue);
                    if (over - Math.Max(at.Y, space.Floor) - 1 >= Body && seen.Add((x, space.Floor, z))) open.Enqueue((x, space.Floor, z));
                }
        }

        return seen;
    }

    private static int CeilingOver(SkyCaves caves, (int X, int Y, int Z) at)
    {
        foreach (ref readonly var space in caves.At(at.X, at.Z))
            if (space.Floor == at.Y) return space.HasCeiling ? space.Ceiling : int.MaxValue;
        return int.MinValue;
    }
}
