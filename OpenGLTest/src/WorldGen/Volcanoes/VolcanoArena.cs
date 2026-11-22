using System;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// The volcano chamber's boss platform, pure geometry of a site and a cell: no longer a disc down through the pool but
/// an X of two arms one block thick over the lava, each rising from the center outward by
/// <see cref="WorldGenerationConfig.VolcanoArenaArmRise"/> blocks in half-block steps (slabs on the half steps), round
/// a center ring sunk into the lava's surface layer on a floor one block under it, whose middle is a lava opening one
/// block deep: where the boss rises and where its summoning item is thrown (<see cref="InOpening"/>). The X is turned per
/// site so one arm lies under the ramp's last ledge step, where the ledge stops (<see cref="LandingU"/>), and the arena's
/// locked chest stands at the tip of the arm opposite it, facing the center.
/// </summary>
internal static class VolcanoArena
{
    private const int Surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
    private const int Radius = WorldGenerationConfig.VolcanoArenaRadius;
    private const int RingRadius = WorldGenerationConfig.VolcanoArenaRingRadius;
    private const int OpeningRadius = WorldGenerationConfig.VolcanoArenaOpeningRadius;
    private const double ArmHalfWidth = WorldGenerationConfig.VolcanoArenaArmHalfWidth;
    private const int ArmRise = WorldGenerationConfig.VolcanoArenaArmRise;

    // Where along the landing arm the ledge comes down onto it: the middle of the ramp band
    private const double LandingAlong = (WorldGenerationConfig.VolcanoShaftVoidRadius + VolcanoShaft.ThroatRadius) / 2.0;

    /// <summary>An arm's surface height in half blocks <paramref name="along"/> blocks out from the center: the ring's
    /// top at the ring's edge, rising evenly to <see cref="WorldGenerationConfig.VolcanoArenaArmRise"/> blocks higher at
    /// the tip.</summary>
    internal static int ArmSurface2(double along)
    {
        var t = Math.Clamp((along - RingRadius) / (Radius - RingRadius), 0, 1);
        return 2 * (Surface + 1) + (int)Math.Round(t * 2 * ArmRise);
    }

    /// <summary>The ramp distance (see <see cref="VolcanoDungeons"/>) of the ledge's last step: the one level with the
    /// landing arm's surface at the middle of the band. No ledge step lies past it.</summary>
    internal static int LandingU(VolcanoSite site) =>
        2 * (VolcanoShaft.ThroatTop(site) + 1) - ArmSurface2(LandingAlong);

    // The landing arm's angle: the middle of the ledge's last step
    private static double Angle(VolcanoSite site) =>
        (LandingU(site) % VolcanoShaft.Steps + 0.5) * 2 * Math.PI / VolcanoShaft.Steps;

    /// <summary>A platform cell, or <see cref="VolcanoCell.None"/> where the chamber is lava (at or under the lava's
    /// surface) or air (over it).</summary>
    internal static VolcanoCell Cell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        if (squared <= (long)RingRadius * RingRadius)
        {
            if (y == Surface - 1) return VolcanoCell.Lining;
            if (y == Surface) return squared <= (long)OpeningRadius * OpeningRadius ? VolcanoCell.Lava : VolcanoCell.Lining;
            return VolcanoCell.None;
        }
        if (!TryArm(site, dx, dz, out var along)) return VolcanoCell.None;
        var (cx, cy, cz) = ChestCellOf(site);
        if (dx == cx - site.Deep.AxisX && dz == cz - site.Deep.AxisZ)
        {
            if (y == cy) return VolcanoCell.Chest;
            // The chest stands on a full block, never on a slab
            return y == cy - 1 ? VolcanoCell.Lining : VolcanoCell.None;
        }
        var surface2 = ArmSurface2(along);
        if ((surface2 & 1) == 0) return y == surface2 / 2 - 1 ? VolcanoCell.Lining : VolcanoCell.None;
        return y == (surface2 - 1) / 2 ? VolcanoCell.Slab : VolcanoCell.None;
    }

    // Whether a column lies on one of the X's arms, and how far out along it
    private static bool TryArm(VolcanoSite site, long dx, long dz, out double along)
    {
        var (sin, cos) = Math.SinCos(Angle(site));
        var first = dx * cos + dz * sin;
        var second = dz * cos - dx * sin;
        along = Math.Abs(first);
        if (Math.Abs(second) <= ArmHalfWidth && along <= Radius) return true;
        along = Math.Abs(second);
        return Math.Abs(first) <= ArmHalfWidth && along <= Radius;
    }

    /// <summary>The cell of the arena's locked chest: at the tip of the arm opposite the landing, facing the center.</summary>
    internal static (int X, int Y, int Z) ChestCellOf(VolcanoSite site)
    {
        var (sin, cos) = Math.SinCos(Angle(site));
        var along = Radius - 2;
        var dx = (long)Math.Round(-along * cos);
        var dz = (long)Math.Round(-along * sin);
        var surface2 = ArmSurface2(Math.Sqrt(dx * dx + dz * dz));
        return (site.Deep.AxisX + (int)dx, (int)Math.Floor((surface2 + 1) / 2.0), site.Deep.AxisZ + (int)dz);
    }

    /// <summary>The arena chest's state: its facing toward the center and the deepest depth tier.</summary>
    internal static byte ChestState(VolcanoSite site)
    {
        var (x, _, z) = ChestCellOf(site);
        return (byte)(VolcanoDungeons.Facing(site.Deep.AxisX - x, site.Deep.AxisZ - z)
            | ChestProfile.TierState(WorldGenerationConfig.VolcanoChestTiers - 1));
    }

    /// <summary>Whether a standing cell lies on the platform: over the ring or an arm, within reach of its surface.</summary>
    internal static bool OnPlatform(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y <= Surface || y > Surface + 1 + ArmRise + WorldGenerationConfig.VolcanoShaftHeadroom)
            return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)RingRadius * RingRadius || TryArm(site, dx, dz, out _);
    }

    /// <summary>Whether a cell lies in the center's lava opening (its lava or the cell over it), where the summoning
    /// item is thrown.</summary>
    internal static bool InOpening(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y < Surface - 1 || y > Surface + 1) return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)OpeningRadius * OpeningRadius;
    }

    // How far out the boss may surface: past the arms' tips, well inside the chamber's wall at the lava's surface
    private const int PoolRadius = Radius + 6;

    /// <summary>Whether a column (axis-relative) is open lava a body <paramref name="clearance"/> blocks wide can surface
    /// in: in the pool past the ring, at least that far from the ring and both arms.</summary>
    internal static bool IsOpenLava(VolcanoSite site, double dx, double dz, double clearance)
    {
        var squared = dx * dx + dz * dz;
        if (squared <= (RingRadius + clearance) * (RingRadius + clearance) || squared > PoolRadius * PoolRadius)
            return false;
        var (sin, cos) = Math.SinCos(Angle(site));
        return Math.Abs(dz * cos - dx * sin) > ArmHalfWidth + clearance
            && Math.Abs(dx * cos + dz * sin) > ArmHalfWidth + clearance;
    }

    /// <summary>The cell of the opening's center at the lava's surface: where the boss rises.</summary>
    internal static (int X, int Y, int Z) OpeningCell(VolcanoSite site) => (site.Deep.AxisX, Surface, site.Deep.AxisZ);
}
