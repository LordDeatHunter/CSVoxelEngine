using System;
using System.Collections.Generic;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// The volcano chamber's boss arena, pure geometry of a site and a cell. The chamber's floor is a round lava lake
/// (<see cref="PoolRadius"/>) that only the chamber's own rock meets: a low shore at the lava's level all round it and,
/// over the shore, a gallery out to the wall. Everything else a body stands on is a deck one block thick hanging
/// <see cref="WorldGenerationConfig.VolcanoArenaDeckRise"/> blocks over the lava on chains from the chamber's roof, with
/// clear air under it: a core ring round the well in its middle (open lava: where the boss sleeps and rises and where
/// its summoning item is thrown, <see cref="InOpening"/>), an outer ring round the core, and four walks on the
/// cardinals from the core out to the gallery (the first to the gate in the wall, <see cref="VolcanoHalls"/>, the one
/// opposite to the locked chest), each a span with a wing along either side. The core and the spans never break
/// (brick); the outer ring's eighths and the wings are the breakable pieces (<see cref="PieceAt"/>: cobbled basalt),
/// and nothing that matters stands on one. Beside every bay the boss rises in, a few ribs (<see cref="VolcanoRib"/>) stick
/// out from those pieces over the lake: single half slabs with open lava between them, never a rim. The spans' chains run on
/// down through a hatch in the deck to just over the
/// lava, and the core (which lies under the shaft's open void, so no roof is over it) carries eight gallows whose chain
/// drops through a hatch the same way: a body in the lake climbs back up. The shore has a stair up to the gallery
/// either side of every span. Light comes from above and from the rims, since the deck shades its own top from the
/// lava: every chain carries a brazier a little over the deck, the gallows' arms and the pylons are braziers, and
/// braziers are set into the spans and the core. Every round edge is a <see cref="PixelCircle"/> round the axis' cell. Offsets are
/// measured from the middle of that cell, bearings from the site's entrance side (<see cref="VolcanoLayout.Forward"/>).
/// </summary>
internal static class VolcanoArena
{
    private const int Surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;

    /// <summary>The height of the lava's top: where a body stands on the shore.</summary>
    internal const int LavaTop = Surface + 1;

    /// <summary>The height a body stands at on the deck and the gallery: the gate's.</summary>
    internal const int DeckLevel = LavaTop + WorldGenerationConfig.VolcanoArenaDeckRise;

    /// <summary>The lake's radius: lava from the axis out to the shore (a <see cref="PixelCircle"/> radius, as every
    /// radius here: the edge lies half a block past it).</summary>
    internal const int PoolRadius = WorldGenerationConfig.VolcanoArenaPoolRadius;

    /// <summary>How many breakable pieces the deck has: the outer ring's eighths first, then the wings.</summary>
    internal const int BreakablePieces = RingPieces + WingPieces;

    /// <summary>How many of the breakable pieces are eighths of the outer ring; the wings, two to a walk, follow.</summary>
    internal const int RingPieces = 8;

    private const int Deck = DeckLevel - 1;
    /// <summary>How many bays of the lake the boss may rise in (<see cref="Bay"/>).</summary>
    internal const int Bays = 8;

    private const int WingPieces = 8;
    private const int Well = WorldGenerationConfig.VolcanoArenaWellRadius;
    private const int Core = WorldGenerationConfig.VolcanoArenaCoreRadius;
    private const int Rim = WorldGenerationConfig.VolcanoArenaDeckRadius;
    private const int Shore = WorldGenerationConfig.VolcanoArenaRadius;
    private const int SpanHalf = WorldGenerationConfig.VolcanoArenaSpanHalfWidth;
    private const int WalkHalf = SpanHalf + WorldGenerationConfig.VolcanoArenaWingWidth;
    // The stairs off the shore: this far either side of a span's line, their first half step this far out
    private const int RampNear = WalkHalf + 3, RampFar = RampNear + 2, RampFoot = PoolRadius + 2;
    private const int RampSteps = 2 * WorldGenerationConfig.VolcanoArenaDeckRise;
    private const int ChestAlong = -(Shore + 6);
    // The gallery's pylons: basalt with an ember on top, on the diagonals and beside the spans
    private const int PylonHeight = 3;
    // How far over the deck a chain carries its brazier: clear of a body, near enough to light the deck's top
    private const int BrazierRise = 3;
    // A gallows on the core: a post this tall whose top block reaches over the hatch beside it
    private const int GallowsHeight = 3;

    // The plan of every column within Extent of the axis, in the entrance's frame; past it all is gallery
    private const int Extent = WorldGenerationConfig.VolcanoChamberRadius, Side = 2 * Extent + 1;

    // What stands in or hangs through a column: a chain from the roof down through a hatch to the lava, one that ends on
    // the deck, a gallows' post and the hatch its arm's chain drops through, a pylon, an ember set into the floor, the
    // chest and its inlay
    private enum Fitting : byte { None, Hatch, Hanger, Post, Drop, Pylon, Lamp, Dais, Chest }

    private readonly record struct Column(VolcanoArenaZone Zone, sbyte Piece, byte Surface2, Fitting Fitting);

    // Where the chains from the roof run through a span, as blocks out along the entrance's walk, repeated on all four:
    // the first just clear of the shaft's void overhead
    private static readonly int[] Hatches = [WorldGenerationConfig.VolcanoShaftVoidRadius + 1, 18, 27];

    // The chains that hang just off the deck's breakable pieces, over the lake, down to the lava: a way up while the piece
    // stands, and a brazier over its edge. To a quarter two off the outer ring's rim, either side of the diagonal, and one
    // off each wing's far part: round the bays, but not between a boss risen in one and the deck its arms swing over
    private static readonly (int Along, int Across)[] LakeChains = [(12, 10), (10, 12), (25, WalkHalf + 1), (25, -WalkHalf - 1)];

    // The ribs of one walk's two sides, repeated on all four: one off a wing sticks out from it a line's blocks out along
    // the walk, one off the outer ring runs outward beside the walk, a line's blocks off it. The two sides differ, so they
    // look broken off rather than built. A ring rib's line is one where the round edge runs straight, and each leaves
    // open lava either side of it and round the body in the bay
    private static readonly (bool OffRing, int Line, int Side, int Length)[] RibLines =
    [
        (false, 17, 1, 1), (false, 21, 1, 2), (true, 8, 1, 2),
        (false, 19, -1, 1), (false, 22, -1, 2), (true, 6, -1, 1)
    ];

    private static readonly (int Along, int Across)[] Pylons = [(Shore + 2, RampNear - 2), (Shore + 2, 2 - RampNear), (27, 27)];

    // The embers set into the floor, which light the deck's top (the lava lights only its underside): between the
    // hatches of a span, on the core, and in two rings round the gallery
    private static readonly (int Along, int Across)[] Lamps =
    [
        (10, 0), (6, 6), (16, 0), (23, 0), (31, 0),
        (39, 0), (36, 14), (14, 36), (33, 20), (20, 33), (44, 0), (41, 16), (16, 41), (31, 31)
    ];

    // Built last: they read the tables above
    private static readonly VolcanoRib[] RibList = BuildRibs();
    private static readonly Column[] Plan = BuildPlan();

    /// <summary>The deck's ribs, in the entrance's frame.</summary>
    internal static IReadOnlyList<VolcanoRib> Ribs => RibList;

    private static VolcanoRib[] BuildRibs()
    {
        var ribs = new List<VolcanoRib>();
        for (var quarter = 0; quarter < 4; quarter++)
        foreach (var (offRing, line, side, length) in RibLines)
        {
            var (a, b) = offRing
                ? Turn(PixelCircle.HalfWidth(Rim, line) + 1, side * line, quarter)
                : Turn(line, side * (WalkHalf + 1), quarter);
            var (outA, outB) = offRing ? Turn(1, 0, quarter) : Turn(0, side, quarter);
            ZoneOf(a - outA, b - outB, out var piece);
            ribs.Add(new VolcanoRib(piece, a, b, outA, outB, length));
        }
        return ribs.ToArray();
    }

    private static Column[] BuildPlan()
    {
        var plan = new Column[Side * Side];
        for (var a = -Extent; a <= Extent; a++)
        for (var b = -Extent; b <= Extent; b++)
        {
            var zone = ZoneOf(a, b, out var piece);
            plan[Index(a, b)] = new Column(zone, (sbyte)piece, (byte)Surface2Of(zone, a, b), Fitting.None);
        }
        foreach (var rib in RibList)
            for (var i = 0; i < rib.Length; i++)
            {
                var (a, b) = rib.Cell(i);
                plan[Index(a, b)] = new Column(VolcanoArenaZone.Rib, (sbyte)rib.Piece,
                    (byte)Surface2Of(VolcanoArenaZone.Rib, a, b), Fitting.None);
            }
        for (var quarter = 0; quarter < 4; quarter++)
        {
            foreach (var along in Hatches) Fit(plan, quarter, along, 0, Fitting.Hatch);
            foreach (var (along, across) in LakeChains) Fit(plan, quarter, along, across, Fitting.Hatch);
            foreach (var (along, across) in Pylons) Fit(plan, quarter, along, across, Fitting.Pylon);
            foreach (var (along, across) in Lamps) Fit(plan, quarter, along, across, Fitting.Lamp);
            // The outer ring hangs on a chain on each diagonal; the core's gallows stand between the walks, one at
            // the well's rim and one at the core's outer edge
            Fit(plan, quarter, 10, 10, Fitting.Hanger);
            Fit(plan, quarter, Well + 1, Well, Fitting.Post);
            Fit(plan, quarter, Well, Well, Fitting.Drop);
            Fit(plan, quarter, 8, 7, Fitting.Post);
            Fit(plan, quarter, 8, 8, Fitting.Drop);
        }
        for (var a = -1; a <= 1; a++)
        for (var b = -1; b <= 1; b++)
            Fit(plan, 0, ChestAlong + a, b, a == 0 && b == 0 ? Fitting.Chest : Fitting.Dais);
        return plan;
    }

    private static bool IsDeck(VolcanoArenaZone zone) => zone is VolcanoArenaZone.Core or VolcanoArenaZone.Span
        or VolcanoArenaZone.Ring or VolcanoArenaZone.Wing;

    private static int Index(int a, int b) => (a + Extent) * Side + b + Extent;

    private static void Fit(Column[] plan, int quarter, int along, int across, Fitting fitting)
    {
        var (a, b) = Turn(along, across, quarter);
        plan[Index(a, b)] = plan[Index(a, b)] with { Fitting = fitting };
    }

    // A point of the entrance's walk turned onto the walk a number of quarter turns round from it
    private static (int A, int B) Turn(int along, int across, int quarter) => (quarter & 3) switch
    {
        0 => (along, across),
        1 => (-across, along),
        2 => (-along, -across),
        _ => (across, -along)
    };

    private static Column ColumnAt(long a, long b) => Math.Abs(a) > Extent || Math.Abs(b) > Extent
        ? new Column(VolcanoArenaZone.Gallery, -1, 2 * DeckLevel, Fitting.None)
        : Plan[Index((int)a, (int)b)];

    // What a column of the entrance's frame is, and which breakable piece (-1 for none)
    private static VolcanoArenaZone ZoneOf(int a, int b, out int piece)
    {
        piece = -1;
        // The walk the column lies nearest: how far out along its line and how far off it
        var quarter = Math.Abs(a) >= Math.Abs(b) ? (a >= 0 ? 0 : 2) : b >= 0 ? 1 : 3;
        var (along, across) = Turn(a, b, 4 - quarter);
        if (!PixelCircle.Contains(Shore, a, b))
            return OnRamp(along, across) ? VolcanoArenaZone.Ramp : VolcanoArenaZone.Gallery;
        if (PixelCircle.Contains(Well, a, b)) return VolcanoArenaZone.Lava;
        if (PixelCircle.Contains(Core, a, b)) return VolcanoArenaZone.Core;
        if (Math.Abs(across) <= SpanHalf) return VolcanoArenaZone.Span;
        if (PixelCircle.Contains(Rim, a, b))
        {
            var turn = Math.Atan2(b, a) * (4 / Math.PI);
            piece = (int)Math.Floor(turn < 0 ? turn + RingPieces : turn) % RingPieces;
            return VolcanoArenaZone.Ring;
        }
        if (Math.Abs(across) <= WalkHalf)
        {
            piece = RingPieces + 2 * quarter + (across > 0 ? 1 : 0);
            return VolcanoArenaZone.Wing;
        }
        if (PixelCircle.Contains(PoolRadius, a, b)) return VolcanoArenaZone.Lava;
        return OnRamp(along, across) ? VolcanoArenaZone.Ramp : VolcanoArenaZone.Shore;
    }

    private static bool OnRamp(int along, int across) =>
        Math.Abs(across) >= RampNear && Math.Abs(across) <= RampFar && along >= RampFoot && along < RampFoot + RampSteps;

    // The height a body stands at on a column, in half blocks: the lava's top over the lake
    private static int Surface2Of(VolcanoArenaZone zone, int a, int b) => zone switch
    {
        VolcanoArenaZone.Lava or VolcanoArenaZone.Shore => 2 * LavaTop,
        VolcanoArenaZone.Rib => 2 * DeckLevel - 1,
        VolcanoArenaZone.Ramp => 2 * LavaTop + Math.Max(Math.Abs(a), Math.Abs(b)) - RampFoot + 1,
        _ => 2 * DeckLevel
    };

    private static (int A, int B) CellToLocal(VolcanoSite site, long dx, long dz)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        return ((int)Math.Clamp(dx * fx + dz * fz, -Extent - 1, Extent + 1),
            (int)Math.Clamp(dz * fx - dx * fz, -Extent - 1, Extent + 1));
    }

    private static (int X, int Z) LocalToCell(VolcanoSite site, int a, int b)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        return (site.Deep.AxisX + a * fx - b * fz, site.Deep.AxisZ + a * fz + b * fx);
    }

    private static Column ColumnOver(VolcanoSite site, double dx, double dz)
    {
        var (a, b) = CellToLocal(site, (long)Math.Round(dx), (long)Math.Round(dz));
        return ColumnAt(a, b);
    }

    /// <summary>A cell inside the chamber: the lake, the shore and the gallery's rock, the hanging deck and the air
    /// under and over it, the chains and the chest.</summary>
    internal static VolcanoCell ChamberCell(VolcanoSite site, long dx, int y, long dz)
    {
        var (a, b) = CellToLocal(site, dx, dz);
        var column = ColumnAt(a, b);
        switch (column.Fitting)
        {
            case Fitting.Hatch or Fitting.Hanger when y == DeckLevel + BrazierRise:
            case Fitting.Pylon when y == DeckLevel + PylonHeight:
            case Fitting.Drop when y == DeckLevel + GallowsHeight - 1:
                return VolcanoCell.Brazier;
            case Fitting.Hatch when y >= LavaTop:
            case Fitting.Hanger when y >= DeckLevel:
            case Fitting.Drop when y >= LavaTop && y < DeckLevel + GallowsHeight - 1:
                return VolcanoCell.Chain;
            case Fitting.Post when y >= DeckLevel && y < DeckLevel + GallowsHeight:
                return VolcanoCell.Basalt;
            case Fitting.Pylon when y >= DeckLevel && y < DeckLevel + PylonHeight:
                return VolcanoCell.Basalt;
            case Fitting.Lamp when y == Deck:
                // Braziers in the deck, embers in the gallery's rock
                return IsDeck(column.Zone) ? VolcanoCell.Brazier : VolcanoCell.Ember;
            case Fitting.Dais when y == Deck:
            case Fitting.Chest when y == Deck:
                return VolcanoCell.Obsidian;
            case Fitting.Chest when y == DeckLevel:
                return VolcanoCell.Chest;
        }
        switch (column.Zone)
        {
            case VolcanoArenaZone.Core or VolcanoArenaZone.Span:
                if (y == Deck) return VolcanoCell.Brick;
                break;
            case VolcanoArenaZone.Ring or VolcanoArenaZone.Wing:
                if (y == Deck) return VolcanoCell.Cracked;
                break;
            case VolcanoArenaZone.Rib:
                if (y == Deck) return VolcanoCell.Slab;
                break;
            case VolcanoArenaZone.Gallery:
                return y < Deck ? VolcanoCell.Lining : y == Deck ? VolcanoCell.Paving : VolcanoCell.Air;
            case VolcanoArenaZone.Ramp:
                var feet = (column.Surface2 + 1) >> 1;
                if ((column.Surface2 & 1) != 0 && y == feet - 1) return VolcanoCell.Slab;
                return y < feet ? VolcanoCell.Lining : VolcanoCell.Air;
        }
        // Under and over a deck, and the lake and the shore themselves: lava, or the shore's rock, up to the lava's top
        if (y > Surface) return VolcanoCell.Air;
        return PixelCircle.Contains(PoolRadius, a, b) ? VolcanoCell.Lava : VolcanoCell.Lining;
    }

    /// <summary>What the column over an axis-relative point is.</summary>
    internal static VolcanoArenaZone ZoneAt(VolcanoSite site, double dx, double dz) => ColumnOver(site, dx, dz).Zone;

    /// <summary>The height a body stands at over an axis-relative point: the deck's and the gallery's
    /// (<see cref="DeckLevel"/>), a rib's half a block under it, a stair's step, the shore's, or the lava's
    /// top (<see cref="LavaTop"/>) over open lava.</summary>
    internal static double GroundHeight(VolcanoSite site, double dx, double dz) => ColumnOver(site, dx, dz).Surface2 * 0.5;

    /// <summary>How far an axis-relative point lies from the nearest footing (the deck as built, whole, with its ribs, or
    /// the rock round the lake); negative on footing, by how far inside its edge.</summary>
    internal static double FootingDistance(VolcanoSite site, double dx, double dz)
    {
        var r = Math.Sqrt(dx * dx + dz * dz);
        // The deck's round part between the well and its rim, then the shore
        var nearest = Math.Min(Math.Max(Well + 0.5 - r, r - (Rim + 0.5)), PoolRadius + 0.5 - r);
        // The walks: the same on all four, so fold the point onto the first
        var along = Math.Max(Math.Abs(dx), Math.Abs(dz));
        var across = Math.Min(Math.Abs(dx), Math.Abs(dz));
        nearest = Math.Min(nearest, Math.Max(across - (WalkHalf + 0.5), Well + 0.5 - along));
        var (fx, fz) = VolcanoLayout.Forward(site);
        foreach (var rib in RibList) nearest = Math.Min(nearest, rib.Distance(dx * fx + dz * fz, dz * fx - dx * fz));
        return nearest;
    }

    /// <summary>The rib a point of the entrance's frame lies on, if any.</summary>
    internal static bool TryRib(double a, double b, out VolcanoRib rib)
    {
        foreach (var candidate in RibList)
        {
            if (candidate.Distance(a, b) > 0) continue;
            rib = candidate;
            return true;
        }
        rib = default;
        return false;
    }

    /// <summary>The cell the rib cell over (<paramref name="x"/>, <paramref name="z"/>) hangs on: the next one in toward
    /// the deck, in the same layer; false for a column that is no rib's.</summary>
    internal static bool TryRibRoot(VolcanoSite site, int x, int z, out (int X, int Z) root)
    {
        var (a, b) = CellToLocal(site, (long)x - site.Deep.AxisX, (long)z - site.Deep.AxisZ);
        root = default;
        if (!TryRib(a, b, out var rib)) return false;
        root = LocalToCell(site, a - rib.OutA, b - rib.OutB);
        return true;
    }

    /// <summary>Whether an axis-relative point lies over open lava with <paramref name="clearance"/> blocks of it all
    /// round: no deck overhead, no shore.</summary>
    internal static bool IsOpenLava(VolcanoSite site, double dx, double dz, double clearance) =>
        FootingDistance(site, dx, dz) >= clearance;

    /// <summary>Where the boss may rise, axis-relative: the well first (where it sleeps), then the eight bays of the
    /// lake round from the entrance (<see cref="Bay"/>).</summary>
    internal static IReadOnlyList<(double X, double Z)> RisingSpots(VolcanoSite site)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        var spots = new List<(double, double)> { (0, 0) };
        for (var bay = 0; bay < Bays; bay++)
        {
            var (a, b) = Bay(bay);
            spots.Add((a * fx - b * fz, a * fz + b * fx));
        }
        return spots;
    }

    /// <summary>The middle of a bay of the lake, in the entrance's frame, counted round from the entrance's walk: two to a
    /// walk, one either side of it, open to the roof and near enough to the outer ring, a wing and their ribs for a
    /// fighter on any of them to strike the body and be struck.</summary>
    internal static (double A, double B) Bay(int bay)
    {
        // Odd bays lie on the near side of the next walk
        const double along = WorldGenerationConfig.VolcanoArenaBayAlong, across = WorldGenerationConfig.VolcanoArenaBayAcross;
        var (a, b) = (bay & 1) == 0 ? (along, across) : (across, along);
        return ((bay >> 1) & 3) switch
        {
            0 => (a, b),
            1 => (-b, a),
            2 => (-a, -b),
            _ => (b, -a)
        };
    }

    /// <summary>The cell of the well's middle, in the lava's surface layer: where the boss sleeps and rises first.</summary>
    internal static (int X, int Y, int Z) OpeningCell(VolcanoSite site) => (site.Deep.AxisX, Surface, site.Deep.AxisZ);

    /// <summary>Whether a cell lies in the well: its lava's surface layer, the cell under it and the open air above it
    /// up to the deck's height. The summoning item is taken there.</summary>
    internal static bool InOpening(VolcanoSite site, int x, int y, int z) =>
        site.Deep.Exists && y >= Surface - 1 && y <= DeckLevel
        && PixelCircle.Contains(Well, (long)x - site.Deep.AxisX, (long)z - site.Deep.AxisZ);

    /// <summary>Whether a standing cell lies in the boss arena: anywhere over the lake, the shore or the gallery, from
    /// the lava's top to a jump over the deck.</summary>
    internal static bool InArena(VolcanoSite site, int x, int y, int z) =>
        site.Deep.Exists && y >= LavaTop && y <= DeckLevel + 3
        && PixelCircle.Contains(WorldGenerationConfig.VolcanoChamberRadius - 1, (long)x - site.Deep.AxisX, (long)z - site.Deep.AxisZ);

    /// <summary>The breakable piece a cell belongs to (0 to <see cref="BreakablePieces"/> - 1), or -1: only the deck's
    /// own layer of a ring eighth or a wing, and of the ribs on them, is one.</summary>
    internal static int PieceAt(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y != Deck) return -1;
        var (a, b) = CellToLocal(site, (long)x - site.Deep.AxisX, (long)z - site.Deep.AxisZ);
        return ColumnAt(a, b).Piece;
    }

    /// <summary>Every cell of a breakable piece, its ribs' last and from the deck outward: one block of the deck's
    /// layer each, as generated
    /// (<see cref="VolcanoStamp.OriginalAt"/> gives a cell's block and state back).</summary>
    internal static List<(int X, int Y, int Z)> PieceCells(VolcanoSite site, int piece)
    {
        var cells = new List<(int, int, int)>();
        if (!site.Deep.Exists || piece < 0) return cells;
        for (var a = -Extent; a <= Extent; a++)
        for (var b = -Extent; b <= Extent; b++)
        {
            var column = Plan[Index(a, b)];
            if (column.Piece == piece && column.Zone != VolcanoArenaZone.Rib) Add(a, b);
        }
        foreach (var rib in RibList)
            for (var i = 0; rib.Piece == piece && i < rib.Length; i++)
            {
                var (a, b) = rib.Cell(i);
                Add(a, b);
            }
        return cells;

        void Add(int a, int b)
        {
            var (x, z) = LocalToCell(site, a, b);
            cells.Add((x, Deck, z));
        }
    }

    /// <summary>A breakable piece's name: "ring-0" to "ring-7", the outer ring's eighths round from the entrance's
    /// walk, then "wing-0" to "wing-7", two to a walk in the same order.</summary>
    internal static string PieceName(int piece) =>
        piece < RingPieces ? $"ring-{piece}" : $"wing-{piece - RingPieces}";

    /// <summary>The cell of the arena's locked chest: on the gallery opposite the gate, facing the center.</summary>
    internal static (int X, int Y, int Z) ChestCellOf(VolcanoSite site)
    {
        var (fx, fz) = VolcanoLayout.Forward(site);
        return (site.Deep.AxisX + ChestAlong * fx, DeckLevel, site.Deep.AxisZ + ChestAlong * fz);
    }

    /// <summary>The arena chest's state: its facing toward the center and the deepest depth tier.</summary>
    internal static byte ChestState(VolcanoSite site)
    {
        var (x, _, z) = ChestCellOf(site);
        return (byte)(VolcanoLayout.FaceToward(site.Deep.AxisX - x, site.Deep.AxisZ - z)
            | ChestProfile.TierState(WorldGenerationConfig.VolcanoChestTiers - 1));
    }
}
