using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Trees.Logics;

/// <summary>
/// The whole skeleton of one gnarled tree (<see cref="GnarledGrowthLogic"/>), worked out from its root cell and its
/// energy: a trunk that bows out one way and back the other, limbs that leave its top on every side, climb a little and
/// run out level, and short boughs off both sides of each limb, so the leaf pads at their ends close into one wide flat
/// crown. The cells are in growing order, a parent always before its children, and none is more steps from the root than
/// the tree has energy. A pure function of its arguments and carries no world seed, so worldgen, reactive growth and a
/// tree rebuilt from the world agree on it.
/// </summary>
internal sealed class GnarledTreePlan
{
    /// <summary>One cell of the skeleton, relative to the root, the cell it grows from and its steps from the root.</summary>
    internal readonly record struct Cell(int X, int Y, int Z, int Parent, int Depth);

    /// <summary>The share of the tree's energy its trunk climbs, and that a limb climbs over the trunk.</summary>
    private const float TrunkShare = 0.42f;
    private const float RiseShare = 0.12f;

    /// <summary>How far the trunk bows off its root column at most, and a limb runs out, blocks.</summary>
    private const float MaxBow = 4.4f;
    private const float MaxLimb = 11f;

    /// <summary>The farthest any cell of a plan lies from the root column.</summary>
    internal const int MaxSpread = 17;

    private const ulong Salt = 0x6A4B_1E57UL;

    private readonly List<Cell> _cells = [new Cell(0, 0, 0, -1, 0)];
    private readonly Dictionary<long, int> _at = new() { [CellKey.Pack(0, 0, 0)] = 0 };
    private readonly int _energy;

    private GnarledTreePlan(int energy) => _energy = energy;

    /// <summary>The skeleton in growing order; the root first.</summary>
    internal IReadOnlyList<Cell> Cells => _cells;

    /// <summary>The highest cell of a tree of <paramref name="energy"/> over its root.</summary>
    internal static int HeightOf(int energy) => TrunkOf(energy) + RiseOf(energy);

    private static int TrunkOf(int energy) => (int)(energy * TrunkShare);
    private static int RiseOf(int energy) => Math.Max(1, (int)(energy * RiseShare));

    internal static GnarledTreePlan Build(int rootX, int rootY, int rootZ, int lowestBranch, int energy)
    {
        var plan = new GnarledTreePlan(energy);
        var rng = new SplitMix64(SplitMix64.Mix(SplitMix64.Hash(rootX, rootZ, rootY) ^ Salt) + (ulong)energy);
        var trunk = plan.Trunk(rng, lowestBranch);
        var limbs = 4 + (int)(rng.NextFloat() * 3f);
        var turn = rng.NextFloat() * MathF.Tau;
        for (var i = 0; i < limbs; i++)
        {
            // The first limbs leave the very top, the rest a few cells under it
            var from = trunk[Math.Max(lowestBranch, trunk.Count - 1 - Math.Max(0, i - 1) * 2)];
            plan.Limb(rng, from, turn + (i + 0.5f * (rng.NextFloat() - 0.5f)) * MathF.Tau / limbs);
        }
        return plan;
    }

    // The trunk's cells by height: up, and a step aside wherever its bow has moved half a block on
    private List<int> Trunk(SplitMix64 rng, int lowestBranch)
    {
        var top = Math.Max(TrunkOf(_energy), lowestBranch + 1);
        var angle = rng.NextFloat() * MathF.Tau;
        var bend = angle + MathF.PI * (0.35f + 0.5f * rng.NextFloat()) * (rng.NextFloat() < 0.5f ? -1f : 1f);
        var bow = MaxBow * (0.6f + 0.4f * rng.NextFloat());
        List<int> byHeight = [0];
        var at = 0;
        for (var y = 1; y <= top; y++)
        {
            at = Add(at, 0, 1, 0);
            if (y >= lowestBranch && y < top)
            {
                // Out along the first heading, then round toward the second
                var t = (y - lowestBranch) / (float)(top - lowestBranch);
                var toX = bow * (MathF.Sin(t * MathF.PI * 0.62f) * MathF.Cos(angle) + t * t * 0.7f * MathF.Cos(bend));
                var toZ = bow * (MathF.Sin(t * MathF.PI * 0.62f) * MathF.Sin(angle) + t * t * 0.7f * MathF.Sin(bend));
                float offX = toX - _cells[at].X, offZ = toZ - _cells[at].Z;
                if (MathF.Max(MathF.Abs(offX), MathF.Abs(offZ)) > 0.5f)
                    at = MathF.Abs(offX) >= MathF.Abs(offZ) ? Add(at, Math.Sign(offX), 0, 0) : Add(at, 0, 0, Math.Sign(offZ));
            }
            byHeight.Add(at);
        }
        return byHeight;
    }

    // A limb: climbs most of its rise near the trunk, then runs level, a bough to each side every few cells
    private void Limb(SplitMix64 rng, int from, float angle)
    {
        var length = MaxLimb * (0.72f + 0.28f * rng.NextFloat()) * MathF.Min(1f, _energy / 48f);
        var rise = Math.Max(1, (int)MathF.Round(RiseOf(_energy) * (0.45f + 0.55f * rng.NextFloat())));
        var curl = (rng.NextFloat() - 0.5f) * 0.09f;
        float x = _cells[from].X, z = _cells[from].Z;
        var baseY = _cells[from].Y;
        var at = from;
        var side = rng.NextFloat() < 0.5f ? 1f : -1f;
        for (var run = 1; run <= length; run++)
        {
            angle += curl;
            x += MathF.Cos(angle);
            z += MathF.Sin(angle);
            var next = StepTo(at, (int)MathF.Round(x), (int)MathF.Round(z));
            if (next < 0) return;
            at = next;
            var up = (int)MathF.Round(rise * MathF.Sqrt(MathF.Min(1f, run / (length * 0.7f))));
            if (_cells[at].Y - baseY < up && Add(at, 0, 1, 0) is var climbed && climbed >= 0) at = climbed;
            if (run < 3 || run % 2 == 0) continue;
            Bough(rng, at, angle + side * (0.9f + 0.5f * rng.NextFloat()), 2 + (int)(rng.NextFloat() * 2.99f));
            side = -side;
        }
    }

    private void Bough(SplitMix64 rng, int from, float angle, int length)
    {
        float x = _cells[from].X, z = _cells[from].Z;
        var at = from;
        for (var run = 0; run < length; run++)
        {
            x += MathF.Cos(angle);
            z += MathF.Sin(angle);
            var next = StepTo(at, (int)MathF.Round(x), (int)MathF.Round(z));
            if (next < 0) return;
            at = next;
        }
        if (rng.NextFloat() < 0.4f) Add(at, 0, 1, 0);
    }

    // Walks level from a cell to the column (x, z), one face step at a time; -1 where the way is too long
    private int StepTo(int at, int x, int z)
    {
        while (at >= 0 && (_cells[at].X != x || _cells[at].Z != z))
            at = _cells[at].X != x ? Add(at, Math.Sign(x - _cells[at].X), 0, 0) : Add(at, 0, 0, Math.Sign(z - _cells[at].Z));
        return at;
    }

    // The cell one step off a parent: a new one, or the one already there, so limbs that meet run on as one. -1 past the
    // tree's energy or its spread
    private int Add(int parent, int dx, int dy, int dz)
    {
        var from = _cells[parent];
        int x = from.X + dx, y = from.Y + dy, z = from.Z + dz;
        var key = CellKey.Pack(x, y, z);
        if (_at.TryGetValue(key, out var there)) return there;
        if (from.Depth >= _energy || Math.Max(Math.Abs(x), Math.Abs(z)) > MaxSpread) return -1;
        _at.Add(key, _cells.Count);
        _cells.Add(new Cell(x, y, z, parent, from.Depth + 1));
        return _cells.Count - 1;
    }
}
