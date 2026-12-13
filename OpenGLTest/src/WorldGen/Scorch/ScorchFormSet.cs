using System;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// The sculpted forms of one <see cref="ScorchForms"/> cell: leaning obsidian shards (<see cref="SweptForm"/>s), tilted
/// basalt slabs (<see cref="TiltedSlab"/>s) and floating rocks (<see cref="FloatingRock"/>s), and the inclusive world box
/// that holds them all. A pure value built once per cell.
/// </summary>
internal sealed class ScorchFormSet(SweptForm[] shards, TiltedSlab[] slabs, FloatingRock[] rocks)
{
    internal readonly SweptForm[] Shards = shards;
    internal readonly TiltedSlab[] Slabs = slabs;
    internal readonly FloatingRock[] Rocks = rocks;

    /// <summary>The inclusive world box (x and z) of every form of the set.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box = BoxOf(shards, slabs, rocks);

    /// <summary>Whether the set's box meets the inclusive box [minX, maxX] x [minZ, maxZ].</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        Box.MaxX >= minX && Box.MinX <= maxX && Box.MaxZ >= minZ && Box.MinZ <= maxZ;

    /// <summary>
    /// The solid cells of every form of the set in column (x, z), as a band mask over <paramref name="bandBase"/>
    /// (<see cref="Funky.FunkyColumns"/>' layout).
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        var bits = UInt128.Zero;
        foreach (var shard in Shards) bits |= ColumnBits(shard, x, z, bandBase);
        foreach (var slab in Slabs) bits |= ColumnBits(slab, x, z, bandBase);
        foreach (var rock in Rocks) bits |= ColumnBits(rock, x, z, bandBase);
        return bits;
    }

    private static UInt128 ColumnBits<T>(in T shape, int x, int z, int bandBase) where T : struct, ISolidShape
    {
        var b = shape.Bounds;
        if (x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) return UInt128.Zero;
        return BandShapes.Bits(shape, x, z, bandBase, b.MinY, b.MaxY);
    }

    private static (int, int, int, int) BoxOf(SweptForm[] shards, TiltedSlab[] slabs, FloatingRock[] rocks)
    {
        var (minX, minZ, maxX, maxZ) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var shard in shards) Grow(shard.Bounds);
        foreach (var slab in slabs) Grow(slab.Bounds);
        foreach (var rock in rocks) Grow(rock.Bounds);
        return (minX, minZ, maxX, maxZ);

        void Grow((int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) b)
        {
            minX = Math.Min(minX, b.MinX);
            minZ = Math.Min(minZ, b.MinZ);
            maxX = Math.Max(maxX, b.MaxX);
            maxZ = Math.Max(maxZ, b.MaxZ);
        }
    }
}
