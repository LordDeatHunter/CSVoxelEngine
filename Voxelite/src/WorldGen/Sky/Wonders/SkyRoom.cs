using System;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The room in a hollow island (<see cref="HollowCarver"/>), kept with its body so the ground cover, the trees and what
/// hangs in it (<see cref="HollowGarden"/>) know a floor and a ceiling of the room from the island's own top. Per column the
/// row of the highest floor cell and of the lowest ceiling cell, <see cref="None"/> where there is none: a column of the
/// mouth has no ceiling, one over the hole in the belly no floor. Immutable.
/// </summary>
internal sealed class SkyRoom
{
    internal const short None = short.MinValue;

    private readonly int _x0, _z0, _sizeX, _sizeZ;
    private readonly short[] _floor, _ceiling;

    internal SkyRoom(int x0, int z0, int sizeX, int sizeZ, short[] floor, short[] ceiling)
    {
        (_x0, _z0, _sizeX, _sizeZ) = (x0, z0, sizeX, sizeZ);
        (_floor, _ceiling) = (floor, ceiling);
    }

    /// <summary>The middle of the room on its floor.</summary>
    internal (int X, int Y, int Z) Middle { get; init; }

    /// <summary>Where the side mouth breaks out of the flank, and the way out of it.</summary>
    internal (int X, int Y, int Z) Mouth { get; init; }
    internal (float X, float Z) Outward { get; init; }

    /// <summary>The columns the room lies in, inclusive.</summary>
    internal int MinX => _x0;
    internal int MinZ => _z0;
    internal int MaxX => _x0 + _sizeX - 1;
    internal int MaxZ => _z0 + _sizeZ - 1;

    /// <summary>The highest cell of the floor in column (x, z), a pool's bed included, or <see cref="None"/>.</summary>
    internal short FloorAt(int x, int z) => Read(_floor, x, z);

    /// <summary>The lowest cell of the ceiling in column (x, z), or <see cref="None"/>.</summary>
    internal short CeilingAt(int x, int z) => Read(_ceiling, x, z);

    private short Read(short[] rows, int x, int z)
    {
        x -= _x0;
        z -= _z0;
        return (uint)x < (uint)_sizeX && (uint)z < (uint)_sizeZ ? rows[x * _sizeZ + z] : None;
    }

    /// <summary>Whether a span topping out at <paramref name="top"/> in column (x, z) is the room's floor.</summary>
    internal bool IsFloor(int x, int z, int top) => FloorAt(x, z) == top;
}
