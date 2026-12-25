using System;
using System.Numerics;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// The uneven surface of a garden's spaces, GL-free and pure: walls that swell and lean, corners and ceilings rounded
/// into them, low mounds in the turf and rocks lying on it. The surface is one rule asked at half blocks
/// (<see cref="OctantsAt"/>), and every cell takes the whole or part block nearest to it (<see cref="GardenReliefShapes"/>).
/// It only ever adds to the open inside, never takes from the locked shell, and it keeps out of:
/// <list type="bullet">
/// <item><see cref="GardenSpace.FreeArea"/>, but for the mounds, the rocks and what lies over a body's head;</item>
/// <item>in a puzzle room everything but the column along a wall and the highest row, and of that column in the climb room all
/// but its foot; the boss hall's floor stays level;</item>
/// <item>the doorways' lanes, the torches, a nook's patch, and all furniture with the cells beside it.</item>
/// </list>
/// </summary>
internal static class GardenRelief
{
    // Rows over the floor a body, its jump and the doorways need: rock over the free floor stays above them
    private const int ClearRows = 4;
    // The narrowest side of a space whose walls may take two columns, and that has rocks lying in it
    private const int WideSpace = 9;
    // The farthest from a wall or the ceiling any rock reaches, in cells
    private const int MostReach = 3;
    // The rows at the foot of the climb room's walls that rock may stand in
    private const int TallFootRows = 2;
    private const int RockLattice = 6;
    private const float RockShare = 0.55f;
    private const float MiddleClear = 4.5f;

    private const ulong RockSalt = 0x475242UL;
    private const ulong CornerSalt = 0x47434FUL;
    private const ulong BeamSalt = 0x47424DUL;

    /// <summary>The packed cell of rock, earth or turf the relief puts at local (<paramref name="u"/>, <paramref name="y"/>,
    /// <paramref name="v"/>) of the open inside, or <see cref="StructureCell.None"/> where it leaves it open.</summary>
    internal static int CellAt(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        if (space.Kind == GardenSpaceKind.Stair) return StructureCell.None;
        var box = space.Box;
        var edge = Math.Min(Math.Min(u - box.U0, box.U1 - u), Math.Min(v - box.V0, box.V1 - v));
        var down = space.CeilingY - y;
        var h = y - space.FloorY;
        var rock = AllowsRock(space, edge, h, down);
        var ground = h <= 2 && HasMounds(space);
        if ((!rock && !ground) || MustStayOpen(site, space, u, y, v)) return StructureCell.None;
        if (IsRootCorner(site, space, u, v)) return GardenPalette.UprightRoot;

        OctantsAt(site, space, u, y, v, rock, ground, out var stone, out var turf);
        var octants = stone | turf;
        if (octants == 0) return IsBeam(site, space, u, y, v) ? LyingRoot(site, along: IsBeamAlongU(space)) : StructureCell.None;
        if (BitOperations.PopCount((uint)turf) > BitOperations.PopCount((uint)stone))
            return GardenReliefShapes.Turf.CellFor(site, octants);
        var isRockOnGround = ground && edge >= 2;
        var block = isRockOnGround ? GardenPalette.Cobble : GardenDressing.WallAt(site, space, u, y, v);
        return GardenReliefShapes.Of(block).CellFor(site, octants);
    }

    /// <summary>Whether the relief fills the whole cell, so that something can hang on it or stand on it.</summary>
    internal static bool IsWhole(GardenSite site, GardenSpace space, int u, int y, int v) =>
        CellAt(site, space, u, y, v) is >= 0 and var cell && BlockType.FullCubeById[StructureCell.BlockOf(cell)];

    /// <summary>The whole rows the ground is raised at a column of the open floor, or -1 where a body cannot be set down:
    /// on a half step, on a rock, in or under a leaning wall, or where furniture stands or takes the floor's place.</summary>
    internal static int RiseAt(GardenSite site, GardenSpace space, int u, int v)
    {
        for (var h = 0; h < ClearRows; h++)
            if (site.Furniture.TryGetCell(u, space.FloorY + h, v, out var piece) && piece != BlockType.Air) return -1;
        // Rock may lean out of a wall over open ground
        for (var h = 2; h < ClearRows; h++)
            if (CellAt(site, space, u, space.FloorY + h, v) != StructureCell.None) return -1;
        var cell = CellAt(site, space, u, space.FloorY + 1, v);
        if (cell == StructureCell.None) return 0;
        return StructureCell.BlockOf(cell) == GardenPalette.Turf ? 1 : -1;
    }

    /// <summary>The packed cell of a great root lying along the local u axis or the v axis.</summary>
    internal static int LyingRoot(GardenSite site, bool along)
    {
        const byte lyingAcross = 2;
        var (x, _) = along ? site.DirectionToWorld(1, 0) : site.DirectionToWorld(0, 1);
        return StructureCell.Pack(GardenPalette.Root, x != 0 ? lyingAcross : (byte)0);
    }

    // The columns along a wall that rock may fill from the floor up
    private static int ReachOf(GardenSpace space) =>
        space.Purpose != GardenRoomPurpose.Puzzle && Math.Min(space.Box.Width, space.Box.Depth) >= WideSpace ? 2 : 1;

    // The rows under the ceiling that rock may fill
    private static int CeilingReachOf(GardenSpace space) => space switch
    {
        { Purpose: GardenRoomPurpose.Puzzle } => 1,
        { Height: >= 8 } => 2,
        _ => 1,
    };

    // Whether rock may lie in a cell so many columns from the nearest wall and rows under the ceiling
    private static bool AllowsRock(GardenSpace space, int edge, int h, int down)
    {
        // Nothing sticks out halfway up the climb room's walls, where it would be a step past the climb
        if (space.IsTall && h > TallFootRows && down > 0) return false;
        if (edge < ReachOf(space)) return true;
        if (space.Purpose == GardenRoomPurpose.Puzzle) return down == 0 && h > ClearRows;
        return h > ClearRows && (down < CeilingReachOf(space) || (edge <= MostReach && down <= MostReach));
    }

    private static bool HasMounds(GardenSpace space) =>
        space.Kind is GardenSpaceKind.Hub or GardenSpaceKind.Hall or GardenSpaceKind.Treasury
        || (space.Kind == GardenSpaceKind.Room && space.Purpose != GardenRoomPurpose.Puzzle);

    private static bool MustStayOpen(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        var layout = site.Layout;
        var h = y - space.FloorY;
        // The tunnel's outer end is the mouth, which has its own shape
        if (space.Kind == GardenSpaceKind.Entrance && u < space.Box.U0 + MostReach) return true;
        if (h <= ClearRows && GardenDressing.IsDoorLane(layout, space, u, v, margin: 0)) return true;
        if (IsByTorch(layout, space, u, y, v)) return true;
        foreach (var nook in layout.NookArray)
        {
            if (nook.Room != space.Index || h > GardenNook.PatchRows) continue;
            var (depth, across) = nook.Wall.Locate(u, v);
            if (depth is < 0 and >= -MostReach && across >= nook.PatchAt && across < nook.PatchAt + nook.PatchWidth) return true;
        }
        for (var du = -1; du <= 1; du++)
        for (var dv = -1; dv <= 1; dv++)
            if (site.Furniture.TryGetCell(u + du, y, v + dv, out _)) return true;
        return false;
    }

    // Whether a torch hangs within a cell of the cell, along its wall or before it
    private static bool IsByTorch(GardenLayout layout, GardenSpace space, int u, int y, int v)
    {
        for (var dy = -1; dy <= 1; dy++)
        for (var du = -1; du <= 1; du++)
        for (var dv = -1; dv <= 1; dv++)
            if (space.Box.Holds(u + du, v + dv) && GardenLights.TryTorch(layout, space, u + du, y + dy, v + dv, out _, out _))
                return true;
        return false;
    }

    // The cell's eight half blocks, by GardenReliefShapes.Bit: those in the rock and those in the turf's mounds
    private static void OctantsAt(GardenSite site, GardenSpace space, int u, int y, int v, bool rock, bool ground,
        out int stone, out int turf)
    {
        stone = 0;
        turf = 0;
        for (var i = 0; i < 8; i++)
        {
            var pu = u + ((i & 1) != 0 ? 0.25f : -0.25f);
            var pv = v + ((i & 2) != 0 ? 0.25f : -0.25f);
            var py = y + ((i & 4) != 0 ? 0.25f : -0.25f);
            var over = py - space.FloorY - 0.5f;
            if ((rock && IsInWalls(site, space, pu, py, pv)) || (ground && IsInRock(site, space, pu, over, pv))) stone |= 1 << i;
            else if (ground && over < MoundRows(site, space, pu, pv)) turf |= 1 << i;
        }
    }

    // How far the point is from the rock of walls and ceiling: under 0 in it. The two nearest walls and the ceiling each swell
    // by their own noise, and flow into each other where they meet
    private static bool IsInWalls(GardenSite site, GardenSpace space, float u, float y, float v)
    {
        var box = space.Box;
        float reach = ReachOf(space);
        var blend = space.Kind == GardenSpaceKind.BossHall ? 8f : reach > 1f ? 4.5f : 2.5f;
        var h = y - space.FloorY - 0.5f;

        var nearU0 = u - box.U0 < box.U1 - u;
        var nearV0 = v - box.V0 < box.V1 - v;
        float faceU = nearU0 ? box.U0 - 0.5f : box.U1 + 0.5f, faceV = nearV0 ? box.V0 - 0.5f : box.V1 + 0.5f;
        var offU = Math.Abs(u - faceU);
        var offV = Math.Abs(v - faceV);
        var limit = reach + blend;
        // A root standing in the corner shows whole: the walls draw back from it
        var bare = IsRootCorner(site, space, nearU0 ? box.U0 : box.U1, nearV0 ? box.V0 : box.V1)
            ? Math.Clamp((MathF.Max(offU, offV) - 1f) * 0.5f, 0f, 1f)
            : 1f;
        if (offU < limit) offU -= Swell(site, faceU, y, v, h, reach) * bare;
        if (offV < limit) offV -= Swell(site, u, y, faceV, h, reach) * bare;
        var off = SmoothMin(offU, offV, blend * bare);

        var under = space.CeilingY + 0.5f - y;
        if (under < limit) under -= Sag(site, space, u, v);
        return SmoothMin(off, under, blend) < 0f;
    }

    // The blocks a wall stands into the room at a point of its face: more at its foot, so it leans
    private static float Swell(GardenSite site, float u, float y, float v, float h, float reach)
    {
        var broad = GardenWalls.Noise(site, u, y, v, 2711f, 0.9f);
        var fine = GardenWalls.Noise(site, u, y, v, 5171f, 2.4f);
        var foot = MathF.Max(0f, 1f - h / 2.5f);
        return Math.Clamp((0.22f + 0.8f * broad + 0.4f * fine + 0.35f * foot) * reach, 0f, reach);
    }

    private static float Sag(GardenSite site, GardenSpace space, float u, float v)
    {
        if (space.Kind == GardenSpaceKind.BossHall) return 0f;
        var broad = GardenWalls.Noise(site, u, space.CeilingY, v, 3301f, 1.1f);
        var fine = GardenWalls.Noise(site, u, space.CeilingY, v, 6133f, 2.6f);
        float reach = CeilingReachOf(space);
        return Math.Clamp((0.1f + 0.9f * broad + 0.4f * fine) * reach, 0f, reach);
    }

    // The rows the turf is raised at a point: broad low mounds, half a row in a hall, level at doorways and round the
    // furniture in a room's middle
    private static float MoundRows(GardenSite site, GardenSpace space, float u, float v)
    {
        var broad = GardenWalls.Noise(site, u, space.FloorY, v, 7351f, 1.2f);
        var fine = GardenWalls.Noise(site, u, space.FloorY, v, 8123f, 2.6f);
        var rise = Math.Clamp((broad + 0.25f * fine) * 1.9f, 0f, 1f);
        if (rise <= 0f) return 0f;
        if (space.Kind == GardenSpaceKind.Hall) rise *= 0.6f;
        if (space.Kind is GardenSpaceKind.Room or GardenSpaceKind.Treasury)
            rise *= Math.Clamp((FromMiddle(space, u, v) - MiddleClear + 2f) / 2f, 0f, 1f);
        // The line where a mound ends before a doorway wanders
        var near = FromDoorways(site.Layout, space, u, v);
        var wander = 1.4f + 1.8f * GardenWalls.Noise(site, u, space.FloorY, v, 9011f, 1.8f);
        return near <= 0f ? 0f : rise * Math.Clamp((near - wander) / 3f, 0f, 1f);
    }

    private static float FromMiddle(GardenSpace space, float u, float v) =>
        MathF.Max(Math.Abs(u - space.Box.CenterU), Math.Abs(v - space.Box.CenterV));

    // The distance from the lanes inside the space's doorways
    private static float FromDoorways(GardenLayout layout, GardenSpace space, float u, float v)
    {
        var nearest = float.MaxValue;
        foreach (var link in layout.LinkArray)
        {
            if (link.A != space.Index && link.B != space.Index) continue;
            var side = link.A == space.Index ? link.Side : link.Side ^ 2;
            var (depth, across) = side switch
            {
                0 => (space.Box.U1 - u, v),
                1 => (space.Box.V1 - v, u),
                2 => (u - space.Box.U0, v),
                _ => (v - space.Box.V0, u),
            };
            var beside = MathF.Max(0f, Math.Abs(across - link.Across) - link.Half - 0.5f);
            var before = MathF.Max(0f, depth - GardenDressing.LaneDepth + 0.5f);
            nearest = MathF.Min(nearest, MathF.Sqrt(beside * beside + before * before));
        }
        return nearest;
    }

    // Whether a point so far over the floor lies in one of the rocks: at most one to a square of the lattice, near the walls
    private static bool IsInRock(GardenSite site, GardenSpace space, float u, float over, float v)
    {
        var box = space.Box;
        if (space.Kind == GardenSpaceKind.Hall || Math.Min(box.Width, box.Depth) < WideSpace) return false;
        var atU = (int)MathF.Floor((u - box.U0) / RockLattice);
        var atV = (int)MathF.Floor((v - box.V0) / RockLattice);
        for (var i = atU - 1; i <= atU + 1; i++)
        for (var j = atV - 1; j <= atV + 1; j++)
        {
            var hash = GardenDressing.Hash(site, box.U0 + i, space.FloorY, box.V0 + j, RockSalt);
            if (SplitMix64.Unit(hash, 0) > RockShare) continue;
            var cu = box.U0 + (i + SplitMix64.Unit(hash, 1)) * RockLattice;
            var cv = box.V0 + (j + SplitMix64.Unit(hash, 2)) * RockLattice;
            var edge = MathF.Min(MathF.Min(cu - box.U0, box.U1 - cu), MathF.Min(cv - box.V0, box.V1 - cv));
            if (edge is < 0.5f or > 3.5f || FromMiddle(space, cu, cv) < MiddleClear
                || FromDoorways(site.Layout, space, cu, cv) < 2f)
                continue;
            var du = (u - cu) / (0.8f + 0.7f * SplitMix64.Unit(hash, 3));
            var dv = (v - cv) / (0.8f + 0.7f * SplitMix64.Unit(hash, 4));
            var dy = over / (0.6f + 1.1f * SplitMix64.Unit(hash, 5));
            if (du * du + dv * dv + dy * dy < 1f) return true;
        }
        return false;
    }

    // Whether a root stands in the column: about every third corner of a space
    private static bool IsRootCorner(GardenSite site, GardenSpace space, int u, int v)
    {
        var box = space.Box;
        return space.Kind != GardenSpaceKind.Entrance && !space.IsTall && (u == box.U0 || u == box.U1) && (v == box.V0 || v == box.V1)
               && GardenDressing.Hash(site, u, 0, v, CornerSalt) % 3 == 0;
    }

    private static bool IsBeamAlongU(GardenSpace space) => space.Box.Width <= space.Box.Depth;

    // Whether a great root runs across under the ceiling here, the short way: at most one to a hub or a room, clear of its lamps
    private static bool IsBeam(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        if (y != space.CeilingY || space.Purpose == GardenRoomPurpose.Puzzle
            || space.Kind is not (GardenSpaceKind.Hub or GardenSpaceKind.Room or GardenSpaceKind.Treasury))
            return false;
        var box = space.Box;
        var hash = GardenDressing.Hash(site, box.U0, y, box.V0, BeamSalt);
        if (hash % 3 == 0) return false;
        var along = IsBeamAlongU(space);
        var (from, length) = along ? (box.V0, box.Depth) : (box.U0, box.Width);
        var at = from + 2 + (int)((hash >> 8) % (ulong)(length - 4));
        if ((along ? v : u) != at) return false;
        for (var k = along ? box.U0 : box.V0; k <= (along ? box.U1 : box.V1); k++)
            if (GardenLights.IsLampColumn(site.Layout, space, along ? k : at, along ? at : k)) return false;
        return true;
    }

    // The smaller of two distances, rounded off over the width `blend` where they are alike
    private static float SmoothMin(float a, float b, float blend)
    {
        if (blend <= 0f) return MathF.Min(a, b);
        var near = MathF.Max(blend - MathF.Abs(a - b), 0f) / blend;
        return MathF.Min(a, b) - near * near * blend * 0.25f;
    }
}
