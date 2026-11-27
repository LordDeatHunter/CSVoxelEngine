using System;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// Pure integer geometry of the volcano dungeon: the open shaft on a site's deep axis, from the crater funnel's bottom
/// (the throat, <see cref="ThroatTop"/>) down into the chamber. A central void stays open the whole way; the band around
/// it is a helical ramp groove cut into solid lining, whose surface drops half a block every 1/<see cref="Steps"/> of a
/// turn (counter-clockwise seen from above, from +X toward +Z), so a turn descends <see cref="Pitch"/> blocks and every
/// other step is a slab. A charred stone railing runs along the ramp's edge over the void, with glowing magma studs in
/// the floor under it (no daylight reaches below the throat). Every turn, the top one too, is roofed once it lies a
/// headroom under the one above it (for the top turn, the crater floor), so the stairs rise out of a sloping slot in the
/// floor rather than an open trench, and the hole is only the void's width; a room off the first turn holds a waystone. Every few turns the groove is filled solid and the way on runs
/// through a cave mini-dungeon outside the throat (<see cref="VolcanoDungeons"/>); inside the chamber the ramp goes on as
/// a floating ledge down onto the boss platform over the lava (<see cref="VolcanoArena"/>). Every function is a pure
/// function of the site and the cell, so the point query (<see cref="VolcanoShape.Classify"/>) equals the stamp.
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
    private const int RoomDepth = WorldGenerationConfig.VolcanoWaystoneRoomDepth;
    private const int RoomHalfWidth = WorldGenerationConfig.VolcanoWaystoneRoomHalfWidth;
    private const int RoomHeight = WorldGenerationConfig.VolcanoWaystoneRoomHeight;

    /// <summary>The farthest any shaft cell (a dungeon passage's outer lining) lies from the axis, per horizontal axis.</summary>
    internal const int Reach = VolcanoDungeons.Reach;

    /// <summary>Outward cardinal directions, counter-clockwise from +X: a quarter turn of the ramp each.</summary>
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

    // The same height over the top turn's surface, unwrapped: not negative over the top turn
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
        var dungeon = VolcanoDungeons.Cell(site, dx, y, dz, squared);
        if (dungeon is VolcanoCell.Air or VolcanoCell.Chest or VolcanoCell.Slab) return dungeon;
        var room = WaystoneRoomCell(site, dx, y, dz);
        if (room is VolcanoCell.Air or VolcanoCell.Waystone or VolcanoCell.WaystoneUpper) return room;
        if (InRampBand(squared)) return RampCell(site, y, squared, Phase(dx, dz));
        if (dungeon != VolcanoCell.None) return dungeon;
        if (room != VolcanoCell.None) return room;
        var lined = ThroatRadius + TubeLining;
        return squared <= (long)lined * lined ? VolcanoCell.Lining : VolcanoCell.None;
    }

    // A ramp band cell above the chamber: the ramp's floor, railing and headroom, filled solid across a dungeon's span
    private static VolcanoCell RampCell(VolcanoSite site, int y, long squared, int phase)
    {
        var above = Above(site, y, phase);
        var groove = Mod(above, Steps);
        var floor = RampFloor(groove, squared, phase);
        // Rock over the headroom, the top turn included: its roof is the crater floor, so its stairs come up out of a
        // slot in it instead of an open trench whose seam drops a whole turn beside the top step
        if (floor == VolcanoCell.None && groove >= 2 * Headroom) return VolcanoCell.Lining;
        // The ramp distance of the surface this cell belongs to: the one under it, or the one it floors
        var surface2 = 2 * y - groove + (groove >= Steps - 2 ? Steps : 0);
        if (VolcanoDungeons.Blocks(site, 2 * (ThroatTop(site) + 1) - surface2)) return VolcanoCell.Lining;
        return floor != VolcanoCell.None ? floor : VolcanoCell.Air;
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

    /// <summary>A cell inside the chamber's ellipsoid: the boss platform (<see cref="VolcanoArena.Cell"/>), lava under it
    /// up to the lava surface, and above it air but for the ramp's floating ledge (its floor and the block under it,
    /// railed on its lip), which stops at its last step onto the platform (<see cref="VolcanoArena.LandingU"/>).</summary>
    internal static VolcanoCell ChamberCell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        var arena = VolcanoArena.Cell(site, dx, y, dz, squared);
        if (arena != VolcanoCell.None) return arena;
        if (y <= WorldGenerationConfig.VolcanoChamberLavaSurfaceY) return VolcanoCell.Lava;
        if (!InRampBand(squared)) return VolcanoCell.Air;
        var phase = Phase(dx, dz);
        var groove = Groove(site, y, phase);
        // The ramp distance of the surface this cell belongs to, as in RampCell: none of the ledge lies past its landing
        var surface2 = 2 * y - groove + (groove >= Steps - 2 ? Steps : 0);
        if (2 * (ThroatTop(site) + 1) - surface2 > VolcanoArena.LandingU(site)) return VolcanoCell.Air;
        var floor = RampFloor(groove, squared, phase);
        if (floor != VolcanoCell.None) return floor;
        return groove >= Steps - 4 ? VolcanoCell.Lining : VolcanoCell.Air;
    }

    /// <summary>Whether a standing cell lies on the boss platform (<see cref="VolcanoArena.OnPlatform"/>).</summary>
    internal static bool InArena(VolcanoSite site, int x, int y, int z) => VolcanoArena.OnPlatform(site, x, y, z);

    /// <summary>Whether a cell lies in the volcano dungeon's volume (the shaft, its waystone room and its mini-dungeons,
    /// from the throat down to the chamber's center height): where a target is in the dungeon and other spawners keep out.</summary>
    internal static bool InShaft(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y > ThroatTop(site) + Headroom || y <= WorldGenerationConfig.VolcanoChamberCenterY)
            return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)Reach * Reach;
    }

    /// <summary>The state of the chest at a cell <see cref="VolcanoShape.Classify"/> calls <see cref="VolcanoCell.Chest"/>:
    /// the arena's (<see cref="VolcanoArena.ChestState"/>) or a dungeon's (<see cref="VolcanoDungeons.ChestStateAt"/>), 0
    /// where none stands.</summary>
    internal static byte ChestStateAt(VolcanoSite site, int x, int y, int z)
    {
        if ((x, y, z) == VolcanoArena.ChestCellOf(site)) return VolcanoArena.ChestState(site);
        return VolcanoDungeons.ChestStateAt(site, x, y, z) ?? 0;
    }

    /// <summary>The waystone room's lower waystone cell: on the floor of its back center, off the ramp's first turn on a
    /// hashed cardinal (+Z, -X or -Z, a quarter to three quarters of a turn down).</summary>
    internal static (int X, int Y, int Z) WaystoneCell(VolcanoSite site)
    {
        var (ox, oz) = Cardinals[RoomDirection(site)];
        var along = ThroatRadius + RoomDepth - 1;
        return (site.Deep.AxisX + ox * along, RoomFloor(site) + 1, site.Deep.AxisZ + oz * along);
    }

    private static int RoomDirection(VolcanoSite site) =>
        1 + (int)(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, 0x3A7) % 3);

    // The full floor block under the room: the ramp's, where the room's centerline crosses it (a cardinal's phase is a
    // whole number of blocks down)
    private static int RoomFloor(VolcanoSite site) => ThroatTop(site) - RoomDirection(site) * Steps / 8;

    /// <summary>The waystone room's air, its waystone's two halves, the lining box round it, or
    /// <see cref="VolcanoCell.None"/>.</summary>
    private static VolcanoCell WaystoneRoomCell(VolcanoSite site, long dx, int y, long dz)
    {
        var rise = y - RoomFloor(site);
        if (rise < 1 - TubeLining || rise > RoomHeight + TubeLining) return VolcanoCell.None;
        var (ox, oz) = Cardinals[RoomDirection(site)];
        var along = dx * ox + dz * oz;
        var side = Math.Abs(dx * oz - dz * ox);
        if (along >= ThroatRadius - 2 && along <= ThroatRadius + RoomDepth && side <= RoomHalfWidth
            && rise >= 1 && rise <= RoomHeight)
        {
            if (along != ThroatRadius + RoomDepth - 1 || side != 0) return VolcanoCell.Air;
            return rise switch { 1 => VolcanoCell.Waystone, 2 => VolcanoCell.WaystoneUpper, _ => VolcanoCell.Air };
        }
        return along >= ThroatRadius - 2 && along <= ThroatRadius + RoomDepth + TubeLining
            && side <= RoomHalfWidth + TubeLining ? VolcanoCell.Lining : VolcanoCell.None;
    }

    /// <summary>The non-negative remainder of <paramref name="value"/> by <paramref name="modulus"/>.</summary>
    internal static int Mod(int value, int modulus)
    {
        var r = value % modulus;
        return r < 0 ? r + modulus : r;
    }
}
