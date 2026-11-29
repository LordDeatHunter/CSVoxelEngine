using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Power;

/// <summary>One power block as the solver sees it: its cell, block id, profile and axis (0 x, 1 y, 2 z).</summary>
public readonly record struct PowerCell((int X, int Y, int Z) Cell, ushort Id, PowerProfile Profile, int Axis);

/// <summary>One connected run of power blocks: its cells and the key that names it on the wire (its lowest cell).</summary>
public sealed class PowerNetwork
{
    public PowerNetwork((int X, int Y, int Z) key, List<PowerCell> cells)
    {
        Key = key;
        Cells = cells;
    }

    /// <summary>The network's lowest cell (by x, then y, then z): the same on every side that sees the same cells.</summary>
    public (int X, int Y, int Z) Key { get; }

    /// <summary>Every block of the network.</summary>
    public List<PowerCell> Cells { get; }

    /// <summary>Speed now (0 still), the server's in multiplayer.</summary>
    public float Speed { get; set; }

    /// <summary>How far round it has turned, radians, for the looks.</summary>
    public float Angle { get; set; }
}

/// <summary>
/// The power networks of a set of power blocks, GL-free and deterministic (plans/TODO.md P-19): a block joins the block
/// in the next cell along its own axis, either way, when that block lies along the same axis, so a shaft carries the turn
/// end to end and a crank or a wheel on a shaft's end drives it, but two shafts side by side never touch; a machine also
/// takes a shaft's end against any of its sides, whatever its own axis (<see cref="Joins"/>). A network's key
/// is its lowest cell, so a client that mirrors the cells finds the same networks and keys as the server and takes only
/// their speeds off the wire.
/// </summary>
public static class PowerNetworks
{
    /// <summary>The axis (0 x, 1 y, 2 z) a power block with state <paramref name="state"/> lies along: an upright one
    /// (<c>Placement.UprightHollow</c>, bit 2) along y, else north and south along z and west and east along x.</summary>
    public static int AxisOf(byte state) => (state & 4) != 0 ? 1 : (state & 3) < 2 ? 2 : 0;

    /// <summary>The unit step along axis <paramref name="axis"/>.</summary>
    public static (int X, int Y, int Z) Step(int axis) => axis switch
    {
        0 => (1, 0, 0),
        1 => (0, 1, 0),
        _ => (0, 0, 1),
    };

    /// <summary>The unit vector along axis <paramref name="axis"/>.</summary>
    public static Vector3 Direction(int axis)
    {
        var (x, y, z) = Step(axis);
        return new Vector3(x, y, z);
    }

    /// <summary>Splits <paramref name="cells"/> into networks, each at most <see cref="PowerConfig.MaxNetworkCells"/>
    /// long, in the order of their keys.</summary>
    public static List<PowerNetwork> Build(IReadOnlyDictionary<(int X, int Y, int Z), PowerCell> cells)
    {
        var networks = new List<PowerNetwork>();
        var seen = new HashSet<(int X, int Y, int Z)>();
        var queue = new Queue<(int X, int Y, int Z)>();
        var starts = new List<(int X, int Y, int Z)>(cells.Keys);
        starts.Sort(Compare);
        foreach (var start in starts)
        {
            if (!seen.Add(start)) continue;
            var members = new List<PowerCell>();
            queue.Enqueue(start);
            while (queue.Count > 0 && members.Count < PowerConfig.MaxNetworkCells)
            {
                var at = queue.Dequeue();
                var cell = cells[at];
                members.Add(cell);
                for (var axis = 0; axis < 3; axis++)
                {
                    var (sx, sy, sz) = Step(axis);
                    foreach (var sign in Signs)
                    {
                        var next = (at.X + sx * sign, at.Y + sy * sign, at.Z + sz * sign);
                        if (seen.Contains(next) || !cells.TryGetValue(next, out var other) || !Joins(cell, other, axis))
                            continue;
                        seen.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }
            queue.Clear();
            var key = members[0].Cell;
            foreach (var member in members)
                if (Compare(member.Cell, key) < 0) key = member.Cell;
            networks.Add(new PowerNetwork(key, members));
        }
        return networks;
    }

    private static readonly int[] Signs = [1, -1];

    /// <summary>
    /// Whether two power blocks in neighboring cells along <paramref name="axis"/> join: when both lie along it (end to
    /// end), or when one is a machine and the other lies along it (a shaft's end against any side of a machine, whichever
    /// way the machine was placed, so a machine between two shafts on different axes links them). Symmetric.
    /// </summary>
    public static bool Joins(PowerCell a, PowerCell b, int axis)
    {
        var aAlong = a.Axis == axis;
        var bAlong = b.Axis == axis;
        if (aAlong && bAlong) return true;
        var aMachine = a.Profile.Kind == PowerKind.Machine;
        var bMachine = b.Profile.Kind == PowerKind.Machine;
        return (aMachine && !bMachine && bAlong) || (bMachine && !aMachine && aAlong);
    }

    private static int Compare((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        if (a.X != b.X) return a.X.CompareTo(b.X);
        if (a.Y != b.Y) return a.Y.CompareTo(b.Y);
        return a.Z.CompareTo(b.Z);
    }
}
