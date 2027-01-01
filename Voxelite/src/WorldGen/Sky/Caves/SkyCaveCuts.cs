using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// What an island's caves take out of it, column by column: first the cuts as each way and chamber makes them, then
/// (<see cref="Join"/>) the ones that meet joined, bottom up. One owner, not thread-safe.
/// </summary>
internal sealed class SkyCaveCuts
{
    /// <summary>One cut of a column in rows: the floor's highest cell, the ceiling's lowest and the surface of a pool.
    /// <see cref="Open"/> is a mouth's, whose rock may thin to nothing,
    /// <see cref="Chamber"/> a chamber's.</summary>
    internal struct Cut
    {
        internal int Floor, Ceiling, Water;
        internal bool Open, NoFloor, NoRoof, Chamber;
        // Which way made it, how far along that, and how near its middle line the column lies
        internal int Way, Along, Next;
        internal float Off;
    }

    private readonly SkyIslandBody _land;
    private readonly int _sizeX, _sizeZ;
    private readonly int[] _head;
    private readonly List<Cut> _cuts = [];

    internal SkyCaveCuts(SkyIslandBody land)
    {
        _land = land;
        (_sizeX, _sizeZ) = (land.MaxX - land.MinX + 1, land.MaxZ - land.MinZ + 1);
        _head = new int[_sizeX * _sizeZ];
        Array.Fill(_head, -1);
    }

    private int ColumnOf(int x, int z)
    {
        x -= _land.MinX;
        z -= _land.MinZ;
        return (uint)x < (uint)_sizeX && (uint)z < (uint)_sizeZ ? x * _sizeZ + z : -1;
    }

    /// <summary>Adds a cut. Of the same way's cuts of a column that lie close along it only the one nearest its middle line is
    /// kept, so its floor follows the line and never steps down to a lower part of it.</summary>
    internal void Add(int x, int z, Cut cut)
    {
        var column = ColumnOf(x, z);
        if (column < 0 || cut.Ceiling - cut.Floor - 1 < SkyCaveConfig.MinHeight) return;
        var cuts = CollectionsMarshal.AsSpan(_cuts);
        for (var i = _head[column]; i >= 0; i = cuts[i].Next)
        {
            ref var held = ref cuts[i];
            if (held.Way != cut.Way || Math.Abs(held.Along - cut.Along) > 14) continue;
            if (cut.Off >= held.Off) return;
            cut.Next = held.Next;
            held = cut;
            return;
        }

        cut.Next = _head[column];
        _head[column] = _cuts.Count;
        _cuts.Add(cut);
    }

    /// <summary>Whether a new way's floor at (x, y, z) would run too close over or under a cave there; level with one it meets it.</summary>
    internal bool IsTaken(int x, int y, int z)
    {
        // As wide as the way will be, not its middle line alone
        return Meets(x, z) || Meets(x + 2, z) || Meets(x - 2, z) || Meets(x, z + 2) || Meets(x, z - 2);

        bool Meets(int cx, int cz)
        {
            var column = ColumnOf(cx, cz);
            if (column < 0) return false;
            for (var i = _head[column]; i >= 0; i = _cuts[i].Next)
            {
                var cut = _cuts[i];
                // A chamber's floor climbs to its wall, which a way cuts through on the chamber's level
                if (Math.Abs(y - cut.Floor) <= (cut.Chamber ? 3 : 1)) continue;
                if (y < cut.Ceiling + SkyCaveConfig.Base && y > cut.Floor - SkyCaveConfig.Headroom - SkyCaveConfig.Base) return true;
            }

            return false;
        }
    }

    /// <summary>Joins the cuts of every column that meet or leave only thin rock between them.</summary>
    internal void Join()
    {
        var column = new List<Cut>();
        var joined = new List<Cut>(_cuts.Count);
        for (var c = 0; c < _head.Length; c++)
        {
            if (_head[c] < 0) continue;
            column.Clear();
            for (var i = _head[c]; i >= 0; i = _cuts[i].Next) column.Add(_cuts[i]);
            column.Sort(static (a, b) => a.Floor.CompareTo(b.Floor));
            _head[c] = joined.Count;
            var cut = column[0];
            for (var i = 1; i < column.Count; i++)
            {
                var next = column[i];
                if (next.Floor - cut.Ceiling + 1 >= SkyCaveConfig.ThinRock)
                {
                    joined.Add(cut with { Next = joined.Count + 1 });
                    cut = next;
                    continue;
                }

                cut.Ceiling = Math.Max(cut.Ceiling, next.Ceiling);
                cut.Open |= next.Open;
            }

            joined.Add(cut with { Next = -1 });
        }

        _cuts.Clear();
        _cuts.AddRange(joined);
    }

    /// <summary>Lays the joined floors as slopes: where one stands more than a block over the next, as where a way turns back over
    /// itself, less rock is taken out under the lower one, so both ways are walked.</summary>
    internal void Grade()
    {
        var open = new Queue<(int Column, int Cut)>();
        for (var c = 0; c < _head.Length; c++)
            for (var i = _head[c]; i >= 0; i = _cuts[i].Next) open.Enqueue((c, i));
        while (open.TryDequeue(out var at))
        {
            var high = _cuts[at.Cut];
            foreach (var (dx, dz) in (ReadOnlySpan<(int, int)>)[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                var beside = ColumnOf(_land.MinX + at.Column / _sizeZ + dx, _land.MinZ + at.Column % _sizeZ + dz);
                if (beside < 0) continue;
                for (var i = _head[beside]; i >= 0; i = _cuts[i].Next)
                {
                    ref var low = ref this[i];
                    // Only where the two are one room, with headroom over the step
                    if (low.Floor >= high.Floor - 1 || low.Floor >= high.Ceiling || low.Ceiling - high.Floor <= SkyCaveConfig.MinHeight) continue;
                    low.Floor = high.Floor - 1;
                    open.Enqueue((beside, i));
                }
            }
        }
    }

    /// <summary>The joined cut of a column whose floor lies within <paramref name="reach"/> rows of <paramref name="y"/>, or -1.</summary>
    internal int Find(int x, int y, int z, int reach = 3)
    {
        var column = ColumnOf(x, z);
        if (column < 0) return -1;
        for (var i = _head[column]; i >= 0; i = _cuts[i].Next)
            if (Math.Abs(_cuts[i].Floor - y) <= reach) return i;
        return -1;
    }

    internal ref Cut this[int index] => ref CollectionsMarshal.AsSpan(_cuts)[index];

    /// <summary>Whether the joined cut is the lowest or the highest of its column, so nothing but the land lies past it.</summary>
    internal bool IsLowest(int x, int z, int index) => _head[ColumnOf(x, z)] == index;
    internal bool IsHighest(int index) => _cuts[index].Next < 0;

    /// <summary>The land with the joined cuts taken out: every cut column's new spans, and the caves that are left in them. Null
    /// where a column would hold more spans than one may.</summary>
    internal Dictionary<(int X, int Z), SkySpan[]>? Split(out int[] first, out List<SkyCaveSpace> spaces)
    {
        var columns = new Dictionary<(int, int), SkySpan[]>();
        first = new int[_head.Length + 1];
        spaces = new List<SkyCaveSpace>(_cuts.Count);
        var parts = new List<SkySpan>(SkyIslandBodyConfig.MaxSpansPerColumn);
        for (var c = 0; c < _head.Length; c++)
        {
            first[c] = spaces.Count;
            if (_head[c] < 0) continue;
            int x = _land.MinX + c / _sizeZ, z = _land.MinZ + c % _sizeZ;
            parts.Clear();
            var held = spaces.Count;
            foreach (ref readonly var span in _land.At(x, z)) Split(parts, spaces, span, _head[c]);
            if (parts.Count > SkyIslandBodyConfig.MaxSpansPerColumn) return null;
            if (spaces.Count > held) columns[(x, z)] = parts.ToArray();
        }

        first[^1] = spaces.Count;
        return columns;
    }

    // One span with every cut of its column taken out, bottom up: rock too thin to be a floor or a roof goes at a mouth or a
    // hole, and anywhere else the cave is made lower, or not cut at all
    private void Split(List<SkySpan> parts, List<SkyCaveSpace> spaces, in SkySpan span, int head)
    {
        int bottom = span.Bottom;
        for (var i = head; i >= 0; i = _cuts[i].Next)
        {
            var cut = _cuts[i];
            if (cut.Floor >= span.Top || cut.Ceiling <= bottom) continue;
            var ceiling = cut.Ceiling;
            if (!cut.Open && !cut.NoRoof) ceiling = Math.Min(ceiling, span.Top - SkyCaveConfig.Roof + 1);
            var under = cut.Floor - bottom + 1;
            if (!cut.Open && !cut.NoFloor && under < SkyCaveConfig.ThinRock) continue;
            if (ceiling - cut.Floor - 1 < SkyCaveConfig.MinHeight) continue;

            var floor = SkyCaveSpace.None;
            if (!cut.NoFloor && under >= SkyCaveConfig.ThinRock)
            {
                parts.Add(new SkySpan((short)bottom, (short)cut.Floor, (short)Math.Max(cut.Floor, cut.Water)));
                floor = (short)cut.Floor;
            }

            var roofed = !cut.NoRoof && span.Top - ceiling + 1 >= SkyCaveConfig.ThinRock;
            spaces.Add(new SkyCaveSpace(floor, roofed ? (short)ceiling : SkyCaveSpace.None));
            if (!roofed) return;
            bottom = ceiling;
        }

        parts.Add(span with { Bottom = (short)bottom });
    }
}
