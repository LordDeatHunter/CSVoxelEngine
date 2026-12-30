using System;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>
/// One mountain passage: a bowed axis through (<see cref="X"/>, <see cref="Z"/>) along the unit direction
/// (<see cref="DirX"/>, <see cref="DirZ"/>), measured by the way <c>along</c> it. It is under rock from
/// <see cref="MouthA"/> to <see cref="MouthB"/>, and a cutting leads from each mouth out to the foot of the mountain
/// (<see cref="FootA"/>, <see cref="FootB"/>), whose levels the floor runs between. Every column is a pure function of the
/// fields, its own height and the seed, so chunks agree without reading each other.
/// </summary>
internal sealed record MountainPassage(float X, float Z, float DirX, float DirZ, float FootA, float MouthA, float MouthB,
    float FootB, float FloorA, float FloorB, float HalfWidth, float Height, float Bend, ulong Hash)
{
    /// <summary>The farthest a column the passage touches can lie from its middle, for any passage.</summary>
    internal static readonly float MaxReach = PassageConfig.ScanReach + PassageConfig.EndRun
        + SideReach(PassageConfig.MaxHalfWidth, PassageConfig.MaxHeight) + PassageConfig.MaxBend;

    /// <summary>The inclusive box of every column it touches.</summary>
    internal (int MinX, int MinZ, int MaxX, int MaxZ) Box
    {
        get
        {
            var (ax, az) = PointAt(FootA - PassageConfig.EndRun);
            var (bx, bz) = PointAt(FootB + PassageConfig.EndRun);
            var side = SideReach(HalfWidth, Height) + MathF.Abs(Bend);
            return ((int)MathF.Floor(MathF.Min(ax, bx) - side), (int)MathF.Floor(MathF.Min(az, bz) - side),
                (int)MathF.Ceiling(MathF.Max(ax, bx) + side), (int)MathF.Ceiling(MathF.Max(az, bz) + side));
        }
    }

    /// <summary>The lowest row of its floor.</summary>
    internal int LowestFloor => (int)MathF.Floor(MathF.Min(FloorA, FloorB));

    // How far off the axis a column can still be touched: the widest mouth, its broken wall, and the side of a cutting as
    // deep as a mouth's face
    private static float SideReach(float halfWidth, float height) =>
        halfWidth * (1f + PassageConfig.MouthFlare) * (1f + PassageConfig.WidthWander) + PassageConfig.WallRelief
        + MathF.Max(PassageConfig.SealBlocks,
            (height * (1f + PassageConfig.MouthFlare) + 3f * PassageConfig.MinRoof) / PassageConfig.SideGrade) + 1f;

    /// <summary>The axis' point <paramref name="along"/> the way, <paramref name="aside"/> blocks off it.</summary>
    internal (float X, float Z) PointAt(float along, float aside = 0f)
    {
        var across = BowAt(along) + aside;
        return (X + DirX * along - DirZ * across, Z + DirZ * along + DirX * across);
    }

    /// <summary>Whether the passage touches the inclusive world box.</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        var box = Box;
        return box.MinX <= maxX && box.MaxX >= minX && box.MinZ <= maxZ && box.MaxZ >= minZ;
    }

    // One gentle bow from foot to foot, held past them
    private float BowAt(float along)
    {
        var t = Math.Clamp((along - FootA) / (FootB - FootA), 0f, 1f);
        return Bend * (4f * t * (1f - t) - 0.5f);
    }

    /// <summary>The floor's level in the middle of the way.</summary>
    internal float FloorAt(float along) => MathUtils.LerpUnclamped(FloorA, FloorB,
        Math.Clamp((along - FootA) / (FootB - FootA), 0f, 1f));

    /// <summary>The half width at <paramref name="along"/>, before the broken rock of the walls: swelling and closing along
    /// the way, wide open at the mouths.</summary>
    internal float HalfWidthAt(float along, bool left)
    {
        var phase = MathF.Tau * SplitMix64.Unit(Hash, left ? 40 : 41);
        var wander = MathF.Sin(along * (MathF.Tau / MathUtils.Lerp(38f, 64f, SplitMix64.Unit(Hash, left ? 42 : 43))) + phase);
        return HalfWidth * (1f + PassageConfig.WidthWander * wander) * (1f + PassageConfig.MouthFlare * FlareAt(along));
    }

    // 1 at a mouth and outside it, easing to 0 on the way in
    private float FlareAt(float along) =>
        1f - MathUtils.SmoothStep(0f, PassageConfig.MouthReach, MathF.Min(along - MouthA, MouthB - along));

    /// <summary>Whether column (<paramref name="x"/>, <paramref name="z"/>) lies in the open way up to a mouth, where a trunk
    /// would stand in it.</summary>
    internal bool IsApproach(int x, int z)
    {
        var dx = x + 0.5f - X;
        var dz = z + 0.5f - Z;
        var along = dx * DirX + dz * DirZ;
        if (along < FootA - PassageConfig.EndRun || along > FootB + PassageConfig.EndRun
            || along > MouthA + 3f && along < MouthB - 3f) return false;
        var across = dz * DirX - dx * DirZ - BowAt(along);
        return MathF.Abs(across) < HalfWidthAt(along, across < 0f) + 2f;
    }

    /// <summary>What the passage makes of column (<paramref name="x"/>, <paramref name="z"/>) of
    /// <paramref name="height"/>.</summary>
    internal PassageCell At(int x, int z, int height)
    {
        var dx = x + 0.5f - X;
        var dz = z + 0.5f - Z;
        var along = dx * DirX + dz * DirZ;
        if (along < FootA - PassageConfig.EndRun || along > FootB + PassageConfig.EndRun) return default;
        var across = dz * DirX - dx * DirZ - BowAt(along);
        var off = MathF.Abs(across);
        var half = HalfWidthAt(along, across < 0f);
        if (off > SideReach(HalfWidth, Height)) return default;

        // The rock breaks into upright columns, each standing a little out of the wall and hanging from the roof its own way
        var rock = JitteredCells.Nearest(x, z, PassageConfig.ColumnBlocks, (int)Hash, 0.9f).First.Hash;
        half += PassageConfig.WallRelief * (SplitMix64.Unit(rock, 3) - 0.6f);

        // A broken lip: a column joins the way under the rock a little farther in than its neighbor
        var inside = MathF.Min(along - MouthA, MouthB - along);
        var roofed = inside >= PassageConfig.LipRelief * SplitMix64.Unit(rock, 4);
        var floor = FloorAt(along);
        var bank = PassageConfig.BankHeight * MathUtils.SmoothStep(0f, 1f, 1f - (half - off) / PassageConfig.BankReach)
                   * SplitMix64.Unit(rock, 5);
        // The floor swells a little, never more than a step at a time
        var swell = 1.2f * ValueLattice.Sample(x, 0f, z, 11f, (int)Hash ^ 0x77);
        var ground = (int)MathF.Floor(floor + swell);

        if (!roofed)
        {
            var open = ground + (off > half ? (off - half) * PassageConfig.SideGrade : bank * 0.7f);
            var past = MathF.Max(FootA - along, along - FootB);
            if (past > 0f) open += past * PassageConfig.EndGrade;
            var cut = (int)MathF.Floor(open);
            return cut < height
                ? new PassageCell(PassagePart.Open, off > half ? PassageCover.Broken : PassageCover.Way, cut, 0, inside, rock)
                : default;
        }

        if (off >= half + PassageConfig.SealBlocks) return default;
        var wall = new PassageCell(PassagePart.Wall, off < half + 2f ? PassageCover.Broken : PassageCover.Buried, ground, 0,
            inside, rock);
        if (off >= half) return wall;
        var t = off / half;
        var arch = MathF.Pow(1f - MathF.Pow(t, PassageConfig.ArchPower), 1f / PassageConfig.ArchPower);
        var top = floor + Height * (1f + PassageConfig.MouthFlare * FlareAt(along)) * arch
                  - PassageConfig.RoofRelief * (Height / PassageConfig.MaxHeight) * SplitMix64.Unit(rock, 6);
        var rubble = (int)MathF.Round(bank);
        var foot = ground + rubble;
        // Never thinner than the least roof, whatever the land over it does
        var highest = Math.Min((int)MathF.Floor(top), height - PassageConfig.MinRoof);
        return highest - foot < 2 ? wall
            : new PassageCell(PassagePart.Roofed, rubble > 0 ? PassageCover.Broken : PassageCover.Way, foot, highest, inside, rock);
    }
}
