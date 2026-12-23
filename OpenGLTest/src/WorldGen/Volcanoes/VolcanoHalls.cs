using System;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// The volcano dungeon's built rooms, pure integer geometry in the local coordinates of <see cref="VolcanoLayout"/>:
/// three halls stacked on the entrance side of the shaft, each opening on the void with a railed balcony, the two
/// stairwells past their far ends, the antechamber and the arena's gate. The way down crosses every hall end to end:
/// in from the balcony and out by the stairwell on the gate hall and the vault, the other way through the foundry.
/// <list type="bullet">
/// <item>The <b>gate hall</b>: a court with a waystone under two lanterns, a ruined gate (a basalt arch in a wall whose
/// one shoulder has fallen), the guard room behind it and an armory off that.</item>
/// <item>The <b>foundry</b>: taller, lit by lava alone: a gutter along either wall behind a basalt curb, two curbed
/// casting pits under hanging hoods, and a slag store off its side.</item>
/// <item>The <b>vault</b>: a long colonnade of basalt pillars with glowing capitals over an obsidian aisle, a chest
/// alcove in either wall and the heart chest on a dais before the last stairwell.</item>
/// <item>The <b>antechamber</b>: a whole, quiet room with the second waystone, between the last stairwell and the
/// gate, a basalt-framed tunnel through the chamber's wall in line with the entrance arm.</item>
/// </list>
/// Walls and ceilings are charred brick that has fallen away to raw rock in hashed clumps, some of them glowing; floors
/// are cobbled. Every room is wrapped in a shell <see cref="WorldGenerationConfig.VolcanoShaftLining"/> thick (three
/// under a floor, so a gutter never lies on the outside), which seals it against the terrain.
/// </summary>
internal static class VolcanoHalls
{
    private const int HalfWidth = WorldGenerationConfig.VolcanoHallHalfWidth;
    private const int Lining = WorldGenerationConfig.VolcanoShaftLining;
    private const int FloorDepth = Lining + 1;
    private const int UpperEnd = WorldGenerationConfig.VolcanoUpperHallEnd;
    private const int VaultEnd = WorldGenerationConfig.VolcanoVaultEnd;
    private const int AntechamberStart = WorldGenerationConfig.VolcanoAntechamberStart;

    // Where a hall's box starts: inside the void, so its balcony is whatever of it lies past the void's edge
    private const int HallStart = 9;
    private const int GateHallHeight = 7, FoundryHeight = 9, VaultHeight = 7, AntechamberHeight = 6, SideRoomHeight = 5;
    private const int DoorHalfWidth = 1, DoorHeight = 4;
    private const int AntechamberHalfWidth = 5;

    /// <summary>The first cell along the hall of the upper stairwell (gate hall to foundry) and of the lower one (vault
    /// to antechamber): past the hall's end wall.</summary>
    internal const int UpperWell = UpperEnd + 1 + Lining, LowerWell = VaultEnd + 1 + Lining;

    // A stairwell's door corner lies on the hall's line: its low corner across the hall
    private const int WellSide = -DoorHalfWidth;

    /// <summary>The gate's tunnel through the chamber's wall, along the hall: from the wall's inner face to the antechamber.</summary>
    internal const int GateStart = WorldGenerationConfig.VolcanoChamberRadius, GateEnd = AntechamberStart - 1;

    /// <summary>Half the gate's width, the entrance arm's.</summary>
    internal const int GateHalfWidth = 2;

    private const int GateHeight = 5;

    /// <summary>The farthest any room's shell lies from the axis, per horizontal axis.</summary>
    internal const int Reach = LowerWell + VolcanoStairwell.Side + Lining - 1;

    // The side rooms: the gate hall's armory on the left of its guard room, the foundry's slag store on its right
    private const int ArmoryStart = 36, ArmoryEnd = 44, StoreStart = 30, StoreEnd = 38;
    private const int SideRoomNear = HalfWidth + Lining + 1, SideRoomFar = SideRoomNear + 6;

    // The gate hall: the ruined gate's wall, the waystone and the court's lanterns
    private const int RuinStart = 30, RuinEnd = 31, ArchHalfWidth = 2, ArchHeight = 5;
    private const int GateHallWaystoneA = 21, WaystoneB = 4;

    // The foundry: the casting pits' centers, the gutters' span and the gap the slag store's door leaves in one
    private const int FirstPit = 23, SecondPit = 39, GutterStart = 18, GutterEnd = 44;

    // The vault: its colonnade and the alcoves
    private const int PillarStart = 20, PillarEnd = 56, PillarSpacing = 6, PillarB = 4;
    private const int AlcoveStart = 34, AlcoveEnd = 36, AlcoveHeight = 4;

    private const int AntechamberWaystoneA = 57;
    private const int LightB = 3, LightSpacing = 6, LightHeight = 2;
    private const int BreakSalt = 0x7D1, RubbleSalt = 0x7D2;

    private enum Where { Outside, Shell, Inside }

    /// <summary>The gate hall's waystone and the antechamber's: the lower cell of each, local column and height.</summary>
    internal static (int A, int B, int Y) UpperWaystone(VolcanoLayout layout) => (GateHallWaystoneA, WaystoneB, layout.GateHall);

    /// <inheritdoc cref="UpperWaystone"/>
    internal static (int A, int B, int Y) LowerWaystone(VolcanoLayout layout) => (AntechamberWaystoneA, WaystoneB, layout.Gate);

    /// <summary>
    /// A room cell: what stands inside a room (<paramref name="open"/>, which wins over any shell), a room's shell, or
    /// <see cref="VolcanoCell.None"/> outside them all.
    /// </summary>
    internal static VolcanoCell Cell(VolcanoSite site, VolcanoLayout layout, long a, long b, int y, out bool open)
    {
        open = false;
        if (a < HallStart - Lining || a > Reach || Math.Abs(b) > SideRoomFar + Lining) return VolcanoCell.None;
        var best = VolcanoCell.None;
        var la = (int)a;
        var lb = (int)b;
        if (y >= layout.Foundry - FloorDepth
            && Take(VolcanoStairwell.Cell(la - UpperWell, lb - WellSide, y, layout.GateHall, layout.UpperLoops, out open),
                open, ref best)) return best;
        if (Take(VolcanoStairwell.Cell(la - LowerWell, lb - WellSide, y, layout.Vault,
                    WorldGenerationConfig.VolcanoVaultRise / WorldGenerationConfig.VolcanoStairwellLoopDrop, out open),
                open, ref best)) return best;
        if (Take(GateHall(site, la, lb, y - layout.GateHall, y, out open), open, ref best)) return best;
        if (Take(Foundry(site, la, lb, y - layout.Foundry, y, out open), open, ref best)) return best;
        if (Take(Vault(site, la, lb, y - layout.Vault, y, out open), open, ref best)) return best;
        if (Take(GateLevel(la, lb, y - layout.Gate, out open), open, ref best)) return best;
        open = false;
        return best;
    }

    // Keeps the first shell met and reports an open cell, which ends the search
    private static bool Take(VolcanoCell cell, bool open, ref VolcanoCell best)
    {
        if (open) best = cell;
        else if (best == VolcanoCell.None) best = cell;
        return open;
    }

    private static Where Box(int a, int b, int h, int a0, int a1, int b0, int b1, int height)
    {
        if (a >= a0 && a <= a1 && b >= b0 && b <= b1 && h >= 0 && h < height) return Where.Inside;
        return a >= a0 - Lining && a <= a1 + Lining && b >= b0 - Lining && b <= b1 + Lining && h >= -FloorDepth
            && h < height + Lining ? Where.Shell : Where.Outside;
    }

    private static bool InBox(int a, int b, int h, int a0, int a1, int b0, int b1, int height) =>
        Box(a, b, h, a0, a1, b0, b1, height) == Where.Inside;

    // A door through a hall's end wall into its stairwell, on the hall's line
    private static bool InEndDoor(int a, int b, int h, int hallEnd) =>
        InBox(a, b, h, hallEnd + 1, hallEnd + Lining, -DoorHalfWidth, DoorHalfWidth, DoorHeight);

    // A side room's door through a hall's side wall: three wide in the middle of the room, on side (1 left, -1 right)
    private static bool InSideDoor(int a, int b, int h, int start, int end, int side) =>
        InBox(a, side * b, h, (start + end) / 2 - 1, (start + end) / 2 + 1, HalfWidth + 1, HalfWidth + Lining, DoorHeight - 1);

    // A side room: its chests against the far wall and a magma stud in the middle of its floor
    private static VolcanoCell SideRoom(VolcanoSite site, int floor, int a, int b, int h, int y, int start, int end,
        int side, out bool open)
    {
        var where = Box(a, side * b, h, start, end, SideRoomNear, SideRoomFar, SideRoomHeight);
        open = where == Where.Inside;
        if (open) return VolcanoRooms.IsChest(floor, a, b, h) ? VolcanoCell.Chest : VolcanoCell.Air;
        if (where == Where.Outside) return VolcanoCell.None;
        var middle = a == (start + end) / 2 && side * b == (SideRoomNear + SideRoomFar) / 2;
        if (middle && h == -1) return VolcanoCell.Magma;
        if (middle && h == SideRoomHeight) return VolcanoCell.Brazier;
        // and a brazier at head height in the middle of either end wall, over the chests' corners
        if (h == LightHeight && side * b == (SideRoomNear + SideRoomFar) / 2 && (a == start - 1 || a == end + 1))
            return VolcanoCell.Brazier;
        return Shell(site, a, b, h, y, a >= start && a <= end && side * b >= SideRoomNear && side * b <= SideRoomFar);
    }

    // A shell cell: cobbles under a room's floor, brick elsewhere, either fallen away to rock in clumps
    private static VolcanoCell Shell(VolcanoSite site, int a, int b, int h, int y, bool underFloor)
    {
        var floor = h == -1 && underFloor;
        var roll = SplitMix64.Unit(SplitMix64.Hash((a >> 1) + site.Deep.AxisX, (b >> 1) + site.Deep.AxisZ,
            (y >> 1) + BreakSalt), 0);
        if (roll >= WorldGenerationConfig.VolcanoMasonryBreakShare) return floor ? VolcanoCell.Paving : VolcanoCell.Brick;
        // A floor never glows: only walls and ceilings crack down to the magma
        return !floor && roll < WorldGenerationConfig.VolcanoMasonryBreakShare * WorldGenerationConfig.VolcanoMasonryMagmaShare
            ? VolcanoCell.Magma : VolcanoCell.Lining;
    }

    // An ember crystal set into a hall's ceiling: two rows along it, one every few blocks
    private static bool CeilingLight(int a, int b, int h, int height) =>
        h == height && Math.Abs(b) == LightB && a > HallStart + Lining && a % LightSpacing == 0;

    // A brazier set into a hall's side wall at head height, between the ceiling's embers
    private static bool WallLight(int a, int b, int h, int end) =>
        h == LightHeight && Math.Abs(b) == HalfWidth + 1 && a > HallStart + Lining && a <= end
        && a % LightSpacing == LightSpacing / 2;

    // A brazier set into the middle of a hall's floor, every other light spacing
    private static bool FloorLight(int a, int b, int h, int end) =>
        h == -1 && b == 0 && a > HallStart + Lining && a <= end && a % (2 * LightSpacing) == 0;

    // A balcony's railing on the void's lip, or air
    private static VolcanoCell Balcony(int h) => h == 0 ? VolcanoCell.Wall : VolcanoCell.Air;

    private static VolcanoCell GateHall(VolcanoSite site, int a, int b, int h, int y, out bool open)
    {
        open = false;
        if (h < -FloorDepth || h >= GateHallHeight + Lining) return VolcanoCell.None;
        open = true;
        if (InEndDoor(a, b, h, UpperEnd) || InSideDoor(a, b, h, ArmoryStart, ArmoryEnd, 1)) return VolcanoCell.Air;
        var armory = SideRoom(site, 0, a, b, h, y, ArmoryStart, ArmoryEnd, 1, out open);
        if (open) return armory;
        var hall = Box(a, b, h, HallStart, UpperEnd, -HalfWidth, HalfWidth, GateHallHeight);
        open = hall == Where.Inside;
        if (open) return GateHallInside(site, a, b, h);
        if (hall == Where.Outside) return armory;
        var under = a <= UpperEnd && Math.Abs(b) <= HalfWidth;
        if (h == -1 && under)
        {
            // An obsidian inlay under the waystone, a magma stud in each corner of the guard room
            if (Math.Abs(a - GateHallWaystoneA) <= 1 && Math.Abs(b - WaystoneB) <= 1) return VolcanoCell.Obsidian;
            if (Math.Abs(b) == HalfWidth - 1 && (a == RuinEnd + 3 || a == UpperEnd - 3)) return VolcanoCell.Magma;
        }
        if (WallLight(a, b, h, UpperEnd) || FloorLight(a, b, h, UpperEnd)) return VolcanoCell.Brazier;
        if (CeilingLight(a, b, h, GateHallHeight)) return VolcanoCell.Ember;
        return Shell(site, a, b, h, y, under);
    }

    private static VolcanoCell GateHallInside(VolcanoSite site, int a, int b, int h)
    {
        if (VolcanoShaft.OnLip(a, b)) return Balcony(h);
        if (a is >= RuinStart and <= RuinEnd)
        {
            if (Math.Abs(b) <= ArchHalfWidth && h < ArchHeight) return VolcanoCell.Air;
            // The left shoulder has fallen: the break steps down toward the side wall
            if (b > ArchHalfWidth && h > GateHallHeight + 1 - b) return VolcanoCell.Air;
            var frame = Math.Abs(b) == ArchHalfWidth + 1 ? h < ArchHeight : h == ArchHeight && Math.Abs(b) <= ArchHalfWidth;
            return frame ? VolcanoCell.Basalt : VolcanoCell.Brick;
        }
        // What fell lies as rubble either side of the wall, clear of the arch
        if (h == 0 && b > ArchHalfWidth && a >= RuinStart - 2 && a <= RuinEnd + 2
            && SplitMix64.Unit(SplitMix64.Hash(a + site.Deep.AxisX, b + site.Deep.AxisZ, RubbleSalt), 0) < 0.5)
            return VolcanoCell.Paving;
        if (a == GateHallWaystoneA && b == WaystoneB && h < 2) return h == 0 ? VolcanoCell.Waystone : VolcanoCell.WaystoneUpper;
        if (h == GateHallHeight - 1 && b == 0 && (a == GateHallWaystoneA - 3 || a == GateHallWaystoneA + 4))
            return VolcanoCell.Lantern;
        return VolcanoCell.Air;
    }

    private static VolcanoCell Foundry(VolcanoSite site, int a, int b, int h, int y, out bool open)
    {
        open = false;
        if (h < -FloorDepth || h >= FoundryHeight + Lining) return VolcanoCell.None;
        open = true;
        if (InEndDoor(a, b, h, UpperEnd) || InSideDoor(a, b, h, StoreStart, StoreEnd, -1)) return VolcanoCell.Air;
        var store = SideRoom(site, 1, a, b, h, y, StoreStart, StoreEnd, -1, out open);
        if (open) return store;
        var hall = Box(a, b, h, HallStart, UpperEnd, -HalfWidth, HalfWidth, FoundryHeight);
        open = hall == Where.Inside;
        if (open) return FoundryInside(a, b, h);
        if (hall == Where.Outside) return store;
        var under = a <= UpperEnd && Math.Abs(b) <= HalfWidth;
        if (h == -1 && under && (InGutter(a, b) || InPit(a, b, 1)))
        {
            open = true;
            return VolcanoCell.Lava;
        }
        if (WallLight(a, b, h, UpperEnd)) return VolcanoCell.Brazier;
        return Shell(site, a, b, h, y, under);
    }

    private static VolcanoCell FoundryInside(int a, int b, int h)
    {
        if (VolcanoShaft.OnLip(a, b)) return Balcony(h);
        var ring = InPit(a, b, 2) && !InPit(a, b, 1);
        // A hood hangs over each pit
        if (ring && h >= FoundryHeight - 4) return VolcanoCell.Basalt;
        if (h != 0) return VolcanoCell.Air;
        if (ring) return VolcanoCell.Basalt;
        // The curb before each gutter, closed at both ends and either side of the slag store's door
        var alongGutter = a >= GutterStart - 1 && a <= GutterEnd + 1;
        var curb = Math.Abs(b) == HalfWidth - 1 ? alongGutter && !InStoreLane(a, b, 0)
            : Math.Abs(b) == HalfWidth && alongGutter && !InGutter(a, b) && !InStoreLane(a, b, 0);
        return curb ? VolcanoCell.Basalt : VolcanoCell.Air;
    }

    // The lane the slag store's door opens on, widened by margin along the hall
    private static bool InStoreLane(int a, int b, int margin) =>
        b < 0 && a >= (StoreStart + StoreEnd) / 2 - 2 - margin && a <= (StoreStart + StoreEnd) / 2 + 2 + margin;

    private static bool InGutter(int a, int b) =>
        Math.Abs(b) == HalfWidth && a >= GutterStart && a <= GutterEnd && !InStoreLane(a, b, 1);

    // Whether a column lies within reach blocks of a casting pit's center, along and across the hall
    private static bool InPit(int a, int b, int reach) =>
        Math.Abs(b) <= reach && (Math.Abs(a - FirstPit) <= reach || Math.Abs(a - SecondPit) <= reach);

    private static VolcanoCell Vault(VolcanoSite site, int a, int b, int h, int y, out bool open)
    {
        open = false;
        if (h < -FloorDepth || h >= VaultHeight + Lining) return VolcanoCell.None;
        open = true;
        if (InEndDoor(a, b, h, VaultEnd)) return VolcanoCell.Air;
        var alcove = Box(a, Math.Abs(b), h, AlcoveStart, AlcoveEnd, HalfWidth + 1, HalfWidth + 3, AlcoveHeight);
        if (alcove == Where.Inside) return VolcanoRooms.IsChest(2, a, b, h) ? VolcanoCell.Chest : VolcanoCell.Air;
        var hall = Box(a, b, h, HallStart, VaultEnd, -HalfWidth, HalfWidth, VaultHeight);
        if (hall == Where.Inside) return VaultInside(a, b, h);
        open = false;
        if (alcove == Where.Shell) return VolcanoCell.Obsidian;
        if (hall == Where.Outside) return VolcanoCell.None;
        var under = a <= VaultEnd && Math.Abs(b) <= HalfWidth;
        // The obsidian aisle from the balcony to the dais
        if (h == -1 && under && b == 0 && a < VolcanoRooms.VaultDaisA - 2)
            return a % LightSpacing == 0 ? VolcanoCell.Brazier : VolcanoCell.Obsidian;
        if (WallLight(a, b, h, VaultEnd)) return VolcanoCell.Brazier;
        return Shell(site, a, b, h, y, under);
    }

    private static VolcanoCell VaultInside(int a, int b, int h)
    {
        if (VolcanoShaft.OnLip(a, b)) return Balcony(h);
        if (Math.Abs(b) == PillarB && a is >= PillarStart and <= PillarEnd && (a - PillarStart) % PillarSpacing == 0)
            return h == VaultHeight - 2 ? VolcanoCell.Ember : h == LightHeight ? VolcanoCell.Brazier : VolcanoCell.Basalt;
        // The dais: an obsidian block ringed by a slab step, the heart chest on top
        var along = Math.Abs(a - VolcanoRooms.VaultDaisA);
        if (h == 0 && along <= 2 && Math.Abs(b) <= 2)
            return along <= 1 && Math.Abs(b) <= 1 ? VolcanoCell.Obsidian : VolcanoCell.Slab;
        return VolcanoRooms.IsChest(2, a, b, h) ? VolcanoCell.Chest : VolcanoCell.Air;
    }

    // The antechamber, the door into it and the gate out of it: whole masonry, no breakage
    private static VolcanoCell GateLevel(int a, int b, int h, out bool open)
    {
        open = false;
        if (h < -FloorDepth || h >= AntechamberHeight + Lining || a < GateStart - Lining) return VolcanoCell.None;
        open = true;
        if (InEndDoor(a, b, h, VaultEnd)) return VolcanoCell.Air;
        var gate = Box(a, b, h, GateStart, GateEnd, -GateHalfWidth, GateHalfWidth, GateHeight);
        if (gate == Where.Inside) return VolcanoCell.Air;
        var room = Box(a, b, h, AntechamberStart, VaultEnd, -AntechamberHalfWidth, AntechamberHalfWidth, AntechamberHeight);
        if (room == Where.Inside)
        {
            if (a == AntechamberWaystoneA && b == WaystoneB && h < 2) return h == 0 ? VolcanoCell.Waystone : VolcanoCell.WaystoneUpper;
            return h == AntechamberHeight - 1 && a == AntechamberWaystoneA - 1 && Math.Abs(b) == 2
                ? VolcanoCell.Lantern : VolcanoCell.Air;
        }
        open = false;
        if (gate == Where.Shell && a <= GateEnd && h >= 0)
        {
            // The gate's frame: basalt jambs and lintel under a glowing keystone; the chamber's rock round it
            if (Math.Abs(b) == GateHalfWidth + 1 && h < GateHeight) return VolcanoCell.Basalt;
            if (h == GateHeight && Math.Abs(b) <= GateHalfWidth + 1) return b == 0 ? VolcanoCell.Magma : VolcanoCell.Basalt;
            return VolcanoCell.Lining;
        }
        if (room == Where.Outside) return gate == Where.Shell ? VolcanoCell.Paving : VolcanoCell.None;
        // A brazier in each side wall at head height, every few blocks
        if (h == LightHeight && Math.Abs(b) == AntechamberHalfWidth + 1 && a >= AntechamberStart && a <= VaultEnd
            && a % LightSpacing == LightSpacing / 2) return VolcanoCell.Brazier;
        if (h != -1 || a > VaultEnd || Math.Abs(b) > AntechamberHalfWidth) return VolcanoCell.Brick;
        return Math.Abs(a - AntechamberWaystoneA) <= 1 && Math.Abs(b - WaystoneB) <= 1 ? VolcanoCell.Obsidian : VolcanoCell.Paving;
    }
}
