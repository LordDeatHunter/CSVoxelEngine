using System;
using System.Collections.Generic;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// Shapes one balancing stone cell by cell, in rows over the ground (<c>dy</c> 1 is the first): a boulder on a point, a
/// stack of flat stones, standing stones or a wind-worn arch (<see cref="Carve"/>). Only cells that are free are taken, and
/// the first row reaches down to lower ground beside it, so nothing hovers. One owner, thrown away after the one stone.
/// </summary>
internal sealed class StoneCarver(int x, int ground, int z, ulong hash, Func<int, int, int, bool> isFree)
{
    private static readonly ushort Rock = ContentRegistry.RequireBlock("weathered_skystone").Id;
    private static readonly ushort Post = ContentRegistry.RequireBlock("weathered_skystone_wall").Id;
    private static readonly ushort Slab = ContentRegistry.RequireBlock("weathered_skystone_slab").Id;

    private const int Reach = SkyGroundConfig.StoneReach;

    private readonly Dictionary<(int X, int Y, int Z), ushort> _cells = new();
    private readonly SplitMix64 _rng = new(hash);

    /// <summary>Carves the kind of stone the 0..1 <paramref name="kind"/> picks and returns how far its foot reaches.</summary>
    internal float Carve(float kind) => kind switch
    {
        < 0.42f => Boulder(),
        < 0.68f => Stack(),
        < 0.86f => Standing(),
        _ => Arch(),
    };

    /// <summary>Every cell carved that hangs together with one resting on the ground, in a fixed order.</summary>
    internal (int X, int Y, int Z, ushort Block)[] Cells()
    {
        DropLooseCells();
        var cells = new List<(int X, int Y, int Z, ushort Block)>(_cells.Count);
        foreach (var ((cx, cy, cz), block) in _cells) cells.Add((cx, cy, cz, block));
        cells.Sort(static (a, b) => (a.Y, a.X, a.Z).CompareTo((b.Y, b.X, b.Z)));
        return cells.ToArray();
    }

    // Where land or a neighbor's rock took the cells between, what is left over them would hover
    private void DropLooseCells()
    {
        var held = new HashSet<(int X, int Y, int Z)>();
        var open = new Stack<(int X, int Y, int Z)>();
        foreach (var at in _cells.Keys)
            if (at.Y <= ground + 1) open.Push(at);
        while (open.TryPop(out var at))
        {
            if (!_cells.ContainsKey(at) || !held.Add(at)) continue;
            for (var dx = -1; dx <= 1; dx++)
            for (var dy = -1; dy <= 1; dy++)
            for (var dz = -1; dz <= 1; dz++)
                open.Push((at.X + dx, at.Y + dy, at.Z + dz));
        }

        foreach (var at in new List<(int X, int Y, int Z)>(_cells.Keys))
            if (!held.Contains(at)) _cells.Remove(at);
    }

    // The highest row carved so far in the column (dx, dz) from the middle
    private int TopOver(int dx, int dz)
    {
        var dy = SkyGroundConfig.StoneMaxHeight;
        while (dy > 0 && !_cells.ContainsKey((x + dx, ground + dy, z + dz))) dy--;
        return dy;
    }

    // A great boulder, a little off its middle, on a point one block wide or thinner
    private float Boulder()
    {
        var neck = _rng.NextInt(2, 4);
        var post = _rng.NextFloat() < 0.6f ? Post : Rock;
        for (var dy = 1; dy <= neck; dy++) Set(0, dy, 0, post);
        float rx = _rng.NextFloat(2.3f, 4.3f), rz = _rng.NextFloat(2.3f, 4.3f), ry = _rng.NextFloat(1.7f, 3.1f);
        float ox = _rng.NextFloat(-1f, 1f), oz = _rng.NextFloat(-1f, 1f);
        Blob(ox, neck + 0.5f + ry, oz, rx, ry, rz);
        // One in three carries a second, small stone on its back
        if (_rng.NextFloat() < 0.34f)
        {
            int px = (int)MathF.Round(ox), pz = (int)MathF.Round(oz), back = TopOver(px, pz);
            Set(px, back + 1, pz, Post);
            Blob(px, back + 2.8f, pz, 1.5f, 1.1f, 1.3f);
        }

        return 1f;
    }

    // Flat stones one on the other, each a little beside the one under it
    private float Stack()
    {
        var count = _rng.NextInt(3, 7);
        float dy = 0.5f, ox = 0f, oz = 0f, foot = 0f;
        for (var i = 0; i < count; i++)
        {
            var radius = MathUtils.Lerp(3f, 1.1f, i / (float)(count - 1)) * _rng.NextFloat(0.75f, 1.2f);
            var half = i == count - 1 ? 0.5f : _rng.NextFloat() < 0.45f ? 1f : 0.5f;
            Blob(ox, dy + half, oz, radius, half + 0.25f, radius * _rng.NextFloat(0.75f, 1.1f));
            if (i == 0) foot = radius;
            dy += 2f * half;
            ox = Math.Clamp(ox + _rng.NextFloat(-0.8f, 0.8f), -1.4f, 1.4f);
            oz = Math.Clamp(oz + _rng.NextFloat(-0.8f, 0.8f), -1.4f, 1.4f);
        }

        Set((int)MathF.Round(ox), (int)dy + 1, (int)MathF.Round(oz), Slab);
        return foot + 0.5f;
    }

    // One to three upright stones that lean a little, the first the tallest
    private float Standing()
    {
        var count = _rng.NextInt(1, 4);
        var turn = _rng.NextFloat() * MathF.Tau;
        for (var i = 0; i < count; i++)
        {
            var away = i == 0 ? 0f : _rng.NextFloat(3f, 4f);
            var angle = turn + i * 2.3f;
            int px = (int)MathF.Round(MathF.Cos(angle) * away), pz = (int)MathF.Round(MathF.Sin(angle) * away);
            Monolith(px, pz, i == 0 ? _rng.NextInt(6, 11) : _rng.NextInt(2, 6));
        }

        return count == 1 ? 1.5f : 3.5f;
    }

    private void Monolith(int px, int pz, int height)
    {
        int wide = _rng.NextInt(1, 3), deep = height > 5 ? 1 : 0;
        if ((_rng.NextULong() & 1) == 0) (wide, deep) = (deep, wide);
        var leanRow = height * 2 / 3 + _rng.NextInt(0, 2);
        int leanX = _rng.NextInt(-1, 2), leanZ = leanX == 0 ? _rng.NextInt(-1, 2) : 0;
        for (var dy = 1; dy <= height; dy++)
        for (var dx = 0; dx <= wide; dx++)
        for (var dz = 0; dz <= deep; dz++)
        {
            // Its head is broken off at a slant
            if (dy > height - dx - dz) continue;
            var leans = dy > leanRow && height > 4;
            Set(px + dx + (leans ? leanX : 0), dy, pz + dz + (leans ? leanZ : 0), Rock);
        }
    }

    // A half ring the wind has worn thin at the crown, along x or z
    private float Arch()
    {
        var alongX = (_rng.NextULong() & 1) == 0;
        float half = _rng.NextFloat(3.4f, 4.6f), height = _rng.NextFloat(4.5f, 8f);
        var lean = _rng.NextFloat(-0.12f, 0.12f);
        for (var dy = 1; dy <= (int)height + 2; dy++)
        for (var du = -Reach; du <= Reach; du++)
        for (var dw = -1; dw <= 1; dw++)
        {
            var u = (du - lean * dy) / half;
            var v = (dy - 0.5f) / height;
            var off = MathF.Abs(MathF.Sqrt(u * u + v * v) - 1f) * MathF.Min(half, height);
            // Thick at the feet, one block at the crown
            var thick = MathUtils.Lerp(1.45f, 0.75f, v) + Rough(du, dy, dw) * 0.3f;
            if (MathF.Sqrt(off * off + dw * dw * 0.8f) > thick) continue;
            if (alongX) Set(du, dy, dw, Rock);
            else Set(dw, dy, du, Rock);
        }

        return half + 1f;
    }

    private void Blob(float cx, float cy, float cz, float rx, float ry, float rz)
    {
        for (var dy = Math.Max(1, (int)(cy - ry) - 1); dy <= cy + ry + 1f; dy++)
        for (var dx = -Reach; dx <= Reach; dx++)
        for (var dz = -Reach; dz <= Reach; dz++)
        {
            float a = (dx - cx) / rx, b = (dy - cy) / ry, c = (dz - cz) / rz;
            if (a * a + b * b + c * c <= 1f + Rough(dx, dy, dz) * 0.16f) Set(dx, dy, dz, Rock);
        }
    }

    // -1..1 of the cell, the same for every two cells side by side, so a chip is never one block alone
    private float Rough(int dx, int dy, int dz) =>
        2f * SplitMix64.Unit(SplitMix64.Mix(hash ^ ((ulong)(uint)((dx + 32) >> 1) << 20) ^ ((ulong)(uint)(dy >> 1) << 10) ^ (uint)((dz + 32) >> 1)), 0) - 1f;

    private void Set(int dx, int dy, int dz, ushort block)
    {
        if (Math.Abs(dx) > Reach || Math.Abs(dz) > Reach || dy > SkyGroundConfig.StoneMaxHeight) return;
        var y = ground + dy;
        if (!isFree(x + dx, y, z + dz)) return;
        _cells.TryAdd((x + dx, y, z + dz), block);
        if (dy != 1) return;
        for (var under = y - 1; under >= ground - SkyGroundConfig.StoneMaxSlope && isFree(x + dx, under, z + dz); under--)
            _cells.TryAdd((x + dx, under, z + dz), block);
    }
}
