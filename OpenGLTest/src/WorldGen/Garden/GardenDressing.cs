using System;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// What fills the open inside of a garden's spaces, GL-free and pure: the lights (<see cref="GardenLights"/>), the uneven
/// faces of the walls and ceilings (bulges of the wall's own blocks, a root standing in a corner), vines and moss on them,
/// the pieces of key and rest rooms (<see cref="GardenRoomPieces"/>), and grass, ferns, flowers, bushes and mushrooms on the turf. Everything solid keeps to the column along a wall and to
/// the highest row, so a room stays the rectangle it was laid as and <see cref="GardenSpace.FreeArea"/> stays free; a
/// doorway's lane is always clear, and the middle of a puzzle room is bare turf.
/// </summary>
internal static class GardenDressing
{
    private const float BulgeOver = 0.28f;
    private const float CeilingBulgeOver = 0.4f;
    private const float VinesOver = 0.05f;
    // The lowest ceiling a bulge may hang from, so a body never bumps into one
    private const int CeilingBulgeRows = 6;
    // Rows in from a doorway that stay clear
    private const int LaneDepth = 3;

    private const ulong PlantSalt = 0x47504CUL;
    private const ulong HangSalt = 0x474847UL;
    private const ulong CornerSalt = 0x47434FUL;
    private const ulong LampSalt = 0x474C41UL;

    /// <summary>The cell of <paramref name="space"/>'s open inside at local (<paramref name="u"/>, <paramref name="y"/>,
    /// <paramref name="v"/>).</summary>
    internal static int CellAt(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        var layout = site.Layout;
        if (GardenLights.TryTorch(layout, space, u, y, v, out var du, out var dv))
            return Turned(site, GardenPalette.WallTorch, du, dv);
        if (space.Kind == GardenSpaceKind.Stair) return GardenStair.CellAt(site, space, DoorSideOf(layout, space), u, y, v);
        if (space.Kind == GardenSpaceKind.BossHall && IsPillar(layout, u, y, v)) return GardenPalette.UprightRoot;
        if (GardenLights.PillarStringAt(layout, space, u, y, v) is var hung and not BlockType.Air) return hung;
        var h = y - space.FloorY;
        if (h == 1 && GardenRoomPieces.TryCell(site, space, u, v, out var piece)) return piece;
        if (GardenLights.IsLampColumn(layout, space, u, v)) return LampCell(site, space, u, y, v);

        var lane = IsDoorLane(layout, space, u, v, margin: 0);
        if (!lane && IsBulge(site, space, u, y, v))
            return IsRootCorner(site, space, u, v) ? GardenPalette.UprightRoot : WallAt(site, space, u, y, v);
        if (!lane && h > 1 && TryWallVine(site, space, u, y, v, out var vine)) return vine;
        if (HangsHere(site, space, u, y, v, out var hanging)) return hanging;
        return h == 1 && !lane ? PlantAt(site, space, u, v) : BlockType.Air;
    }

    /// <summary>Whether the column lies in the lane of one of the space's doorways: its width and
    /// <paramref name="margin"/> more, the first few columns in.</summary>
    internal static bool IsDoorLane(GardenLayout layout, GardenSpace space, int u, int v, int margin)
    {
        foreach (var link in layout.LinkArray)
        {
            if (link.A != space.Index && link.B != space.Index) continue;
            var across = ((link.Side & 1) == 0 ? v : u) - link.Across;
            if (Math.Abs(across) > link.Half + margin) continue;
            // The space's own wall: the side the link leaves by, or for the space behind it the opposite one
            var side = link.A == space.Index ? link.Side : link.Side ^ 2;
            var depth = side switch
            {
                0 => space.Box.U1 - u,
                1 => space.Box.V1 - v,
                2 => u - space.Box.U0,
                _ => v - space.Box.V0,
            };
            if (depth is >= 0 and < LaneDepth) return true;
        }
        return false;
    }

    /// <summary>The side a stair's two doorways are on: -1 toward the mouth, +1 away from it.</summary>
    internal static int DoorSideOf(GardenLayout layout, GardenSpace shaft)
    {
        foreach (var link in layout.LinkArray)
            if (link.B == shaft.Index) return link.Side == 0 ? -1 : 1;
        return -1;
    }

    /// <summary>The block a wall of <paramref name="space"/> shows at the cell; never leaves behind a torch.</summary>
    internal static ushort WallAt(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        var box = space.Box;
        int nu = Math.Clamp(u, box.U0, box.U1), nv = Math.Clamp(v, box.V0, box.V1);
        var showing = Math.Max(Math.Abs(u - nu), Math.Abs(v - nv)) <= 1 && y > space.FloorY && y <= space.CeilingY + 1;
        return GardenWalls.At(site, u, y, v,
            showing && !GardenLights.TryTorch(site.Layout, space, nu, y, nv, out _, out _));
    }

    /// <summary>The cell of <paramref name="block"/> with its front along the local direction (<paramref name="du"/>,
    /// <paramref name="dv"/>); a block without a facing keeps state 0.</summary>
    internal static int Turned(GardenSite site, ushort block, int du, int dv)
    {
        if (BlockType.ById[block] is not { HasHorizontalFacing: true }) return StructureCell.Pack(block, 0);
        var (dx, dz) = site.DirectionToWorld(du, dv);
        return StructureCell.Pack(block, PyramidPalette.FacingOf(dx, dz));
    }

    /// <summary>A hash of the local cell and <paramref name="salt"/>.</summary>
    internal static ulong Hash(GardenSite site, int u, int y, int v, ulong salt) =>
        SplitMix64.Mix(site.Hash ^ SplitMix64.Mix(((ulong)(uint)(u + y * 4099) << 32 | (uint)(v - y * 131)) + salt));

    // A pillar three square, splayed one wider where it meets the floor and the ceiling, along its sides only
    private static bool IsPillar(GardenLayout layout, int u, int y, int v)
    {
        var hall = layout.BossHall;
        var splayed = y == hall.FloorY + 1 || y >= hall.CeilingY - 1;
        foreach (var (pu, pv) in layout.Pillars)
        {
            int du = Math.Abs(u - pu), dv = Math.Abs(v - pv);
            if (Math.Max(du, dv) <= 1 || (splayed && Math.Max(du, dv) == 2 && Math.Min(du, dv) <= 1)) return true;
        }
        return false;
    }

    // A lamp and what it hangs on: always a bellflower, the brightest, on a plain vine or one strung with glowing fruit
    private static int LampCell(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        var lampY = GardenLights.LampY(space);
        if (y < lampY) return BlockType.Air;
        if (y == lampY) return GardenPalette.Bellflower;
        return Hash(site, u, 0, v, LampSalt) % 3 == 0 ? GardenPalette.GlowfruitVine : GardenPalette.HangingVine;
    }

    private static bool IsBulge(GardenSite site, GardenSpace space, int u, int y, int v)
    {
        if (space.Kind == GardenSpaceKind.Entrance) return false;
        var box = space.Box;
        var onU = u == box.U0 || u == box.U1;
        var onV = v == box.V0 || v == box.V1;
        // Every corner is filled: by a root as often as not, else rounded off by the wall
        if (onU && onV) return true;
        if (onU || onV)
            return GardenWalls.Patch(site, u, y, v, 2711f) > BulgeOver && !IsByTorch(site.Layout, space, u, y, v);
        return y == space.CeilingY && space.Height >= CeilingBulgeRows && space.Kind != GardenSpaceKind.BossHall
               && GardenWalls.Patch(site, u, y, v, 3301f) > CeilingBulgeOver;
    }

    // Whether a torch hangs within a cell of the cell along its wall, so no bulge covers it
    private static bool IsByTorch(GardenLayout layout, GardenSpace space, int u, int y, int v)
    {
        for (var dy = -1; dy <= 1; dy++)
        for (var d = -1; d <= 1; d++)
        {
            var alongU = v == space.Box.V0 || v == space.Box.V1;
            if (GardenLights.TryTorch(layout, space, alongU ? u + d : u, y + dy, alongU ? v : v + d, out _, out _)) return true;
        }
        return false;
    }

    // Whether a root stands in the column: about every second corner of a space
    private static bool IsRootCorner(GardenSite site, GardenSpace space, int u, int v)
    {
        var box = space.Box;
        return (u == box.U0 || u == box.U1) && (v == box.V0 || v == box.V1)
               && (Hash(site, u, 0, v, CornerSalt) & 1) == 0;
    }

    private static bool TryWallVine(GardenSite site, GardenSpace space, int u, int y, int v, out int vine)
    {
        vine = StructureCell.None;
        var box = space.Box;
        // The tunnel's outer end is open: no wall there to hang on
        var du = space.Kind == GardenSpaceKind.Entrance ? 0 : u == box.U0 ? 1 : u == box.U1 ? -1 : 0;
        var dv = v == box.V0 ? 1 : v == box.V1 ? -1 : 0;
        if ((du == 0) == (dv == 0) || GardenWalls.Patch(site, u, y, v, 4133f) <= VinesOver) return false;
        vine = Turned(site, GardenPalette.WallVine, du, dv);
        return true;
    }

    // A strand of moss or vine hanging a few rows from the ceiling, well over a body's head: never at a wall, where the
    // wall's own vines are, nor where the ceiling is needed or the middle must stay clear
    private static bool HangsHere(GardenSite site, GardenSpace space, int u, int y, int v, out int hanging)
    {
        hanging = StructureCell.None;
        if (space.Kind == GardenSpaceKind.BossHall || space.Purpose == GardenRoomPurpose.Puzzle
            || !space.Box.Grown(-1).Holds(u, v))
            return false;
        var down = space.CeilingY - y;
        if (down > 2 || y < space.FloorY + 4) return false;
        var hash = Hash(site, u, 0, v, HangSalt);
        if (hash % 7 != 0 || IsBulge(site, space, u, space.CeilingY, v)) return false;
        if (down > (int)(hash >> 8 & 3)) return false;
        hanging = (hash >> 12 & 1) == 0 ? GardenPalette.HangingMoss : GardenPalette.HangingVine;
        return true;
    }

    private static int PlantAt(GardenSite site, GardenSpace space, int u, int v)
    {
        var edge = Math.Min(Math.Min(u - space.Box.U0, space.Box.U1 - u), Math.Min(v - space.Box.V0, space.Box.V1 - v));
        if (edge >= 2 && (space.Purpose == GardenRoomPurpose.Puzzle || space.Kind == GardenSpaceKind.BossHall)) return BlockType.Air;
        var hash = Hash(site, u, 1, v, PlantSalt);
        var roll = (int)(hash % 1000);
        // Lush along the walls, thin where bodies walk
        var scale = edge <= 1 ? 1 : 3;
        if (edge <= 1 && (roll -= 45) < 0) return GardenPalette.HoneyMushroom;
        if (edge <= 1 && (roll -= 12) < 0) return GardenPalette.GlowMushroom;
        if (edge <= 1 && (roll -= 35) < 0) return GardenPalette.Bush;
        if ((roll -= 55 / scale) < 0) return GardenPalette.Flowers[(int)(hash >> 20) & 3];
        if ((roll -= 130 / scale) < 0) return GardenPalette.Fern;
        return roll < 300 / scale ? GardenPalette.TallGrass : BlockType.Air;
    }
}
