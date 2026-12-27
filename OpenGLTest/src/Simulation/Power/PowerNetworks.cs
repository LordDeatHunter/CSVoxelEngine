using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Simulation.Power;

/// <summary>One power block as the solver sees it: its cell, block id, profile, axis (0 x, 1 y, 2 z) and state byte.
/// A cell of a machine structure (a multiblock) names its <see cref="Anchor"/>: every cell of one structure joins the
/// others and takes a shaft's end like a machine, and only the anchor works and draws.</summary>
public readonly record struct PowerCell((int X, int Y, int Z) Cell, ushort Id, PowerProfile Profile, int Axis, byte State = 0,
    (int X, int Y, int Z)? Anchor = null)
{
    /// <summary>Whether it is a machine that works (not a cell of a structure other than its anchor).</summary>
    public bool Works => Profile.Kind == PowerKind.Machine && (Anchor == null || Anchor == Cell);

    /// <summary>A clutch a right-click disengaged: it joins nothing.</summary>
    public bool IsOpenClutch => Profile.Kind == PowerKind.Clutch && (State & PowerProfile.ClutchOpenBit) != 0;

    /// <summary>Which way along its axis a gearbox's fast end lies (+1 or -1): its model's north face, the side it faces,
    /// the bottom when upright.</summary>
    public int FastSign => PowerNetworks.FastSignOf(State);
}

/// <summary>One connected run of power blocks: its cells, the key that names it on the wire (its lowest cell), each
/// cell's speed shift across the gearboxes and the load it carries.</summary>
public sealed class PowerNetwork
{
    public PowerNetwork((int X, int Y, int Z) key, List<PowerCell> cells, Dictionary<(int X, int Y, int Z), int> shifts,
        bool jammed)
    {
        Key = key;
        Cells = cells;
        Shifts = shifts;
        Jammed = jammed;
    }

    /// <summary>The network's lowest cell (by x, then y, then z): the same on every side that sees the same cells.</summary>
    public (int X, int Y, int Z) Key { get; }

    /// <summary>Every block of the network.</summary>
    public List<PowerCell> Cells { get; }

    /// <summary>Each cell's speed as a power of <see cref="PowerProfile.GearboxRatio"/> of the key cell's: 0 on the key's
    /// side of every gearbox, one more past each fast end, one less past each slow end. A gearbox counts as its slow end.</summary>
    public Dictionary<(int X, int Y, int Z), int> Shifts { get; }

    /// <summary>Whether its gearboxes disagree (a loop that comes back at another speed, or a shift past
    /// <see cref="PowerNetworks.MaxShift"/>): a jammed network never turns.</summary>
    public bool Jammed { get; }

    /// <summary>The key cell's speed now (0 still), the server's in multiplayer; a cell turns at
    /// <see cref="SpeedOf"/>.</summary>
    public float Speed { get; set; }

    /// <summary>The summed capacity of the sources running now (the server's in multiplayer).</summary>
    public float Capacity { get; set; }

    /// <summary>The summed draw of its machines (and the querns the ends of its blocks drive), each scaled by its ratio.</summary>
    public float Draw { get; set; }

    /// <summary>What its running sources put in together: each one's capacity times the speed it runs at itself, whatever
    /// the gearboxes make of that (authoritative side).</summary>
    public float Strength { get; set; }

    /// <summary>The share of <see cref="Strength"/> its load takes, 0..1: what an electric motor on it has to give.</summary>
    public float LoadShare => Strength > 0f ? MathUtils.Clamp01(Speed * Draw / Strength) : 0f;

    /// <summary>The share of its load its sources really turn, 0..1: below 1 only where gearboxes make its load turn faster
    /// than the sources behind it could pay for. A dynamo gives by it, so no set of gears makes more power than went
    /// in.</summary>
    public float DriveShare => Speed * Draw > 0f ? MathUtils.Clamp01(Strength / (Speed * Draw)) : 0f;

    /// <summary>Whether its draw is more than its running sources carry: a stalled network stands still.</summary>
    public bool Stalled { get; set; }

    /// <summary>How far round the key cell has turned, radians, for the looks; kept within
    /// <see cref="PowerNetworks.AnglePeriod"/> so every ratio's angle runs on without a jump.</summary>
    public float Angle { get; set; }

    /// <summary>How many times as fast as the key cell the cell turns.</summary>
    public float RatioOf((int X, int Y, int Z) cell) => MathF.ScaleB(1f, Shifts.GetValueOrDefault(cell));

    /// <summary>The speed the cell turns at.</summary>
    public float SpeedOf((int X, int Y, int Z) cell) => Speed * RatioOf(cell);
}

/// <summary>
/// The power networks of a set of power blocks, GL-free and deterministic (plans/TODO.md P-19): a block joins the block
/// in the next cell along its own axis, either way, when that block lies along the same axis, so a shaft carries the turn
/// end to end and a crank or a wheel on a shaft's end drives it, but two shafts side by side never touch; a machine also
/// takes a shaft's end against any of its sides, whatever its own axis (<see cref="Joins"/>), a hub joins on all six
/// sides and a disengaged clutch joins nothing. Across a gearbox the speed doubles toward its fast end
/// (<see cref="PowerNetwork.Shifts"/>). A network's key is its lowest cell, so a client that mirrors the cells finds the same networks, keys and shifts as the server and
/// takes only their speeds and capacities off the wire.
/// </summary>
public static class PowerNetworks
{
    /// <summary>The most gearbox steps a cell may lie from the key cell's speed, either way; past it the network jams.</summary>
    public const int MaxShift = 6;

    /// <summary>The period a network's angle wraps at: a whole turn of the slowest cell
    /// (<see cref="PowerProfile.GearboxRatio"/> to the <see cref="MaxShift"/>), so a cell's angle, the network's times its
    /// ratio, never jumps.</summary>
    public static readonly float AnglePeriod = MathF.Tau * MathF.Pow(PowerProfile.GearboxRatio, MaxShift);

    /// <summary>The axis (0 x, 1 y, 2 z) a power block with state <paramref name="state"/> lies along: an upright one
    /// (<c>Placement.UprightHollow</c>, bit 2) along y, else north and south along z and west and east along x.</summary>
    public static int AxisOf(byte state) => (state & 4) != 0 ? 1 : (state & 3) < 2 ? 2 : 0;

    /// <summary>Which way along its axis the authored north face of a block with state <paramref name="state"/> ends up
    /// (the way its model turns it, <c>HorizontalFacing</c>): +1 for south and east, -1 for north, west and upright (its
    /// bottom).</summary>
    public static int FastSignOf(byte state) => (state & 4) == 0 && (state & 1) != 0 ? 1 : -1;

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
    /// long, in the order of their keys, with each cell's shift and each network's machine draw.</summary>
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
            var shifts = new Dictionary<(int X, int Y, int Z), int> { [start] = 0 };
            var jammed = false;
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
                        if (!cells.TryGetValue(next, out var other) || !Joins(cell, other, axis)) continue;
                        var shift = shifts[at] + ShiftAcross(cell, other, axis, sign);
                        if (shifts.TryGetValue(next, out var known))
                        {
                            jammed |= known != shift;
                            continue;
                        }
                        if (seen.Contains(next)) continue;
                        jammed |= Math.Abs(shift) > MaxShift;
                        shifts[next] = shift;
                        seen.Add(next);
                        queue.Enqueue(next);
                    }
                }
            }
            if (queue.Count > 0)
            {
                // A run cut at the cell cap leaves shifts for the cells it queued but never took
                foreach (var left in queue) shifts.Remove(left);
                queue.Clear();
            }
            networks.Add(Finish(members, shifts, jammed));
        }
        return networks;
    }

    // Keys the network by its lowest cell and sums its machines' draw, each scaled by its ratio
    private static PowerNetwork Finish(List<PowerCell> members, Dictionary<(int X, int Y, int Z), int> shifts, bool jammed)
    {
        var key = members[0].Cell;
        foreach (var member in members)
            if (Compare(member.Cell, key) < 0) key = member.Cell;
        // The start is its lowest cell, so its shifts already count from the key
        var network = new PowerNetwork(key, members, shifts, jammed);
        foreach (var member in members)
            if (member.Works) network.Draw += member.Profile.Draw * network.RatioOf(member.Cell);
        return network;
    }

    private static readonly int[] Signs = [1, -1];

    /// <summary>
    /// Whether two power blocks in neighboring cells along <paramref name="axis"/> join: when both lie along it (end to
    /// end), or when one is a machine and the other lies along it (a shaft's end against any side of a machine, whichever
    /// way the machine was placed, so a machine between two shafts on different axes links them); a hub joins like a
    /// machine on all six sides and also joins a machine or another hub on any side, so it gives the turn out of every
    /// side; never through a disengaged clutch. Symmetric.
    /// </summary>
    public static bool Joins(PowerCell a, PowerCell b, int axis)
    {
        if (a.IsOpenClutch || b.IsOpenClutch) return false;
        if (a.Anchor != null && a.Anchor == b.Anchor) return true;
        var aAlong = a.Axis == axis;
        var bAlong = b.Axis == axis;
        if (aAlong && bAlong) return true;
        var aMachine = a.Profile.Kind == PowerKind.Machine;
        var bMachine = b.Profile.Kind == PowerKind.Machine;
        var aHub = a.Profile.Kind == PowerKind.Hub;
        var bHub = b.Profile.Kind == PowerKind.Hub;
        if (aHub && (bHub || bMachine || bAlong)) return true;
        if (bHub && (aMachine || aAlong)) return true;
        return (aMachine && !bMachine && bAlong) || (bMachine && !aMachine && aAlong);
    }

    /// <summary>
    /// How many gearbox steps faster <paramref name="to"/>, the next cell along <paramref name="axis"/> in direction
    /// <paramref name="sign"/>, turns than <paramref name="from"/>: one up out of a gearbox's fast end, one down into a
    /// gearbox through its fast end (a gearbox's own shift is its slow end's), both when two gearboxes meet.
    /// </summary>
    public static int ShiftAcross(PowerCell from, PowerCell to, int axis, int sign)
    {
        var shift = 0;
        if (from.Profile.Kind == PowerKind.Gearbox && from.Axis == axis && sign == from.FastSign) shift++;
        if (to.Profile.Kind == PowerKind.Gearbox && to.Axis == axis && -sign == to.FastSign) shift--;
        return shift;
    }

    private static int Compare((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        if (a.X != b.X) return a.X.CompareTo(b.X);
        if (a.Y != b.Y) return a.Y.CompareTo(b.Y);
        return a.Z.CompareTo(b.Z);
    }
}
