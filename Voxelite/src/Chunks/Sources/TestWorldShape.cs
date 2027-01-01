using System;

namespace VoxelEngine.Chunks.Sources;

/// <summary>The solid a <see cref="TestWorldShape"/> fills.</summary>
public enum TestWorldShapeKind
{
    /// <summary>Every cell from <see cref="TestWorldShape.Min"/> to <see cref="TestWorldShape.Max"/>, inclusive.</summary>
    Box,

    /// <summary>Every cell whose offset from the center is within the radius.</summary>
    Sphere,

    /// <summary>A vertical cylinder: every cell of its y range within the radius of the center column.</summary>
    Cylinder,
}

/// <summary>
/// One block-filled solid of a <see cref="TestWorldLayout"/>, in world cells. The block is a content name, resolved
/// when a <see cref="TestWorldSource"/> is built, so a layout parses without the content registry. <c>air</c> carves:
/// a pool is a box of <c>water</c> dug into the floor.
/// </summary>
public sealed class TestWorldShape
{
    public TestWorldShape(TestWorldShapeKind kind, string block, (int X, int Y, int Z) min, (int X, int Y, int Z) max)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(block);
        Kind = kind;
        Block = block;
        Min = (Math.Min(min.X, max.X), Math.Min(min.Y, max.Y), Math.Min(min.Z, max.Z));
        Max = (Math.Max(min.X, max.X), Math.Max(min.Y, max.Y), Math.Max(min.Z, max.Z));
    }

    /// <summary>A sphere of <paramref name="radius"/> cells around <paramref name="center"/>.</summary>
    public static TestWorldShape Sphere(string block, (int X, int Y, int Z) center, int radius, byte state = 0) =>
        new(TestWorldShapeKind.Sphere, block,
            (center.X - radius, center.Y - radius, center.Z - radius),
            (center.X + radius, center.Y + radius, center.Z + radius)) { State = state };

    /// <summary>A vertical cylinder of <paramref name="radius"/> cells around column (<paramref name="x"/>,
    /// <paramref name="z"/>), from <paramref name="y0"/> to <paramref name="y1"/> inclusive.</summary>
    public static TestWorldShape Cylinder(string block, int x, int z, int y0, int y1, int radius, byte state = 0) =>
        new(TestWorldShapeKind.Cylinder, block, (x - radius, y0, z - radius), (x + radius, y1, z + radius)) { State = state };

    public TestWorldShapeKind Kind { get; }

    /// <summary>The content name of the block every cell of the shape holds.</summary>
    public string Block { get; }

    /// <summary>The state byte every cell of the shape holds (a stair's facing, a beam's axis); 0 by default.</summary>
    public byte State { get; init; }

    /// <summary>The lowest corner of the shape's bounding box, inclusive.</summary>
    public (int X, int Y, int Z) Min { get; }

    /// <summary>The highest corner of the shape's bounding box, inclusive.</summary>
    public (int X, int Y, int Z) Max { get; }

    /// <summary>Whether cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) is inside the shape.</summary>
    public bool Contains(int x, int y, int z)
    {
        if (x < Min.X || x > Max.X || y < Min.Y || y > Max.Y || z < Min.Z || z > Max.Z) return false;
        if (Kind == TestWorldShapeKind.Box) return true;

        // The bounding box is symmetric around the center for both round kinds
        var radius = (Max.X - Min.X) / 2;
        var dx = x - (Min.X + radius);
        var dz = z - (Min.Z + radius);
        var dy = Kind == TestWorldShapeKind.Sphere ? y - (Min.Y + radius) : 0;
        return dx * dx + dy * dy + dz * dz <= radius * radius;
    }

    /// <summary>Whether the shape's bounding box reaches into the box from <paramref name="min"/> to
    /// <paramref name="max"/> (inclusive).</summary>
    public bool Overlaps((int X, int Y, int Z) min, (int X, int Y, int Z) max) =>
        Min.X <= max.X && Max.X >= min.X && Min.Y <= max.Y && Max.Y >= min.Y && Min.Z <= max.Z && Max.Z >= min.Z;
}
