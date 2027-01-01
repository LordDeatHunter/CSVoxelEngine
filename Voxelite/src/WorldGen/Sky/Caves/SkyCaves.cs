using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// The caves in a large sky island (<see cref="SkyCaveCarver"/>), kept with its body so the ground cover, the trees, the
/// spawns and what grows in them (<see cref="SkyCaveGarden"/>) know a cave's floor and ceiling from the island's own top and
/// underside. A column may hold several, one over the other. Immutable.
/// </summary>
internal sealed record SkyCaves
{
    private readonly int _x0, _z0, _sizeX, _sizeZ;
    // The caves of column i are _spaces[_first[i] .. _first[i + 1]], bottom up
    private readonly int[] _first;
    private readonly SkyCaveSpace[] _spaces;

    internal SkyCaves(int x0, int z0, int sizeX, int sizeZ, int[] first, SkyCaveSpace[] spaces)
    {
        (_x0, _z0, _sizeX, _sizeZ) = (x0, z0, sizeX, sizeZ);
        (_first, _spaces) = (first, spaces);
    }

    internal SkyCaveKind Kind { get; init; }

    /// <summary>The chambers, the deepest first.</summary>
    internal SkyCaveChamber[] Chambers { get; init; } = [];

    /// <summary>Where the caves open to the sky, on the floor's level: mouths in the flank and on the land first, then the holes
    /// in roof and belly.</summary>
    internal (int X, int Y, int Z)[] Openings { get; init; } = [];

    /// <summary>The cell a visitor's feet are put in, just inside a mouth.</summary>
    internal (int X, int Y, int Z) Landing { get; init; }

    /// <summary>The columns along the middle of every way: nothing solid grows in them.</summary>
    internal HashSet<(int X, int Z)> Ways { get; init; } = [];

    /// <summary>The columns they lie in, inclusive.</summary>
    internal int MinX => _x0;
    internal int MinZ => _z0;
    internal int MaxX => _x0 + _sizeX - 1;
    internal int MaxZ => _z0 + _sizeZ - 1;

    /// <summary>The caves of a column, bottom up: none in most.</summary>
    internal ReadOnlySpan<SkyCaveSpace> At(int x, int z)
    {
        x -= _x0;
        z -= _z0;
        if ((uint)x >= (uint)_sizeX || (uint)z >= (uint)_sizeZ) return default;
        var i = x * _sizeZ + z;
        return _spaces.AsSpan(_first[i], _first[i + 1] - _first[i]);
    }

    /// <summary>Whether a span topping out at <paramref name="top"/> in column (x, z) is a cave's floor.</summary>
    internal bool IsFloor(int x, int z, int top)
    {
        foreach (ref readonly var space in At(x, z))
            if (space.Floor == top) return true;
        return false;
    }

    /// <summary>Whether the cell lies in a cave, under its roof.</summary>
    internal bool Holds(int x, int y, int z)
    {
        foreach (ref readonly var space in At(x, z))
            if (space.HasCeiling && y < space.Ceiling && y > (space.HasFloor ? space.Floor : space.Ceiling - 1 - SkyCaveConfig.Headroom)) return true;
        return false;
    }

    /// <summary>The chamber a cave column at row <paramref name="y"/> belongs to, null in a passage.</summary>
    internal SkyCaveChamber? ChamberAt(int x, int y, int z)
    {
        foreach (var chamber in Chambers)
            if (chamber.Holds(x, z) && Math.Abs(y - chamber.Y) <= 4) return chamber;
        return null;
    }

    /// <summary>How far the nearest opening is, in blocks.</summary>
    internal float ToDaylight(int x, int y, int z)
    {
        var nearest = float.MaxValue;
        foreach (var (ox, oy, oz) in Openings)
        {
            float dx = x - ox, dy = 1.5f * (y - oy), dz = z - oz;
            nearest = MathF.Min(nearest, dx * dx + dy * dy + dz * dz);
        }

        return MathF.Sqrt(nearest);
    }
}
