using System;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// One accepted anomaly (<see cref="AnomalySites"/>): its kind and center, the solid forms it folds into the funky bands
/// (swept stems and needles, floating rocks and caps, tilted slabs for ledges and bridges, a hollow dome) and the cuts it
/// makes in the heightmap (a sinkhole, a slot canyon), with the inclusive world box holding all of them.
/// <see cref="Bare"/> sites wear bare rock (no sand or soil cover on their forms). A pure value built once per cell.
/// </summary>
internal sealed class AnomalySite
{
    internal readonly AnomalyKind Kind;
    internal readonly float CenterX, CenterZ;
    internal readonly bool Bare;
    internal readonly SweptForm[] Stems;
    internal readonly FloatingRock[] Rocks;
    internal readonly TiltedSlab[] Slabs;
    internal readonly HollowDome? Dome;
    internal readonly SinkholeCut? Sinkhole;
    internal readonly SlotCut? Slot;

    /// <summary>The inclusive world box (x and z) of every form and cut of the site.</summary>
    internal readonly (int MinX, int MinZ, int MaxX, int MaxZ) Box;

    internal AnomalySite(AnomalyKind kind, float centerX, float centerZ, bool bare, SweptForm[]? stems = null,
        FloatingRock[]? rocks = null, TiltedSlab[]? slabs = null, HollowDome? dome = null, SinkholeCut? sinkhole = null,
        SlotCut? slot = null)
    {
        Kind = kind;
        CenterX = centerX;
        CenterZ = centerZ;
        Bare = bare;
        Stems = stems ?? [];
        Rocks = rocks ?? [];
        Slabs = slabs ?? [];
        Dome = dome;
        Sinkhole = sinkhole;
        Slot = slot;
        Box = BoxOf();
    }

    /// <summary>Whether the site folds solid cells into the bands (every kind but the pure cuts).</summary>
    internal bool HasForms => Stems.Length + Rocks.Length + Slabs.Length > 0 || Dome is not null;

    /// <summary>Whether the site's box meets the inclusive box [minX, maxX] x [minZ, maxZ].</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        Box.MaxX >= minX && Box.MinX <= maxX && Box.MaxZ >= minZ && Box.MinZ <= maxZ;

    /// <summary>
    /// Lowers the column's <paramref name="height"/> by the site's cuts. Returns 2 where the column lies inside a shaft or
    /// a slot (its walls are bare), 1 where it only slumps round a mouth, 0 where no cut reaches.
    /// </summary>
    internal int Cut(float x, float z, ref int height)
    {
        var hit = 0;
        if (Sinkhole is { } hole) hit = hole.Apply(x, z, ref height);
        if (Slot is { } slot && slot.Apply(x, z, ref height)) hit = 2;
        return hit;
    }

    /// <summary>
    /// The solid cells of every form of the site in column (x, z), as a band mask over <paramref name="bandBase"/>
    /// (<see cref="Funky.FunkyColumns"/>' layout).
    /// </summary>
    internal UInt128 Bits(int x, int z, int bandBase)
    {
        var bits = UInt128.Zero;
        foreach (var stem in Stems) bits |= ColumnBits(stem, x, z, bandBase);
        foreach (var rock in Rocks) bits |= ColumnBits(rock, x, z, bandBase);
        foreach (var slab in Slabs) bits |= ColumnBits(slab, x, z, bandBase);
        if (Dome is { } dome) bits |= ColumnBits(dome, x, z, bandBase);
        return bits;
    }

    private static UInt128 ColumnBits<T>(in T shape, int x, int z, int bandBase) where T : struct, ISolidShape
    {
        var b = shape.Bounds;
        if (x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) return UInt128.Zero;
        return BandShapes.Bits(shape, x, z, bandBase, b.MinY, b.MaxY);
    }

    private (int, int, int, int) BoxOf()
    {
        var (minX, minZ, maxX, maxZ) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var stem in Stems) Grow(stem.Bounds);
        foreach (var rock in Rocks) Grow(rock.Bounds);
        foreach (var slab in Slabs) Grow(slab.Bounds);
        if (Dome is { } dome) Grow(dome.Bounds);
        if (Sinkhole is { } hole)
        {
            var r = (int)MathF.Ceiling(hole.Reach);
            Grow(((int)hole.CenterX - r, 0, (int)hole.CenterZ - r, (int)hole.CenterX + r, 0, (int)hole.CenterZ + r));
        }
        if (Slot is { } slot)
        {
            var r = (int)MathF.Ceiling(slot.Reach);
            var endX = slot.StartX + slot.DirX * slot.Length;
            var endZ = slot.StartZ + slot.DirZ * slot.Length;
            Grow(((int)MathF.Floor(MathF.Min(slot.StartX, endX)) - r, 0, (int)MathF.Floor(MathF.Min(slot.StartZ, endZ)) - r,
                (int)MathF.Ceiling(MathF.Max(slot.StartX, endX)) + r, 0, (int)MathF.Ceiling(MathF.Max(slot.StartZ, endZ)) + r));
        }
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
