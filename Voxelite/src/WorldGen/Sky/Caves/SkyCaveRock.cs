using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// The rock of a finished island as its caves see it: a coarse lattice of the places a passage's floor may lie at, with rock
/// enough over it, under it and to every side, and the questions a chamber and a mouth ask of the land itself. One owner,
/// not thread-safe.
/// </summary>
internal sealed class SkyCaveRock
{
    /// <summary>The spacing of the lattice in plan and in height: a step of one row for every column climbs half a block a block,
    /// which is walked.</summary>
    internal const int Step = 4, Rise = 2;

    // The lattice columns whose rock a passage under a column needs, all round it
    private static readonly (int X, int Z)[] Around =
        [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    private readonly SkyIslandBody _land;
    private readonly int _y0, _words;
    // One bit per row, column after column
    private readonly ulong[] _deep;
    private readonly HashSet<(int X, int Z)> _stream = [];
    private bool _hasWater;

    internal SkyCaveRock(SkyIslandBody land)
    {
        _land = land;
        _y0 = land.LowY;
        SizeX = (land.MaxX - land.MinX) / Step + 1;
        SizeZ = (land.MaxZ - land.MinZ) / Step + 1;
        Rows = Math.Max(1, (land.HighY - land.LowY) / Rise + 1);
        _words = (Rows + 63) / 64;
        _deep = new ulong[SizeX * SizeZ * _words];
        if (land.Spill is { } spill)
        {
            foreach (var (x, z, _, _) in spill.Stream) _stream.Add((x, z));
            foreach (var (x, z, _) in spill.Lanes) _stream.Add((x, z));
            _hasWater = true;
        }

        FindDeep();
        KeepLargest();
    }

    internal int SizeX { get; }
    internal int SizeZ { get; }
    internal int Rows { get; }

    /// <summary>Every place a passage's floor may lie at, as nodes of the lattice, all of them joined by steps.</summary>
    internal List<int> Nodes { get; private set; } = [];

    internal int NodeOf(int gx, int gz, int row) => (gx * SizeZ + gz) * Rows + row;

    /// <summary>The world cell of a node: the highest cell of a floor there.</summary>
    internal (int X, int Y, int Z) CellOf(int node)
    {
        var column = node / Rows;
        return (_land.MinX + column / SizeZ * Step, _y0 + node % Rows * Rise, _land.MinZ + column % SizeZ * Step);
    }

    internal bool IsDeep(int gx, int gz, int row) =>
        (uint)gx < (uint)SizeX && (uint)gz < (uint)SizeZ && (uint)row < (uint)Rows
        && (_deep[(gx * SizeZ + gz) * _words + (row >> 6)] >> (row & 63) & 1) != 0;

    private void FindDeep()
    {
        var thick = new ulong[_deep.Length];
        for (var gx = 0; gx < SizeX; gx++)
        for (var gz = 0; gz < SizeZ; gz++)
            foreach (ref readonly var span in _land.At(_land.MinX + gx * Step, _land.MinZ + gz * Step))
            {
                _hasWater |= span.Water > span.Top;
                var from = (span.Bottom + SkyCaveConfig.Base - _y0 + Rise - 1) / Rise;
                var space = span.Top - SkyCaveConfig.Headroom - SkyCaveConfig.Roof - _y0;
                for (var row = from; row * Rise <= space; row++) thick[(gx * SizeZ + gz) * _words + (row >> 6)] |= 1UL << (row & 63);
            }

        for (var gx = 1; gx < SizeX - 1; gx++)
        for (var gz = 1; gz < SizeZ - 1; gz++)
        for (var word = 0; word < _words; word++)
        {
            var bits = thick[(gx * SizeZ + gz) * _words + word];
            foreach (var (dx, dz) in Around)
            {
                if (bits == 0) break;
                bits &= thick[((gx + dx) * SizeZ + gz + dz) * _words + word];
            }

            _deep[(gx * SizeZ + gz) * _words + word] = bits;
            for (; bits != 0; bits &= bits - 1) Nodes.Add(NodeOf(gx, gz, word * 64 + BitOperations.TrailingZeroCount(bits)));
        }
    }

    // Keeps the biggest part a walk joins, so any two places have a way between them
    private void KeepLargest()
    {
        if (Nodes.Count == 0) return;
        var left = (ulong[])_deep.Clone();
        var part = new List<int>();
        List<int> largest = [];
        foreach (var start in Nodes)
        {
            if (!Take(left, start / Rows, start % Rows)) continue;
            part.Clear();
            part.Add(start);
            for (var i = 0; i < part.Count; i++)
            {
                int column = part[i] / Rows, row = part[i] % Rows;
                foreach (var (dx, dz) in Around)
                for (var y = Math.Max(0, row - 1); y <= Math.Min(Rows - 1, row + 1); y++)
                {
                    // The outer columns of the lattice are never deep, so a neighbor's index is always its own
                    var beside = column + dx * SizeZ + dz;
                    if (Take(left, beside, y)) part.Add(beside * Rows + y);
                }
            }

            if (part.Count > largest.Count) (largest, part) = (part, largest);
        }

        Array.Clear(_deep);
        foreach (var node in largest) _deep[node / Rows * _words + (node % Rows >> 6)] |= 1UL << (node % Rows & 63);
        Nodes = largest;
    }

    private bool Take(ulong[] bits, int column, int row)
    {
        ref var word = ref bits[column * _words + (row >> 6)];
        var bit = 1UL << (row & 63);
        if ((word & bit) == 0) return false;
        word &= ~bit;
        return true;
    }

    /// <summary>Whether every cell of the rows <paramref name="low"/>..<paramref name="high"/> of a column is rock or soil.</summary>
    internal bool IsRock(int x, int z, int low, int high)
    {
        foreach (ref readonly var span in _land.At(x, z))
            if (low >= span.Bottom && high <= span.Top) return true;
        return false;
    }

    /// <summary>Whether water stands or runs on the land within <paramref name="reach"/> columns.</summary>
    internal bool IsWet(int x, int z, int reach)
    {
        if (!_hasWater) return false;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (_stream.Contains((x + dx, z + dz))) return true;
            foreach (ref readonly var span in _land.At(x + dx, z + dz))
                if (span.Water > span.Top) return true;
        }

        return false;
    }

    // Whether an opening's way with its floor at (x, y, z), at its widest there, would cut the bed or the bank of any water
    private bool LetsWaterOut(int x, int y, int z)
    {
        if (!_hasWater) return false;
        const int reach = SkyCaveConfig.OpeningWaterGap;
        var roof = y + (int)SkyCaveConfig.MouthHeight + SkyCaveConfig.Roof;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            var runs = _stream.Contains((x + dx, z + dz));
            foreach (ref readonly var span in _land.At(x + dx, z + dz))
                if ((runs || span.Water > span.Top) && span.Water >= y && span.Top <= roof) return true;
        }

        return false;
    }

    /// <summary>How many blocks from a floor at (x, y, z) along a direction the rock ends at open sky: 0 where it runs on for
    /// longer than a mouth may, ends in a gully or passes close under water.</summary>
    internal int ToFlank(int x, int y, int z, float dx, float dz)
    {
        var length = 0;
        for (var i = 1; i <= SkyCaveConfig.FlankMaxLength && length == 0; i++)
        {
            int px = x + (int)MathF.Round(dx * i), pz = z + (int)MathF.Round(dz * i);
            if (IsOpen(px, pz, y + 1, y + 4)) length = i;
            else if (LetsWaterOut(px, y, pz)) return 0;
        }

        if (length == 0) return 0;
        // The hull leans out over many a mouth: only the rows one looks out through are asked for
        for (var i = length + 2; i <= length + 18; i += 2)
            if (!IsOpen(x + (int)MathF.Round(dx * i), z + (int)MathF.Round(dz * i), y + 1, y + 4)) return 0;
        return length;
    }

    // Whether no cell of the rows of a column is rock
    private bool IsOpen(int x, int z, int low, int high)
    {
        foreach (ref readonly var span in _land.At(x, z))
            if (span.Bottom <= high && span.Top >= low) return false;
        return true;
    }

    /// <summary>How many blocks along a direction a way climbing by <paramref name="slope"/> from a floor at (x, y, z) comes out
    /// on dry land to walk on, 0 where it does not.</summary>
    internal int ToLand(int x, int y, int z, float dx, float dz, float slope)
    {
        for (var i = 1; i <= SkyCaveConfig.RampMaxLength; i++)
        {
            int px = x + (int)MathF.Round(dx * i), pz = z + (int)MathF.Round(dz * i);
            var floor = y + slope * i;
            if (!_land.TryTop(px, pz, out var span) || span.Bottom > floor - SkyCaveConfig.Base || LetsWaterOut(px, (int)floor, pz)) return 0;
            if (span.Top > floor + 0.5f) continue;
            if (span.Top < floor - 1.6f || IsWet(px, pz, 6)) return 0;
            for (var ahead = 1; ahead <= 5; ahead++)
                if (!_land.TryTop(x + (int)MathF.Round(dx * (i + ahead)), z + (int)MathF.Round(dz * (i + ahead)), out var next)
                    || Math.Abs(next.Top - span.Top) > 1 + ahead / 2) return 0;
            return i;
        }

        return 0;
    }
}
