using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// Pure integer geometry of the volcano dungeon's shaft: the open void on a site's deep axis, from the crater funnel's
/// bottom (the throat, <see cref="ThroatTop"/>) down into the chamber, and the band round it, which holds the two
/// helical stairs and every hall's balcony (<see cref="VolcanoHalls"/>), so each floor looks down the void onto the
/// lava. A stair is a slot cut into the void's wall, open to the void behind a charred stone railing on its lip, whose
/// surface drops half a block every 1/<see cref="Steps"/> of a turn (counter-clockwise seen from above, a slab on every
/// other step); a glowing magma stud lies in the lip's floor every few steps. The first helix leaves the crater floor
/// between two basalt pylons, wherever brings it down onto the gate hall's balcony; the second joins the foundry's
/// balcony to the vault's. Round the hole the crater floor is cobbled and railed. Every function is a pure function of
/// the site and the cell, so the point query (<see cref="VolcanoShape.Classify"/>) equals the stamp.
/// </summary>
internal static class VolcanoShaft
{
    private const int VoidRadius = WorldGenerationConfig.VolcanoShaftVoidRadius;
    private const int StairRadius = WorldGenerationConfig.VolcanoShaftStairRadius;
    internal const int ThroatRadius = WorldGenerationConfig.VolcanoThroatRadius;
    private const int TubeLining = WorldGenerationConfig.VolcanoShaftLining;
    private const int Headroom = WorldGenerationConfig.VolcanoShaftHeadroom;

    /// <summary>Half-block steps per turn of a helix.</summary>
    internal const int Steps = WorldGenerationConfig.VolcanoShaftSteps;

    /// <summary>The step a helix comes down onto a balcony at, on the right of the halls' line, and the one the second
    /// helix leaves the foundry's balcony at, on its left: just past a hall's side walls.</summary>
    internal const int ArrivalStep = Steps - DepartureStep, DepartureStep = 5;

    // Flat steps before a helix's first and after its last, which join it to the balcony or the crater floor
    private const int FlatSteps = 3;
    // The stair's body under its surface, in half blocks
    private const int Body = 4;
    private const int PylonHeight = 4;

    /// <summary>The farthest any dungeon cell lies from the axis, per horizontal axis.</summary>
    internal const int Reach = VolcanoHalls.Reach;

    /// <summary>The top of the shaft: the floor cell under the funnel's bottom, where the first helix starts.</summary>
    internal static int ThroatTop(VolcanoSite site) => site.Floor - WorldGenerationConfig.VolcanoFunnelDepth;

    /// <summary>The highest cell the shaft owns: the tops of the pylons on the crater floor.</summary>
    internal static int Top(VolcanoSite site) => ThroatTop(site) + PylonHeight;

    /// <summary>The step of a local column: 0 on the entrance side's line, rising counter-clockwise to
    /// <see cref="Steps"/> - 1 just before it again.</summary>
    internal static int Phase(long a, long b)
    {
        var angle = Math.Atan2(b, a);
        if (angle < 0) angle += 2 * Math.PI;
        return Math.Min((int)(angle * Steps / (2 * Math.PI)), Steps - 1);
    }

    /// <summary>Whether an axis-relative column lies on the band's lip over the void, where the railings stand.</summary>
    internal static bool OnLip(long a, long b) =>
        !PixelCircle.Contains(VoidRadius, a, b) && PixelCircle.Contains(VoidRadius + 1, a, b);

    private static bool InBand(long a, long b) =>
        !PixelCircle.Contains(VoidRadius, a, b) && PixelCircle.Contains(StairRadius, a, b);

    /// <summary>A dungeon cell outside the chamber's open ellipsoid: the void, a stair, a room
    /// (<see cref="VolcanoHalls.Cell"/>), the crater's ring and pylons, the lining round them, or
    /// <see cref="VolcanoCell.None"/>.</summary>
    internal static VolcanoCell Cell(VolcanoSite site, long dx, int y, long dz)
    {
        var layout = VolcanoLayout.Of(site);
        if (y > layout.Top + PylonHeight) return VolcanoCell.None;
        var (a, b) = layout.ToLocal(dx, dz);
        if (y > layout.Top) return CraterCell(layout, a, b, y);
        var tube = TubeCell(layout, a, b, y, out var open);
        if (open) return tube;
        var room = VolcanoHalls.Cell(site, layout, a, b, y, out _);
        return room != VolcanoCell.None ? room : tube;
    }

    // The void, a stair cell (both open: they win over a room's shell), or the band's and the tube's lining
    private static VolcanoCell TubeCell(VolcanoLayout layout, long a, long b, int y, out bool open)
    {
        open = true;
        if (PixelCircle.Contains(VoidRadius, a, b)) return VolcanoCell.Air;
        if (InBand(a, b))
        {
            var stair = StairCell(layout, Phase(a, b), OnLip(a, b), y);
            if (stair != VolcanoCell.None) return stair;
        }
        open = false;
        const int lined = StairRadius + TubeLining;
        if (!PixelCircle.Contains(lined, a, b) || y <= VolcanoShape.ChamberTop) return VolcanoCell.None;
        // The crater floor is cobbled round the hole
        return y == layout.Top ? VolcanoCell.Paving : VolcanoCell.Lining;
    }

    private static VolcanoCell StairCell(VolcanoLayout layout, int phase, bool lip, int y)
    {
        var first = Helix(2 * (layout.Top + 1), 2 * (layout.Top + 1 - layout.GateHall), phase, lip, y);
        return first != VolcanoCell.None ? first
            : Helix(2 * layout.Foundry, 2 * (layout.Foundry - layout.Vault), phase, lip, y);
    }

    // The first helix's starting step: wherever brings its last one down onto the gate hall's balcony
    private static int FirstStep(VolcanoLayout layout) =>
        Mod(ArrivalStep - 2 * (layout.Top + 1 - layout.GateHall), Steps);

    /// <summary>
    /// A cell of the helix whose surface starts at <paramref name="top2"/> (half blocks) and falls
    /// <paramref name="total"/> half-steps to end on <see cref="ArrivalStep"/>, a few flat steps joining it on at either
    /// end: its air (a headroom over the surface), its floor (a slab on the half steps, two blocks of body under it; on
    /// the lip a full block, now and then an ember crystal) or the lip's railing, in which a brazier stands as a post every
    /// few steps, so every step shows from the one before; <see cref="VolcanoCell.None"/> for the rest.
    /// </summary>
    private const int StudDrop = 4, PostEvery = 4;

    private static VolcanoCell Helix(int top2, int total, int phase, bool lip, int y)
    {
        var along = Mod(phase - (ArrivalStep - total), Steps) - Steps;
        for (; along <= total + FlatSteps; along += Steps)
        {
            if (along < -FlatSteps) continue;
            var fallen = Math.Clamp(along, 0, total);
            var rel = 2 * y - (top2 - fallen);
            if (rel < -Body || rel >= 2 * Headroom) continue;
            if (!lip) return rel >= 0 ? VolcanoCell.Air : rel == -1 ? VolcanoCell.Slab : VolcanoCell.Lining;
            // A brazier post carries a piece of railing as its cap, so nobody stands on it
            var post = along % PostEvery == 0;
            if (rel >= 2) return post && rel < 4 ? VolcanoCell.Wall : VolcanoCell.Air;
            if (rel >= 0) return post ? VolcanoCell.Brazier : VolcanoCell.Wall;
            // An ember crystal every few blocks of the fall glows red under the railing
            return rel >= -2 && (fallen >> 1) % StudDrop == 0 ? VolcanoCell.Ember : VolcanoCell.Lining;
        }
        return VolcanoCell.None;
    }

    // Over the crater floor: the railing round the hole (but where the first helix's slot opens under it) and the two
    // basalt pylons, capped with magma, that flank the stair's top step
    private static VolcanoCell CraterCell(VolcanoLayout layout, long a, long b, int y)
    {
        const int outer = StairRadius + TubeLining;
        var lip = OnLip(a, b);
        if (!lip && (PixelCircle.Contains(StairRadius, a, b) || !PixelCircle.Contains(outer, a, b))) return VolcanoCell.None;
        var phase = Phase(a, b);
        if (phase == Mod(FirstStep(layout) - FlatSteps - 1, Steps))
            return y == layout.Top + PylonHeight ? VolcanoCell.Magma : VolcanoCell.Basalt;
        if (!lip || y != layout.Top + 1) return VolcanoCell.None;
        var under = Helix(2 * (layout.Top + 1), 2 * (layout.Top + 1 - layout.GateHall), phase, true, layout.Top);
        return under is VolcanoCell.Air or VolcanoCell.Wall ? VolcanoCell.None : VolcanoCell.Wall;
    }

    /// <summary>Whether a standing cell lies in the boss arena (<see cref="VolcanoArena.InArena"/>).</summary>
    internal static bool InArena(VolcanoSite site, int x, int y, int z) => VolcanoArena.InArena(site, x, y, z);

    /// <summary>Whether a cell lies in the volcano dungeon's volume (the shaft, its halls, stairwells and antechamber,
    /// from the throat down to the gate's level): where a target is in the dungeon and other spawners keep out.</summary>
    internal static bool InShaft(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y > ThroatTop(site) + Headroom || y < VolcanoLayout.GateLevel - 1) return false;
        return Math.Abs((long)x - site.Deep.AxisX) <= Reach && Math.Abs((long)z - site.Deep.AxisZ) <= Reach;
    }

    /// <summary>The state of the chest at a cell <see cref="VolcanoShape.Classify"/> calls <see cref="VolcanoCell.Chest"/>:
    /// the arena's (<see cref="VolcanoArena.ChestState"/>) or a hall's (<see cref="VolcanoRooms.Chests"/>), 0 where none
    /// stands.</summary>
    internal static byte ChestStateAt(VolcanoSite site, int x, int y, int z)
    {
        if ((x, y, z) == VolcanoArena.ChestCellOf(site)) return VolcanoArena.ChestState(site);
        foreach (var (cx, cy, cz, state) in VolcanoRooms.Chests(site))
            if (cx == x && cy == y && cz == z) return state;
        return 0;
    }

    /// <summary>The lower cells of the site's two waystones: the gate hall's, in its court off the first helix, and the
    /// antechamber's, before the arena's gate.</summary>
    internal static List<(int X, int Y, int Z)> WaystoneCells(VolcanoSite site)
    {
        var layout = VolcanoLayout.Of(site);
        var cells = new List<(int, int, int)>();
        foreach (var (a, b, y) in new[] { VolcanoHalls.UpperWaystone(layout), VolcanoHalls.LowerWaystone(layout) })
        {
            var (dx, dz) = layout.ToWorld(a, b);
            cells.Add((site.Deep.AxisX + dx, y, site.Deep.AxisZ + dz));
        }
        return cells;
    }

    /// <summary>The non-negative remainder of <paramref name="value"/> by <paramref name="modulus"/>.</summary>
    internal static int Mod(int value, int modulus)
    {
        var r = value % modulus;
        return r < 0 ? r + modulus : r;
    }
}
