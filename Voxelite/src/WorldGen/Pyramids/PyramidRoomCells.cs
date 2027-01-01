using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// What each kind of pyramid room holds, authored in the room's own frame (<see cref="PyramidRoom.ToRoom"/>: <c>a</c> along
/// the way through from the entered wall, <c>b</c> across, <c>h</c> rows over the floor, the floor at 0 and the ceiling at
/// <c>Height + 1</c>), GL-free and pure. Doorway lanes (three wide, through the middle of every wall with a door) are kept
/// clear by every kind. A room may reach past its shell: a pit under the floor, a sand store over the ceiling, alcoves in
/// the side walls. <see cref="CellAt"/> answers <see cref="StructureCell.None"/> where the room writes nothing, so the
/// pyramid's mass stands there.
/// </summary>
internal static class PyramidRoomCells
{
    /// <summary>How far under its floor a room may write (the pits).</summary>
    internal const int BelowReach = 8;
    /// <summary>How far over its ceiling (the sand store) and past its side walls (the alcoves) a room may write.</summary>
    internal const int AboveReach = 3;
    internal const int SideReach = 3;

    /// <summary>How deep a pit gallery's pit falls under the floor, and a crumbling floor's.</summary>
    internal const int PitDepth = 7;
    internal const int CrumblePitDepth = 3;

    /// <summary>The rows of pressure tiles across a dart hall, and the wall (-1 left, +1 right) each row's traps stand in.</summary>
    internal static readonly (int A, int Side)[] DartRows = [(2, -1), (4, 1), (8, -1), (10, 1)];

    /// <summary>The cell <paramref name="r"/> writes at local (u, y, v), or <see cref="StructureCell.None"/>.</summary>
    internal static int CellAt(PyramidSite s, PyramidRoom r, int u, int y, int v)
    {
        var (a, b) = r.ToRoom(u, v);
        var h = y - r.FloorY;
        var length = r.Length;
        var width = r.Width;
        var inside = a >= 0 && a < length && b >= 0 && b < width;
        var shell = a >= -1 && a <= length && b >= -1 && b <= width;
        if (inside && h > 0 && h <= r.Height) return Interior(s, r, a, b, h);
        if (inside && h == 0) return Floor(s, r, a, b);
        if (inside && h == r.Height + 1) return Ceiling(r, a, b);
        if (shell && h >= 0 && h <= r.Height + 1) return Wall(s, r, a, b, h);
        return Beyond(r, a, b, h);
    }

    // --- Floors, ceilings, walls ---

    private static int Floor(PyramidSite s, PyramidRoom r, int a, int b)
    {
        switch (r.Kind)
        {
            case PyramidRoomKind.PitGallery when InPit(r, a, b):
            case PyramidRoomKind.CrumbleFloor when IsCracked(r, a, b):
                return r.Kind == PyramidRoomKind.CrumbleFloor ? PyramidPalette.CrackedTiles : BlockType.Air;
            case PyramidRoomKind.DartHall when IsDartRow(a):
            case PyramidRoomKind.BoulderRun when IsBoulderPlate(r, a):
                return PyramidPalette.PressureTile;
            case PyramidRoomKind.SpikeHall when IsSpikeTile(r, a, b):
                return PyramidPalette.SpikeTrap;
        }
        return PyramidPalette.Tiles;
    }

    private static int Ceiling(PyramidRoom r, int a, int b) =>
        r.Kind == PyramidRoomKind.SandTrap && a >= 1 && a < r.Length - 1 && b >= 1 && b < r.Width - 1
            ? PyramidPalette.SandHatch
            : PyramidPalette.Bricks;

    private static int Wall(PyramidSite s, PyramidRoom r, int a, int b, int h)
    {
        var length = r.Length;
        var width = r.Width;
        // The corners of the shell
        if ((a == -1 || a == length) && (b == -1 || b == width)) return PyramidPalette.Bricks;
        var side = b == -1 ? -1 : b == width ? 1 : 0;

        if (r.Kind == PyramidRoomKind.DartHall && side != 0 && h == 2)
        {
            foreach (var (row, wall) in DartRows)
                if (row == a && wall == side) return PyramidPalette.DartTrap;
        }
        if (r.Kind == PyramidRoomKind.BoulderRun && side != 0 && IsAlcove(r, a) && h >= 1 && h <= 3) return BlockType.Air;

        if (PyramidMural.CellAt(s, r, a, b, h) is var mural && mural != StructureCell.None) return mural;

        // Braziers set into the long walls, clear of the doorways' lanes
        if (h == 3 && side != 0 && length >= 9 && (a == 1 || a == length - 2))
            return StructureCell.Pack(PyramidPalette.Brazier, 0);
        if (h == 3 && side == 0 && width >= 9 && (b == 1 || b == width - 2) && r.Kind != PyramidRoomKind.BurialChamber)
            return StructureCell.Pack(PyramidPalette.Brazier, 0);
        // A frieze of carved bricks along the top row, and round the burial chamber at eye height too
        if (h == r.Height) return PyramidPalette.Carved;
        if (r.Kind == PyramidRoomKind.BurialChamber && h == 2) return PyramidPalette.Carved;
        return PyramidPalette.Bricks;
    }

    // Past the shell: the pit gallery's and the crumbling floor's pits, the sand store, the boulder's alcoves
    private static int Beyond(PyramidRoom r, int a, int b, int h)
    {
        switch (r.Kind)
        {
            case PyramidRoomKind.PitGallery when h < 0 && h >= -PitDepth - 1:
            {
                if (!InPitShell(r, a, b)) return StructureCell.None;
                if (!InPit(r, a, b)) return PyramidPalette.Bricks;
                if (h == -PitDepth - 1) return PyramidPalette.Sand;
                // A stair of blocks up the pit's near wall, the way back out
                var climb = PitClimbHeight(r, a, b);
                if (climb >= 0 && h + PitDepth <= climb) return PyramidPalette.Bricks;
                if (h == -PitDepth && a == r.Length / 2 && b == r.Width / 2 - 2)
                    return StructureCell.Pack(PyramidPalette.Chest, ChestState(PyramidPalette.TombTier, 0));
                if (h == -PitDepth && (a + b * 3) % 7 == 0) return StructureCell.Pack(PyramidPalette.Skull, 0);
                return BlockType.Air;
            }
            case PyramidRoomKind.CrumbleFloor when h < 0 && h >= -CrumblePitDepth - 1:
            {
                if (a < 0 || a >= r.Length || b < 0 || b >= r.Width) return StructureCell.None;
                if (!IsCracked(r, a, b)) return PyramidPalette.Bricks;
                if (h == -CrumblePitDepth - 1) return PyramidPalette.Tiles;
                if (h == -CrumblePitDepth) return PyramidPalette.Spikes;
                return BlockType.Air;
            }
            case PyramidRoomKind.SandTrap when h > r.Height + 1 && h <= r.Height + AboveReach:
                return a >= 1 && a < r.Length - 1 && b >= 1 && b < r.Width - 1 && h < PyramidConfig.LevelSpacing
                    ? PyramidPalette.Sand
                    : StructureCell.None;
            case PyramidRoomKind.BoulderRun when h >= 1 && h <= 3 && IsAlcove(r, a) && (b == -2 || b == r.Width + 1):
                return BlockType.Air;
        }
        return StructureCell.None;
    }

    // --- Interiors ---

    private static int Interior(PyramidSite s, PyramidRoom r, int a, int b, int h)
    {
        var length = r.Length;
        var width = r.Width;
        switch (r.Kind)
        {
            case PyramidRoomKind.Entry:
            {
                // The pyramid's one waystone on its dais in the middle, the colonnades along the way in either side
                var (u, v) = r.FromRoom(a, b);
                var stone = PyramidWaystone.CellAt(s, r, u, h, v);
                if (stone != StructureCell.None) return stone;
                return PyramidWaystone.IsColonnade(r, u, v) ? PyramidPalette.Pillar : HallDressing(r, a, b, h);
            }

            case PyramidRoomKind.PillarHall:
                return IsHallPillar(r, a, b) ? PyramidPalette.Pillar : HallDressing(r, a, b, h);

            case PyramidRoomKind.StairHall:
            case PyramidRoomKind.Antechamber:
                return Corners(r, a, b, h, PyramidPalette.Urn);

            case PyramidRoomKind.Tomb:
            case PyramidRoomKind.SandTrap:
            case PyramidRoomKind.FalseBurial:
                return TombInterior(s, r, a, b, h);

            case PyramidRoomKind.CollapsedPassage:
            {
                var bank = SandBank(r, a, b);
                if (h <= bank) return (a * 7 + b * 3 + h) % 9 == 0 ? PyramidPalette.Rubble : PyramidPalette.Sand;
                return BlockType.Air;
            }

            case PyramidRoomKind.PitGallery:
                return InPit(r, a, b) ? BlockType.Air : Corners(r, a, b, h, PyramidPalette.Pot);

            case PyramidRoomKind.TreasureNiche:
                if (h == 1 && a == length - 1 && b == width / 2)
                    return StructureCell.Pack(PyramidPalette.Chest, ChestState(PyramidPalette.RewardTier, FacingInto(s, r, -1, 0)));
                if (h == 1 && a == length - 1 && b != width / 2) return Hoard(s, r, Math.Abs(b - width / 2));
                return Corners(r, a, b, h, PyramidPalette.Pot);

            case PyramidRoomKind.BoulderRun:
                return InBoulder(r, a, b, h) ? PyramidPalette.Rubble : BlockType.Air;

            case PyramidRoomKind.BurialChamber:
                return ChamberInterior(s, r, a, b, h);

            case PyramidRoomKind.Treasury:
                if (h == 1 && a == length - 1 && b == width / 2)
                    return StructureCell.Pack(PyramidPalette.Chest, ChestState(PyramidPalette.TreasuryTier, FacingInto(s, r, -1, 0)));
                // Gold by the chest, the pair by the door of whatever else the pharaoh was paid in
                if (h <= 2 && (a == 0 || a == length - 1) && (b == 0 || b == width - 1))
                    return a == 0 ? Hoard(s, r, 0) : PyramidPalette.Gold;
                return Corners(r, a, b, h, PyramidPalette.Urn);
        }
        return BlockType.Air;
    }

    // A block of the room's hoard: one metal to a pair, so the two sides of the chest match
    private static int Hoard(PyramidSite s, PyramidRoom r, int pair) =>
        PyramidPalette.HoardMetal(SplitMix64.Mix(s.Hash + (ulong)(r.Index * 8 + pair) + 0x4F52));

    // A pillared hall's corners: cobwebs up under the ceiling, an urn on the floor
    private static int HallDressing(PyramidRoom r, int a, int b, int h) =>
        h == r.Height && (a == 0 || a == r.Length - 1) && (b == 0 || b == r.Width - 1)
            ? PyramidPalette.Cobweb
            : Corners(r, a, b, h, PyramidPalette.Urn);

    // An urn (or pot) in each corner on the floor, where no doorway lane runs
    private static int Corners(PyramidRoom r, int a, int b, int h, ushort block) =>
        h == 1 && (a == 0 || a == r.Length - 1) && (b == 0 || b == r.Width - 1) ? block : BlockType.Air;

    private static bool IsHallPillar(PyramidRoom r, int a, int b)
    {
        if (r.Length < 9 || r.Width < 9) return false;
        bool On(int x, int size) => x == 1 || x == 3 || x == size - 2 || x == size - 4;
        return On(a, r.Length) && On(b, r.Width) && !InLane(r, a, b);
    }

    // The tombs, the sand room and the false burial chamber: sarcophagi along the side walls (a mummy lies in each), a
    // chest, and in the false chamber an empty sarcophagus on a dais
    private static int TombInterior(PyramidSite s, PyramidRoom r, int a, int b, int h)
    {
        if (SarcophagusAt(s, r, a, b, h) is var sarcophagus && sarcophagus >= 0) return sarcophagus;
        var length = r.Length;
        var width = r.Width;
        if (r.Kind == PyramidRoomKind.FalseBurial)
        {
            var mb = width / 2;
            if (h == 1 && a >= 3 && a <= length - 4 && Math.Abs(b - mb) <= 2) return PyramidPalette.Tiles;
            var (da, db, dh) = DaisSarcophagus(r);
            if (h == dh && (a == da || a == da + 1) && b == db) return Coffin(s, r, a == da);
        }
        if (r.Kind != PyramidRoomKind.SandTrap && h == 1 && a == length - 1 && b == ChestColumn(r))
        {
            var tier = r.Kind == PyramidRoomKind.FalseBurial ? PyramidPalette.RewardTier : PyramidPalette.TombTier;
            return StructureCell.Pack(PyramidPalette.Chest, ChestState(tier, FacingInto(s, r, -1, 0)));
        }
        if (r.Kind == PyramidRoomKind.FalseBurial && (a == 0 || a == length - 1) && (b == 0 || b == width - 1))
            return PyramidPalette.Pillar;
        if (h == 1 && (a + 2 * b) % 11 == 5 && !InLane(r, a, b) && !IsSarcophagusStand(r, a, b))
            return StructureCell.Pack(PyramidPalette.Skull, 0);
        return BlockType.Air;
    }

    // The chest stands against the far wall: in its middle, or by the corner when a doorway opens there
    private static int ChestColumn(PyramidRoom r) => r.HasFarDoor ? 0 : r.Width / 2;

    /// <summary>The sarcophagi of a tomb-like room: each lies along a, two cells long, head first, against a side wall
    /// (head a, side: -1 the left wall b = 0, +1 the right wall).</summary>
    internal static (int HeadA, int Side)[] SarcophagusPairs(PyramidRoom r) => r.Kind switch
    {
        PyramidRoomKind.Tomb => [(1, -1), (r.Length - 4, 1), (r.Length - 4, -1)],
        PyramidRoomKind.SandTrap => [(1, -1), (r.Length - 3, 1)],
        PyramidRoomKind.FalseBurial => [(1, -1), (1, 1), (r.Length - 3, -1), (r.Length - 3, 1)],
        PyramidRoomKind.BurialChamber => [(5, -1), (5, 1), (13, -1), (13, 1)],
        _ => [],
    };

    /// <summary>The head cell of the empty sarcophagus on a false burial chamber's dais; its foot lies one further along a.</summary>
    internal static (int A, int B, int H) DaisSarcophagus(PyramidRoom r) => (r.Length / 2, r.Width / 2, 2);

    /// <summary>The cell (a, b) a pair's mummy stands up on: past the pair's end toward the room's middle (two past the head
    /// of a pair in the room's near half, one short of the head in its far half).</summary>
    internal static int SarcophagusStandA(PyramidRoom r, int head) => head < r.Length / 2 ? head + 2 : head - 1;

    // Whether a pair's mummy stands up on (a, b): nothing is strewn there
    private static bool IsSarcophagusStand(PyramidRoom r, int a, int b)
    {
        foreach (var (head, side) in SarcophagusPairs(r))
            if (b == (side < 0 ? 0 : r.Width - 1) && a == SarcophagusStandA(r, head)) return true;
        return false;
    }

    // A half of a pair's sarcophagus, which stands whole or not at all (a doorway lane takes both cells)
    private static int SarcophagusAt(PyramidSite s, PyramidRoom r, int a, int b, int h)
    {
        if (h != 1) return StructureCell.None;
        foreach (var (head, side) in SarcophagusPairs(r))
        {
            var column = side < 0 ? 0 : r.Width - 1;
            if (b != column || (a != head && a != head + 1)) continue;
            if (InLane(r, head, b) || InLane(r, head + 1, b)) continue;
            return Coffin(s, r, a == head);
        }
        return StructureCell.None;
    }

    // One sarcophagus two cells long: its head half looks out along -a and its foot half lies behind it, along +a, with
    // the head's facing (TallBlock, sideHalfBehind)
    private static int Coffin(PyramidSite s, PyramidRoom r, bool head) =>
        StructureCell.Pack(head ? PyramidPalette.Sarcophagus : PyramidPalette.SarcophagusFoot, FacingInto(s, r, -1, 0));

    // How far across from the doorway's middle the burial chamber's two door braziers stand
    private const int DoorBrazierSide = 4;

    private static int ChamberInterior(PyramidSite s, PyramidRoom r, int a, int b, int h)
    {
        var length = r.Length;
        var width = r.Width;
        var mb = width / 2;
        if (SarcophagusAt(s, r, a, b, h) is var sarcophagus && sarcophagus >= 0) return sarcophagus;
        // Two rows of pillars down the hall
        if (Math.Abs(b - mb) == 6 && (a == 3 || a == 7 || a == 11 || a == 15)) return PyramidPalette.Pillar;
        // A brazier to either side of the doorway, so its slab is seen from inside
        if (a == 1 && Math.Abs(b - mb) == DoorBrazierSide && h == 1) return StructureCell.Pack(PyramidPalette.Brazier, 0);
        // The dais at the far end, the throne on it against the far wall, braziers on its corners
        var onDais = a >= length - 6 && Math.Abs(b - mb) <= 4;
        if (onDais && h == 1) return PyramidPalette.Tiles;
        if (onDais && h == 2 && a == length - 6 && Math.Abs(b - mb) == 4) return StructureCell.Pack(PyramidPalette.Brazier, 0);
        // The throne: a carved back and two arms; the pharaoh's own body is its seat (ThroneSeat stays air), and the arms
        // stand a cell clear of it so the body, wider than one cell, rises free of them
        if (a == length - 1 && b == mb && h >= 2 && h <= 5) return h == 5 ? PyramidPalette.Carved : PyramidPalette.Pillar;
        if (a == length - 2 && Math.Abs(b - mb) == 2 && h == 2) return PyramidPalette.Pillar;
        return BlockType.Air;
    }

    /// <summary>The throne's seat cell in the room's frame: where the pharaoh sits.</summary>
    internal static (int A, int B, int H) ThroneSeat(PyramidRoom chamber) => (chamber.Length - 2, chamber.Width / 2, 2);

    // --- The traps' shapes ---

    private static bool IsDartRow(int a)
    {
        foreach (var (row, _) in DartRows)
            if (row == a) return true;
        return false;
    }

    /// <summary>Whether (a, b) is a spike tile: two bands across the hall, each with a one-wide gap of plain tiles at
    /// alternate sides, so the safe way zigzags.</summary>
    internal static bool IsSpikeTile(PyramidRoom r, int a, int b)
    {
        var length = r.Length;
        var width = r.Width;
        var first = a == 2 || a == 3;
        var second = a == length - 4 || a == length - 3;
        if (!first && !second) return false;
        var gap = first ? 0 : width - 1;
        return b != gap;
    }

    /// <summary>Whether (a, b) is a cracked tile over a crumbling floor's spike pit: all but a ledge along the left wall
    /// and the landings at both ends.</summary>
    internal static bool IsCracked(PyramidRoom r, int a, int b) => a >= 1 && a < r.Length - 1 && b >= 1;

    /// <summary>Whether (a, b) lies over the pit gallery's pit: all but a two-wide ledge round the walls and a one-wide
    /// bridge down the middle.</summary>
    internal static bool InPit(PyramidRoom r, int a, int b) =>
        a >= 2 && a < r.Length - 2 && b >= 2 && b < r.Width - 2 && b != r.Width / 2;

    private static bool InPitShell(PyramidRoom r, int a, int b) => a >= 1 && a < r.Length - 1 && b >= 1 && b < r.Width - 1;

    // The climb out of the pit: steps up its near wall at b = 2, a block a row
    private static int PitClimbHeight(PyramidRoom r, int a, int b) =>
        b == 2 && a >= 2 && a < 2 + PitDepth ? a - 2 : -1;

    /// <summary>A collapsed passage's sand bank height over (a, b): a mound across the middle, near the ceiling at its crest.</summary>
    internal static int SandBank(PyramidRoom r, int a, int b)
    {
        var mid = r.Length / 2;
        var crest = r.Height - 1;
        var bank = crest - Math.Abs(a - mid) / 2;
        return Math.Max(0, bank - ((a + b) & 1));
    }

    /// <summary>The boulder lane's alcoves: two cells deep into both side walls at these rows.</summary>
    internal static bool IsAlcove(PyramidRoom r, int a) => a == 3 || a == 4 || a == 7 || a == 8;

    /// <summary>The boulder lane's plates: the two rows between the alcoves.</summary>
    internal static bool IsBoulderPlate(PyramidRoom r, int a) => a == 5 || a == 6;

    /// <summary>The boulder's rest: a round mass three wide, centered two rows in from the far wall, blocking it.</summary>
    internal static (int A, int B, int H) BoulderCenter(PyramidRoom r) => (r.Length - 2, r.Width / 2, 2);

    /// <summary>Whether (a, b, h) is a cell of a boulder centered at (ca, cb, ch).</summary>
    internal static bool BoulderCell(int a, int b, int h, int ca, int cb, int ch) =>
        Math.Abs(a - ca) + Math.Abs(b - cb) + Math.Abs(h - ch) <= 2 && Math.Abs(a - ca) <= 1 && Math.Abs(b - cb) <= 1
        && Math.Abs(h - ch) <= 1;

    private static bool InBoulder(PyramidRoom r, int a, int b, int h)
    {
        var (ca, cb, ch) = BoulderCenter(r);
        return BoulderCell(a, b, h, ca, cb, ch);
    }

    // --- Shared ---

    /// <summary>Whether (a, b) lies in a doorway lane: three wide from a wall with a door to the room's middle.</summary>
    internal static bool InLane(PyramidRoom r, int a, int b)
    {
        var ma = r.Length / 2;
        var mb = r.Width / 2;
        if ((r.HasNearDoor || r.HasFarDoor) && Math.Abs(b - mb) <= 1) return true;
        var (left, right) = r.SideDoors;
        return (left || right) && Math.Abs(a - ma) <= 1;
    }

    /// <summary>The state of a pyramid chest of <paramref name="tier"/> facing <paramref name="facing"/>.</summary>
    internal static byte ChestState(int tier, byte facing) => (byte)(facing | ChestProfile.TierState(tier));

    /// <summary>The engine facing of a front looking along the room's (da, db).</summary>
    internal static byte FacingInto(PyramidSite s, PyramidRoom r, int da, int db)
    {
        var (u0, v0) = r.FromRoom(0, 0);
        var (u1, v1) = r.FromRoom(da, db);
        var (dx, dz) = s.DirectionToWorld(u1 - u0, v1 - v0);
        return PyramidPalette.FacingOf(dx, dz);
    }
}
