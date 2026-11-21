using System;
using System.Collections.Generic;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// The volcano dungeon's cave mini-dungeons, pure integer-and-hash geometry of a site and a cell. Every
/// <see cref="WorldGenerationConfig.VolcanoDungeonTurnSpacing"/> turns the ramp's groove is filled solid for
/// <see cref="WorldGenerationConfig.VolcanoDungeonSpanSteps"/> half-steps (<see cref="Blocks"/>), so the spiral ends at an
/// entrance corridor cut outward through the throat's wall; the way on is a cave passage in the rock outside the throat
/// that follows the blocked span round the shaft and comes back in by an exit corridor where the ramp goes on. The
/// passage's floor is the blocked ramp's own helix surface carried outward (so it descends half a block per step, a slab
/// on every other one, and always walks); its centerline radius, width and domed ceiling wander with hashed smooth noise,
/// and it bulges into two rooms, each holding a locked <c>volcanic_chest</c> against its outer wall facing the axis;
/// clumps of glowing magma in its floor light it. The dungeon mobs spawn in the passages alone. A ramp distance
/// <c>u</c> counts the half-steps the ramp has descended from its top surface (<see cref="VolcanoShaft.ThroatTop"/> + 1
/// on +X).
/// </summary>
internal static class VolcanoDungeons
{
    private const int Steps = VolcanoShaft.Steps;
    private const int Span = WorldGenerationConfig.VolcanoDungeonSpanSteps;
    private const int Spacing = WorldGenerationConfig.VolcanoDungeonTurnSpacing;
    private const double CenterRadius = WorldGenerationConfig.VolcanoDungeonRadius;
    private const int Lining = WorldGenerationConfig.VolcanoShaftLining;
    private const int CorridorHeight = WorldGenerationConfig.VolcanoDungeonCorridorHeight;
    private const double CorridorHalfWidth = 1.5;
    private const int RoomsPerDungeon = 2;

    // The noise ranges: width 2.5..4 plus a room's bulge, ceiling 3..5 plus three quarters of it, the centerline +-1
    private const double BaseWidth = 2.5;
    private const double WidthSwing = 1.5;
    private const double RoomBulge = 4;
    private const double RoomReachSteps = 3;
    private const double BaseCeiling = 3;
    private const double CeilingSwing = 2;
    private const double RadiusSwing = 1;
    private const int KnotSteps = 4;

    private const int MaxCeiling = (int)(BaseCeiling + CeilingSwing + 0.75 * RoomBulge) + 1;

    /// <summary>The farthest a dungeon cell (a passage's outer lining) lies from the axis.</summary>
    internal const int Reach = (int)(CenterRadius + RadiusSwing + BaseWidth + WidthSwing + RoomBulge) + 1 + Lining;

    // Salts of the hashed values: the start's phase, the rooms, the three noises
    private const int StartSalt = 0x7D1, RoomSalt = 0x7D2, WidthSalt = 0x7D3, CeilingSalt = 0x7D4, RadiusSalt = 0x7D5,
        MagmaSalt = 0x7D6;

    /// <summary>The ramp distance where dungeon <paramref name="index"/> (from 1, top down) begins: its entrance, on an
    /// even half-step (a whole block) a hashed fraction past its turn.</summary>
    internal static int Start(VolcanoSite site, int index) =>
        (index * Spacing - 1) * Steps + Steps / 4
        + 2 * (int)(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, index * 16 + StartSalt) % (Steps / 8));

    /// <summary>The ramp surface's height, in half blocks, at ramp distance <paramref name="u"/>.</summary>
    internal static int Surface2(VolcanoSite site, int u) => 2 * (VolcanoShaft.ThroatTop(site) + 1) - u;

    /// <summary>How many dungeons the site holds: every one whose exit and lining stay above the chamber.</summary>
    internal static int Count(VolcanoSite site)
    {
        if (!site.Deep.Exists) return 0;
        var count = 0;
        while (Fits(site, count + 1)) count++;
        return count;
    }

    private static bool Fits(VolcanoSite site, int index) =>
        FloorDiv(Surface2(site, Start(site, index) + Span), 2) - Lining - 2 > VolcanoShape.ChamberTop;

    /// <summary>Whether the ramp's groove is filled solid at ramp distance <paramref name="u"/>: inside a dungeon's span.</summary>
    internal static bool Blocks(VolcanoSite site, int u)
    {
        var count = Count(site);
        for (var index = 1; index <= count; index++)
        {
            var start = Start(site, index);
            if (u >= start && u < start + Span) return true;
        }
        return false;
    }

    /// <summary>The entrance corridor's ramp distance (where the spiral stops) and the exit's (where it goes on).</summary>
    internal static (int Entrance, int Exit) Ends(VolcanoSite site, int index)
    {
        var start = Start(site, index);
        return (start, start + Span);
    }

    /// <summary>A dungeon cell: a passage's or corridor's air, a passage floor's slab, a chest, the rock lining round
    /// them, or <see cref="VolcanoCell.None"/> outside every dungeon. The caller lets the ramp band win over lining.</summary>
    internal static VolcanoCell Cell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        if (squared > (long)Reach * Reach) return VolcanoCell.None;
        var r = Math.Sqrt(squared);
        var count = Count(site);
        var lined = VolcanoCell.None;
        for (var index = 1; index <= count; index++)
        {
            var start = Start(site, index);
            var top2 = Surface2(site, start);
            if (2 * y > top2 + 2 * (MaxCeiling + Lining) || 2 * y < top2 - Span - 2 * (Lining + 2)) continue;
            var cell = InDungeon(site, index, start, top2, dx, y, dz, r);
            if (cell is VolcanoCell.Air or VolcanoCell.Chest or VolcanoCell.Slab) return cell;
            if (cell != VolcanoCell.None) lined = cell;
        }
        return lined;
    }

    /// <summary>Whether a cell is a passage's air: where the dungeon mobs spawn.</summary>
    internal static bool InPassage(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists) return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        var squared = dx * dx + dz * dz;
        if (squared > (long)Reach * Reach) return false;
        var r = Math.Sqrt(squared);
        var count = Count(site);
        for (var index = 1; index <= count; index++)
        {
            var start = Start(site, index);
            var top2 = Surface2(site, start);
            if (Passage(site, index, start, top2, dx, y, dz, r) == VolcanoCell.Air) return true;
        }
        return false;
    }

    private static VolcanoCell InDungeon(VolcanoSite site, int index, int start, int top2, long dx, int y, long dz,
        double r)
    {
        var passage = Passage(site, index, start, top2, dx, y, dz, r);
        if (passage is VolcanoCell.Air or VolcanoCell.Chest or VolcanoCell.Slab) return passage;
        var entrance = Corridor(start % Steps, top2, Radius(site, index, 0), dx, y, dz);
        if (entrance == VolcanoCell.Air) return entrance;
        var exit = Corridor((start + Span) % Steps, top2 - Span, Radius(site, index, Span), dx, y, dz);
        if (exit == VolcanoCell.Air) return exit;
        if (passage != VolcanoCell.None) return passage;
        return entrance != VolcanoCell.None ? entrance : exit;
    }

    // A passage cell of dungeon index, whose entrance phase and surface are start % Steps and top2
    private static VolcanoCell Passage(VolcanoSite site, int index, int start, int top2, long dx, int y, long dz,
        double r)
    {
        var offset = Mod(VolcanoShaft.Phase(dx, dz) - start % Steps, Steps);
        // One step of lining past either end closes it
        if (offset > Span + 1 && offset < Steps - 1) return VolcanoCell.None;
        var inside = offset <= Span;
        // The step before the start (one turn round, Steps - 1) caps the start, the step past the end caps the end
        var along = offset == Steps - 1 ? 0 : Math.Min(offset, Span);
        var floor2 = top2 - along;
        var rel = 2 * y - floor2;
        var width = Width(site, index, along);
        var away = Math.Abs(r - Radius(site, index, along));
        if (inside && away <= width)
        {
            if (IsChestColumn(site, index, dx, dz, out var chestY))
            {
                if (y == chestY) return VolcanoCell.Chest;
                // The chest stands on a full block, never on a slab
                if (y == chestY - 1) return VolcanoCell.Lining;
            }
            if (rel == -1) return VolcanoCell.Slab;
            // A full floor block is now and then a glowing magma patch: the passages' only light
            if (rel == -2 && IsMagmaPatch(site, dx, y, dz)) return VolcanoCell.Magma;
            if (rel < -1) return rel >= -2 * (Lining + 1) ? VolcanoCell.Lining : VolcanoCell.None;
            var ceiling = Ceiling(site, index, along, away, width);
            if (rel < 2 * ceiling) return VolcanoCell.Air;
            // Lined up to the highest any ceiling reaches, since a neighbor's dome may stand far higher
            return rel < 2 * (MaxCeiling + Lining) ? VolcanoCell.Lining : VolcanoCell.None;
        }
        if (rel < -2 * (Lining + 1) || rel >= 2 * (MaxCeiling + Lining)) return VolcanoCell.None;
        // The lining wraps the passage at this step and both neighbors, whose width and centerline may jump past it
        for (var step = Math.Max(0, along - 1); step <= Math.Min(Span, along + 1); step++)
            if (Math.Abs(r - Radius(site, index, step)) <= Width(site, index, step) + Lining) return VolcanoCell.Lining;
        return VolcanoCell.None;
    }

    // A corridor straight out from the ramp to the passage's centerline at radius reach, its floor at surface2, centered
    // on the edge between the ramp's steps phase - 1 and phase (the last open step and the first blocked one at an
    // entrance, the last blocked and the first open at an exit), so it opens onto the open one
    private static VolcanoCell Corridor(int phase, int surface2, double reach, long dx, int y, long dz)
    {
        var angle = phase * 2 * Math.PI / Steps;
        var (sin, cos) = Math.SinCos(angle);
        var along = dx * cos + dz * sin;
        var side = Math.Abs(dz * cos - dx * sin);
        if (along < VolcanoShaft.ThroatRadius - 2 || along > reach + Lining || side > CorridorHalfWidth + Lining)
            return VolcanoCell.None;
        var rel = 2 * y - surface2;
        if (rel < -2 * (Lining + 1) || rel >= 2 * (CorridorHeight + Lining)) return VolcanoCell.None;
        if (along <= reach && side <= CorridorHalfWidth && rel >= 0 && rel < 2 * CorridorHeight) return VolcanoCell.Air;
        return VolcanoCell.Lining;
    }

    /// <summary>Every dungeon chest of the site, top down: its cell and facing (the engine face index toward the axis).</summary>
    internal static List<(int X, int Y, int Z, int Facing)> Chests(VolcanoSite site)
    {
        var chests = new List<(int, int, int, int)>();
        var count = Count(site);
        for (var index = 1; index <= count; index++)
        for (var room = 0; room < RoomsPerDungeon; room++)
        {
            var (dx, dz) = ChestColumn(site, index, room);
            ChestFloor(site, index, dx, dz, out var y);
            chests.Add((site.Deep.AxisX + (int)dx, y, site.Deep.AxisZ + (int)dz, Facing(-dx, -dz)));
        }
        return chests;
    }

    /// <summary>The state of the dungeon chest at a cell, or null when none stands there: its facing in bits 0-1 and its
    /// tier above them, its depth tier (<see cref="WorldGenerationConfig.VolcanoChestTiers"/> even shares of the chests,
    /// top down), plus <see cref="WorldGenerationConfig.VolcanoChestTiers"/> for the one chest per site (by hash) whose
    /// table guarantees the boss's summoning item.</summary>
    internal static byte? ChestStateAt(VolcanoSite site, int x, int y, int z)
    {
        var chests = Chests(site);
        for (var i = 0; i < chests.Count; i++)
        {
            var (cx, cy, cz, facing) = chests[i];
            if (cx != x || cy != y || cz != z) continue;
            var tier = i * WorldGenerationConfig.VolcanoChestTiers / chests.Count;
            if (i == HeartChest(site, chests.Count)) tier += WorldGenerationConfig.VolcanoChestTiers;
            return (byte)(facing | ChestProfile.TierState(tier));
        }
        return null;
    }

    /// <summary>The index (into <see cref="Chests"/>) of the one chest whose table guarantees the summoning item.</summary>
    internal static int HeartChest(VolcanoSite site, int chestCount) =>
        chestCount == 0 ? -1 : (int)(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, RoomSalt * 7) % (ulong)chestCount);

    private static bool IsChestColumn(VolcanoSite site, int index, long dx, long dz, out int chestY)
    {
        for (var room = 0; room < RoomsPerDungeon; room++)
        {
            var (cx, cz) = ChestColumn(site, index, room);
            if (cx != dx || cz != dz) continue;
            ChestFloor(site, index, cx, cz, out chestY);
            return true;
        }
        chestY = 0;
        return false;
    }

    // A room's chest column, axis-relative: against the room's outer wall at its center step
    private static (long Dx, long Dz) ChestColumn(VolcanoSite site, int index, int room)
    {
        var along = RoomCenter(site, index, room);
        var reach = Radius(site, index, along) + Width(site, index, along) - 1.5;
        var angle = ((Start(site, index) + along) % Steps + 0.5) * 2 * Math.PI / Steps;
        var (sin, cos) = Math.SinCos(angle);
        return ((long)Math.Round(reach * cos), (long)Math.Round(reach * sin));
    }

    // The chest's cell height: on the passage floor of its own column's step, raised onto a full block over a slab
    private static void ChestFloor(VolcanoSite site, int index, long dx, long dz, out int chestY)
    {
        var start = Start(site, index);
        var offset = Mod(VolcanoShaft.Phase(dx, dz) - start % Steps, Steps);
        var along = offset == Steps - 1 ? 0 : Math.Min(offset, Span);
        chestY = FloorDiv(Surface2(site, start) - along + 1, 2);
    }

    private static int RoomCenter(VolcanoSite site, int index, int room)
    {
        var roll = (int)(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, index * 16 + room + RoomSalt) % 5);
        return (room == 0 ? Span / 4 - 1 : 3 * Span / 4 - 3) + roll;
    }

    private static double Width(VolcanoSite site, int index, int along)
    {
        var bulge = 0.0;
        for (var room = 0; room < RoomsPerDungeon; room++)
            bulge = Math.Max(bulge, RoomBulge * Math.Max(0, 1 - Math.Abs(along - RoomCenter(site, index, room)) / RoomReachSteps));
        var width = BaseWidth + WidthSwing * Noise(site, index, along, WidthSalt) + bulge;
        // Narrowing to the corridors at either end
        return Math.Min(width, 2 + Math.Min(along, Span - along));
    }

    private static double Radius(VolcanoSite site, int index, int along) =>
        CenterRadius + RadiusSwing * (2 * Noise(site, index, along, RadiusSalt) - 1);

    // The ceiling's height in blocks over the floor at a distance from the centerline: a dome, lowest at the walls
    private static int Ceiling(VolcanoSite site, int index, int along, double away, double width)
    {
        var bulge = 0.0;
        for (var room = 0; room < RoomsPerDungeon; room++)
            bulge = Math.Max(bulge, Math.Max(0, 1 - Math.Abs(along - RoomCenter(site, index, room)) / RoomReachSteps));
        var crown = BaseCeiling + CeilingSwing * Noise(site, index, along, CeilingSalt) + 0.75 * RoomBulge * bulge;
        var edge = away / Math.Max(1, width);
        return (int)Math.Ceiling(2 + (crown - 2) * (1 - edge * edge));
    }

    // A hashed share of the passages' floor cells, in clumps of a 2x2 column block each
    private static bool IsMagmaPatch(VolcanoSite site, long dx, int y, long dz) =>
        SplitMix64.Unit(SplitMix64.Hash((int)(dx >> 1) + site.Deep.AxisX, (int)(dz >> 1) + site.Deep.AxisZ, y + MagmaSalt), 0)
        < WorldGenerationConfig.VolcanoDungeonMagmaShare;

    // Smooth 0..1 value noise along a passage: hashed knots every KnotSteps half-steps, smoothstepped between
    private static double Noise(VolcanoSite site, int index, int along, int salt)
    {
        var knot = along / KnotSteps;
        var t = (along % KnotSteps) / (double)KnotSteps;
        t = t * t * (3 - 2 * t);
        var a = Knot(site, index, knot, salt);
        var b = Knot(site, index, knot + 1, salt);
        return a + (b - a) * t;
    }

    private static double Knot(VolcanoSite site, int index, int knot, int salt) =>
        SplitMix64.Unit(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, salt), index * 64 + knot);

    /// <summary>The engine face index (north -Z 0, south +Z 1, west -X 2, east +X 3) nearest a horizontal direction.</summary>
    internal static int Facing(long x, long z) =>
        Math.Abs(x) >= Math.Abs(z) ? (x > 0 ? 3 : 2) : (z > 0 ? 1 : 0);

    private static int Mod(int value, int modulus)
    {
        var r = value % modulus;
        return r < 0 ? r + modulus : r;
    }

    private static int FloorDiv(int value, int divisor) => (int)Math.Floor(value / (double)divisor);
}
