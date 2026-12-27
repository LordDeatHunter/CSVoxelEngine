using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Electricity;

/// <summary>
/// Splits electric blocks and the joins between them into networks, GL-free and deterministic. Each network becomes a
/// tree over its best conductors, so where two ways lead to the same block the thicker one carries the power and what goes
/// through a wire is what its branch asks for.
/// </summary>
public static class ElectricNetworks
{
    /// <summary>One join of two blocks and the most it carries (<see cref="float.PositiveInfinity"/> for a connector on the
    /// block it stands on).</summary>
    public readonly record struct Join((int X, int Y, int Z) A, (int X, int Y, int Z) B, float Limit);

    /// <summary>The networks of <paramref name="nodes"/>; a join to a block that is not among them (its chunk is not
    /// loaded) is left out, so the loaded part of a network runs on its own.</summary>
    public static List<ElectricNetwork> Build(IReadOnlyDictionary<(int X, int Y, int Z), ElectricNode> nodes, IEnumerable<Join> joins)
    {
        var branches = nodes.Keys.ToDictionary(cell => cell, _ => new List<Join>());
        var roots = nodes.Keys.ToDictionary(cell => cell, cell => cell);
        foreach (var join in joins.Where(j => nodes.ContainsKey(j.A) && nodes.ContainsKey(j.B)).OrderByDescending(j => j.Limit))
        {
            var (a, b) = (RootOf(join.A), RootOf(join.B));
            if (a == b) continue;
            roots[a] = b;
            branches[join.A].Add(join);
            branches[join.B].Add(join);
        }

        var networks = new List<ElectricNetwork>();
        var seen = new HashSet<(int X, int Y, int Z)>();
        foreach (var start in nodes.Keys.Order())
            if (seen.Add(start))
                networks.Add(Grow(start));
        return networks;

        (int X, int Y, int Z) RootOf((int X, int Y, int Z) cell)
        {
            while (roots[cell] != cell) cell = roots[cell] = roots[roots[cell]];
            return cell;
        }

        ElectricNetwork Grow((int X, int Y, int Z) start)
        {
            List<ElectricNode> members = [nodes[start]];
            List<int> parents = [0];
            List<float> limits = [float.PositiveInfinity];
            for (var i = 0; i < members.Count; i++)
                foreach (var join in branches[members[i].Cell])
                {
                    var next = join.A == members[i].Cell ? join.B : join.A;
                    if (!seen.Add(next)) continue;
                    members.Add(nodes[next]);
                    parents.Add(i);
                    limits.Add(join.Limit);
                }
            return new ElectricNetwork(members, [.. parents], [.. limits]);
        }
    }
}
