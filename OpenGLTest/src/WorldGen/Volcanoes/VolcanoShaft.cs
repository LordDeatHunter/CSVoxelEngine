using System;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// Pure integer geometry of the volcano dungeon: the open shaft on a site's deep axis, from the crater funnel's bottom
/// (the throat, <see cref="ThroatTop"/>) down into the chamber. A central void stays open the whole way; the band around
/// it is a helical ramp groove cut into solid lining, whose surface drops half a block every 1/<see cref="Steps"/> of a
/// turn (counter-clockwise seen from above, from +X toward +Z), so a turn descends <see cref="Pitch"/> blocks and every
/// other step is a slab. A charred stone railing runs along the ramp's edge over the void, with glowing magma studs in
/// the floor under it (no daylight reaches below the throat). The top turn has no ceiling, so the hole is as wide as the
/// throat. Treasure alcoves open off the groove; inside the chamber the ramp goes on as a floating ledge down to the
/// arena disc in the lava. Every function is a pure function of the site and the cell, so the point query
/// (<see cref="VolcanoShape.Classify"/>) equals the stamp.
/// </summary>
internal static class VolcanoShaft
{
    private const int VoidRadius = WorldGenerationConfig.VolcanoShaftVoidRadius;
    internal const int ThroatRadius = WorldGenerationConfig.VolcanoShaftRampRadius;
    private const int TubeLining = WorldGenerationConfig.VolcanoShaftLining;
    internal const int Pitch = WorldGenerationConfig.VolcanoShaftPitch;

    /// <summary>Half-block steps per turn of the ramp.</summary>
    internal const int Steps = 2 * Pitch;

    private const int Headroom = WorldGenerationConfig.VolcanoShaftHeadroom;
    private const int AlcoveDepth = WorldGenerationConfig.VolcanoAlcoveDepth;
    private const int AlcoveHalfWidth = WorldGenerationConfig.VolcanoAlcoveHalfWidth;
    private const int AlcoveHeight = WorldGenerationConfig.VolcanoAlcoveHeight;
    private const int AlcoveSpacing = WorldGenerationConfig.VolcanoAlcoveTurnSpacing;
    private const int ArenaRadius = WorldGenerationConfig.VolcanoArenaRadius;

    /// <summary>The farthest any shaft cell (an alcove's back lining) lies from the axis, per horizontal axis.</summary>
    internal const int Reach = ThroatRadius + AlcoveDepth + TubeLining;

    /// <summary>Outward cardinal directions of the alcoves, indexed by the hashed choice, counter-clockwise from +X.</summary>
    private static readonly (int X, int Z)[] Cardinals = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    /// <summary>The top of the shaft: the floor cell under the funnel's bottom, where the ramp's first step starts.</summary>
    internal static int ThroatTop(VolcanoSite site) => site.Floor - WorldGenerationConfig.VolcanoFunnelDepth;

    /// <summary>The ramp's descent over one turn at a column, in half blocks: 0 on +X, rising counter-clockwise to
    /// <see cref="Steps"/> - 1 just before +X again.</summary>
    internal static int Phase(long dx, long dz)
    {
        var angle = Math.Atan2(dz, dx);
        if (angle < 0) angle += 2 * Math.PI;
        return Math.Min((int)(angle * Steps / (2 * Math.PI)), Steps - 1);
    }

    /// <summary>How far, in half blocks, a cell's bottom lies over the ramp surface under it (modulo a turn): 0 or 1 for
    /// the cell a body stands in, <see cref="Steps"/> - 1 for a slab floor (its surface half a block up the cell),
    /// <see cref="Steps"/> - 2 for a full floor block, more for the rock down to the turn below.</summary>
    internal static int Groove(VolcanoSite site, int y, int phase) => Mod(Above(site, y, phase), Steps);

    // The same height over the top turn's surface, unwrapped: not negative over the top turn, which has no ceiling
    private static int Above(VolcanoSite site, int y, int phase) => 2 * (y - ThroatTop(site) - 1) + phase;

    /// <summary>Whether a squared axis distance lies in the ramp band (outside the void, inside the throat).</summary>
    internal static bool InRampBand(long squared) =>
        squared > (long)VoidRadius * VoidRadius && squared <= (long)ThroatRadius * ThroatRadius;

    /// <summary>Whether a squared axis distance lies on the ramp's lip over the void, where its railing stands.</summary>
    internal static bool OnLip(long squared) =>
        squared > (long)VoidRadius * VoidRadius && squared <= (long)(VoidRadius + 1) * (VoidRadius + 1);

    /// <summary>A cell of the shaft tube above the chamber (<paramref name="y"/> at most <see cref="ThroatTop"/>), or
    /// <see cref="VolcanoCell.None"/> outside the tube and its alcoves.</summary>
    internal static VolcanoCell TubeCell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        if (squared <= (long)VoidRadius * VoidRadius) return VolcanoCell.Air;
        var alcove = AlcoveCell(site, dx, y, dz);
        if (alcove is VolcanoCell.Air or VolcanoCell.Chest) return alcove;
        if (InRampBand(squared))
        {
            var phase = Phase(dx, dz);
            var above = Above(site, y, phase);
            var groove = Mod(above, Steps);
            var floor = RampFloor(groove, squared, phase);
            if (floor != VolcanoCell.None) return floor;
            return above >= 0 || groove < 2 * Headroom ? VolcanoCell.Air : VolcanoCell.Lining;
        }
        if (alcove != VolcanoCell.None) return alcove;
        var lined = ThroatRadius + TubeLining;
        return squared <= (long)lined * lined ? VolcanoCell.Lining : VolcanoCell.None;
    }

    /// <summary>The ramp's own cells at a groove height: its slab or full floor (on the lip a full block, a magma stud
    /// on every other pair of steps), the railing over the lip, or <see cref="VolcanoCell.None"/> for the rest.</summary>
    private static VolcanoCell RampFloor(int groove, long squared, int phase)
    {
        var lip = OnLip(squared);
        if (groove >= Steps - 2)
        {
            if (lip) return phase % 4 < 2 ? VolcanoCell.Magma : VolcanoCell.Lining;
            return groove == Steps - 1 ? VolcanoCell.Slab : VolcanoCell.Lining;
        }
        return lip && groove <= 1 ? VolcanoCell.Wall : VolcanoCell.None;
    }

    /// <summary>A cell inside the chamber's ellipsoid: lava round the arena disc up to the lava surface, the disc
    /// itself solid, and above it air but for the ramp's floating ledge (its floor and the block under it, railed on
    /// its lip).</summary>
    internal static VolcanoCell ChamberCell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        if (y == WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1)
        {
            if (dx == 0 && dz == 0) return VolcanoCell.Heart;
            if (dx == ArenaChestAlong && dz == 0) return VolcanoCell.Chest;
        }
        if (y <= WorldGenerationConfig.VolcanoChamberLavaSurfaceY)
            return squared <= (long)ArenaRadius * ArenaRadius ? VolcanoCell.Lining : VolcanoCell.Lava;
        if (!InRampBand(squared)) return VolcanoCell.Air;
        var phase = Phase(dx, dz);
        var groove = Groove(site, y, phase);
        var floor = RampFloor(groove, squared, phase);
        if (floor != VolcanoCell.None) return floor;
        return groove >= Steps - 4 ? VolcanoCell.Lining : VolcanoCell.Air;
    }

    // The arena's own chest stands on the disc's +X edge, facing the center
    private const int ArenaChestAlong = ArenaRadius - 2;

    /// <summary>The cell of the arena's heart, on the disc's center over the lava surface: worldgen's burning
    /// <c>magma_heart</c> (<see cref="VolcanoCell.Heart"/>) until the boss falls (<c>VolcanoBoss</c>).</summary>
    internal static (int X, int Y, int Z) HeartCell(VolcanoSite site) =>
        (site.Deep.AxisX, WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1, site.Deep.AxisZ);

    /// <summary>The cell of the arena's chest, the deepest tier's, on the disc's +X edge facing the heart.</summary>
    internal static (int X, int Y, int Z) ArenaChestCell(VolcanoSite site) =>
        (site.Deep.AxisX + ArenaChestAlong, WorldGenerationConfig.VolcanoChamberLavaSurfaceY + 1, site.Deep.AxisZ);

    /// <summary>Whether a cell lies on the arena: over the disc, in the chamber's air layer right above the lava.</summary>
    internal static bool InArena(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y <= WorldGenerationConfig.VolcanoChamberLavaSurfaceY
            || y > WorldGenerationConfig.VolcanoChamberLavaSurfaceY + Headroom) return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)ArenaRadius * ArenaRadius;
    }

    /// <summary>Whether a cell lies in the open shaft's volume (the void and the ramp band, from the throat down to the
    /// chamber's center height): the dungeon a spawner and a difficulty read.</summary>
    internal static bool InShaft(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y > ThroatTop(site) + Headroom || y <= WorldGenerationConfig.VolcanoChamberCenterY)
            return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)(ThroatRadius + AlcoveDepth) * (ThroatRadius + AlcoveDepth);
    }

    /// <summary>How many alcoves the site's ramp holds: every one whose room and lining stay above the chamber.</summary>
    internal static int AlcoveCount(VolcanoSite site)
    {
        if (!site.Deep.Exists) return 0;
        var count = 0;
        while (AlcoveFits(site, count + 1)) count++;
        return count;
    }

    /// <summary>Alcove <paramref name="index"/> (from 1, top down): the floor cell of its room's back center, where
    /// its chest stands on, and the chest's facing (the engine face index of its front, toward the shaft).</summary>
    internal static (int X, int FloorY, int Z, int Facing) Alcove(VolcanoSite site, int index)
    {
        var (ox, oz) = Cardinals[Direction(site, index)];
        var along = ThroatRadius + AlcoveDepth;
        return (site.Deep.AxisX + ox * along, AlcoveFloor(site, index), site.Deep.AxisZ + oz * along,
            FacingToward(-ox, -oz));
    }

    /// <summary>The cell state of alcove <paramref name="index"/>'s chest: its facing in bits 0-1 and its depth tier
    /// (<see cref="WorldGenerationConfig.VolcanoChestTiers"/> even shares of the alcoves, top down) above them.</summary>
    internal static byte ChestState(VolcanoSite site, int index)
    {
        var tier = (index - 1) * WorldGenerationConfig.VolcanoChestTiers / Math.Max(1, AlcoveCount(site));
        return (byte)(Alcove(site, index).Facing | ChestProfile.TierState(tier));
    }

    /// <summary>The state of the chest at a cell <see cref="VolcanoShape.Classify"/> calls <see cref="VolcanoCell.Chest"/>,
    /// or 0 when no alcove's chest stands there.</summary>
    internal static byte ChestStateAt(VolcanoSite site, int x, int y, int z)
    {
        if ((x, y, z) == ArenaChestCell(site))
            return (byte)(FacingToward(-1, 0) | ChestProfile.TierState(WorldGenerationConfig.VolcanoChestTiers - 1));
        for (var index = 1; index <= AlcoveCount(site); index++)
        {
            var (cx, floorY, cz, _) = Alcove(site, index);
            if (cx == x && cz == z && floorY + 1 == y) return ChestState(site, index);
        }
        return 0;
    }

    /// <summary>The engine face index (north -Z 0, south +Z 1, west -X 2, east +X 3) of a cardinal direction.</summary>
    private static int FacingToward(int x, int z) => x > 0 ? 3 : x < 0 ? 2 : z > 0 ? 1 : 0;

    private static bool AlcoveFits(VolcanoSite site, int index) =>
        AlcoveFloor(site, index) - TubeLining > VolcanoShape.ChamberTop;

    // The hashed cardinal of an alcove: an index into Cardinals, a quarter turn of the ramp each
    private static int Direction(VolcanoSite site, int index) =>
        (int)(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, index) & 3);

    /// <summary>The floor cell under alcove <paramref name="index"/>'s room: the ramp's full floor block where the
    /// alcove's centerline meets the band (a cardinal's phase is a whole number of blocks).</summary>
    private static int AlcoveFloor(VolcanoSite site, int index) =>
        ThroatTop(site) - index * AlcoveSpacing * Pitch - Direction(site, index) * Steps / 8;

    /// <summary>An alcove's room (air), the chest on the floor of its back center, the lining box round it, or
    /// <see cref="VolcanoCell.None"/>.</summary>
    private static VolcanoCell AlcoveCell(VolcanoSite site, long dx, int y, long dz)
    {
        // Alcoves are AlcoveSpacing * Pitch apart vertically, far more than one room and its lining, so only the
        // nearest index can hold the cell.
        var span = AlcoveSpacing * Pitch;
        var nearest = (int)Math.Round((ThroatTop(site) - y) / (double)span);
        for (var index = Math.Max(1, nearest - 1); index <= nearest + 1; index++)
        {
            if (!AlcoveFits(site, index)) break;
            var cell = InAlcove(site, index, dx, y, dz);
            if (cell != VolcanoCell.None) return cell;
        }
        return VolcanoCell.None;
    }

    private static VolcanoCell InAlcove(VolcanoSite site, int index, long dx, int y, long dz)
    {
        var (ox, oz) = Cardinals[Direction(site, index)];
        var along = dx * ox + dz * oz;
        var side = Math.Abs(dx * oz - dz * ox);
        var floor = AlcoveFloor(site, index);
        var rise = y - floor;
        if (along >= ThroatRadius - 2 && along <= ThroatRadius + AlcoveDepth && side <= AlcoveHalfWidth
            && rise >= 1 && rise <= AlcoveHeight)
            return along == ThroatRadius + AlcoveDepth && side == 0 && rise == 1 ? VolcanoCell.Chest : VolcanoCell.Air;
        if (along >= ThroatRadius - 2 && along <= ThroatRadius + AlcoveDepth + TubeLining
            && side <= AlcoveHalfWidth + TubeLining && rise >= 1 - TubeLining && rise <= AlcoveHeight + TubeLining)
            return VolcanoCell.Lining;
        return VolcanoCell.None;
    }

    private static int Mod(int value, int modulus)
    {
        var r = value % modulus;
        return r < 0 ? r + modulus : r;
    }
}
