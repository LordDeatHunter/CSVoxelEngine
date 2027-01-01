using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// Finds the ways of an island's caves through its rock (<see cref="SkyCaveRock"/>): the cheapest walk over the lattice,
/// where a noise makes some rock dear, so a way winds. A step climbs or falls a row at most, a chamber is entered on its own
/// level, and rock <paramref name="taken"/> by another way is gone round. Pure; its scratch is per thread.
/// </summary>
internal sealed class SkyCavePaths(SkyCaveRock rock, List<SkyCaveChamber> chambers, Func<int, int, int, bool> taken, ulong hash, float winding)
{
    private const int MostSteps = 6000;

    // How many nodes of its own track a way keeps clear of
    private const int OwnTrack = 14;

    // The search leans toward the goal by the price of middling rock: a little less winding for far fewer steps
    private readonly float _lean = 1f + 0.4f * winding;

    // One thread's search: a node is known when its mark is the search's own
    private sealed class Scratch
    {
        internal float[] Cost = [];
        internal int[] From = [];
        internal int[] Mark = [];
        internal int Search;
        internal readonly PriorityQueue<int, float> Open = new();
    }

    [ThreadStatic] private static Scratch? t_scratch;

    private readonly float _offset = SplitMix64.Unit(hash, 0) * 4000f;

    /// <summary>The cells of a way between two nodes, both included, or null where there is none.</summary>
    internal List<(float X, float Y, float Z)>? Find(int from, int to)
    {
        var scratch = t_scratch ??= new Scratch();
        var count = rock.SizeX * rock.SizeZ * rock.Rows;
        if (scratch.Cost.Length < count)
            (scratch.Cost, scratch.From, scratch.Mark, scratch.Search) = (new float[count], new int[count], new int[count], 0);
        var (cost, back, mark, search) = (scratch.Cost, scratch.From, scratch.Mark, ++scratch.Search);
        var open = scratch.Open;
        open.Clear();
        (cost[from], back[from], mark[from]) = (0f, -1, search);
        open.Enqueue(from, 0f);
        var goal = rock.CellOf(to);
        for (var steps = 0; steps < MostSteps && open.TryDequeue(out var node, out var estimate); steps++)
        {
            if (node == to) return Trace(back, to);
            var at = rock.CellOf(node);
            // A dearer copy of a node already left
            if (estimate > cost[node] + _lean * Between(at, goal) + 0.01f) continue;
            var price = PriceAt(at);
            var column = node / rock.Rows;
            int gx = column / rock.SizeZ, gz = column % rock.SizeZ, row = node % rock.Rows;
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if ((dx, dz) == (0, 0)) continue;
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (!rock.IsDeep(gx + dx, gz + dz, row + dy)) continue;
                    var next = rock.NodeOf(gx + dx, gz + dz, row + dy);
                    var length = SkyCaveRock.Step * MathF.Sqrt(dx * dx + dz * dz + 0.25f * dy * dy);
                    var total = cost[node] + length * price;
                    if (mark[next] == search && cost[next] <= total) continue;
                    var cell = rock.CellOf(next);
                    if (!IsFree(cell) || Crosses(back, node, cell)) continue;
                    (cost[next], back[next], mark[next]) = (total, node, search);
                    open.Enqueue(next, total + _lean * Between(cell, goal));
                }
            }
        }

        return null;
    }

    // Whether a way that came to a node over the ones behind it would run on close over or under itself
    private bool Crosses(int[] back, int node, (int X, int Y, int Z) cell)
    {
        for (var i = 0; i < OwnTrack && node >= 0; i++, node = back[node])
        {
            var (x, y, z) = rock.CellOf(node);
            var rows = Math.Abs(cell.Y - y);
            if (rows > 2 && rows < SkyCaveConfig.Headroom + SkyCaveConfig.Base && Square(cell.X - x) + Square(cell.Z - z) < 64f) return true;
        }

        return false;
    }

    private float PriceAt((int X, int Y, int Z) at) => 1f + winding * (0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise(
        at.X * 2.6f + _offset + at.Y * 1.9f, at.Z * 2.6f - _offset + at.Y * 1.3f));

    /// <summary>Whether a way may pass the cell: not over or under a chamber, nor close over or under another way.</summary>
    internal bool IsFree((int X, int Y, int Z) cell)
    {
        foreach (var chamber in chambers)
            if (cell.Y != chamber.Y && cell.Y > chamber.Y - 12 && cell.Y < chamber.Y + chamber.Height + 10
                && Square(cell.X - chamber.X) + Square(cell.Z - chamber.Z) < Square(chamber.Radius + 2f)) return false;
        return !taken(cell.X, cell.Y, cell.Z);
    }

    private List<(float X, float Y, float Z)> Trace(int[] back, int node)
    {
        var way = new List<(float, float, float)>();
        for (; node >= 0; node = back[node])
        {
            var (x, y, z) = rock.CellOf(node);
            way.Add((x, y, z));
        }

        way.Reverse();
        return way;
    }

    private static float Between((int X, int Y, int Z) a, (int X, int Y, int Z) b) =>
        MathF.Sqrt(Square(a.X - b.X) + Square(a.Y - b.Y) + Square(a.Z - b.Z));

    private static float Square(float v) => v * v;
}
