using System;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// What fills the open inside of a garden's spaces, GL-free and pure: the lights (<see cref="GardenLights"/>), the uneven
/// walls, ceilings and ground (<see cref="GardenRelief"/>), vines and moss hanging on them, the pieces of key and rest rooms
/// (<see cref="GardenRoomPieces"/>), and grass, ferns, flowers, bushes and mushrooms on the turf. A room stays the rectangle
/// it was laid as and <see cref="GardenSpace.FreeArea"/> stays walkable; a doorway's lane is always clear, and the middle of
/// a puzzle room is bare, level turf, but for a waterfall's (<see cref="PetrifiedRoom"/>).
/// </summary>
internal static class GardenDressing
{
    /// <summary>Columns in from a doorway that stay clear.</summary>
    internal const int LaneDepth = 3;

    private const float VinesOver = 0.05f;
    // The columns along a wall vines may hang in
    private const int VineColumns = 3;
    // The most rows a strand hangs down
    private const int HangRows = 2;
    private const int ClearLaneRows = 4;
    private static readonly (int DU, int DV)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    private const ulong PlantSalt = 0x47504CUL;
    private const ulong HangSalt = 0x474847UL;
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
        var underLamp = GardenLights.IsLampColumn(layout, space, u, v);
        if (underLamp && y >= GardenLights.LampY(space) && !(y > GardenLights.LampY(space) && GardenRelief.IsWhole(site, space, u, y, v)))
            return LampCell(site, space, u, y, v);
        if (GardenLights.CeilingLampAt(site, space, u, y, v) is var high and not BlockType.Air) return high;

        var relief = GardenRelief.CellAt(site, space, u, y, v);
        if (relief != StructureCell.None) return relief;
        if (underLamp || (h <= ClearLaneRows && IsDoorLane(layout, space, u, v, margin: 0))) return BlockType.Air;
        // Nothing to climb by in the climb room but what its puzzle hung there
        if (h > 1 && !space.IsTall && TryWallVine(site, space, u, y, v, out var vine) && !site.Furniture.IsBare(u, y, v)) return vine;
        if (HangsHere(site, space, u, y, v, out var hanging)) return hanging;
        var onTurf = h == 1 || (h == 2 && StructureCell.BlockOf(GardenRelief.CellAt(site, space, u, y - 1, v)) == GardenPalette.Turf);
        return onTurf && !site.Furniture.IsBare(u, y, v) && !IsBesideFurniture(site, u, y, v)
            ? PlantAt(site, space, u, v)
            : BlockType.Air;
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
        if (y == GardenLights.LampY(space)) return GardenPalette.Bellflower;
        return Hash(site, u, 0, v, LampSalt) % 3 == 0 ? GardenPalette.GlowfruitVine : GardenPalette.HangingVine;
    }

    // A vine on the first whole face beside the cell, the wall itself or what swells out of it
    private static bool TryWallVine(GardenSite site, GardenSpace space, int u, int y, int v, out int vine)
    {
        vine = StructureCell.None;
        var box = space.Box;
        if (box.Grown(-VineColumns).Holds(u, v) || GardenWalls.Patch(site, u, y, v, 4133f) <= VinesOver) return false;
        foreach (var (du, dv) in Around)
        {
            // The tunnel's outer end is open: no wall there to hang on
            if (space.Kind == GardenSpaceKind.Entrance && u + du < box.U0) continue;
            if (box.Holds(u + du, v + dv) && !GardenRelief.IsWhole(site, space, u + du, y, v + dv)) continue;
            vine = Turned(site, GardenPalette.WallVine, -du, -dv);
            return true;
        }
        return false;
    }

    // A strand of moss or vine hanging a few rows from the ceiling or the rock under it, well over a body's head: never at a
    // wall, where the wall's own vines are, nor where the ceiling is needed or the middle must stay clear
    private static bool HangsHere(GardenSite site, GardenSpace space, int u, int y, int v, out int hanging)
    {
        hanging = StructureCell.None;
        if (space.Kind == GardenSpaceKind.BossHall || space.Purpose == GardenRoomPurpose.Puzzle
            || !space.Box.Grown(-1).Holds(u, v) || space.CeilingY - y > HangRows + 1 || y < space.FloorY + 4)
            return false;
        var hash = Hash(site, u, 0, v, HangSalt);
        if (hash % 7 != 0) return false;
        var down = 0;
        while (y + down < space.CeilingY && !GardenRelief.IsWhole(site, space, u, y + down + 1, v))
        {
            if (++down > HangRows || GardenRelief.CellAt(site, space, u, y + down, v) != StructureCell.None) return false;
        }
        if (down > (int)(hash >> 8 & 3)) return false;
        hanging = (hash >> 12 & 1) == 0 ? GardenPalette.HangingMoss : GardenPalette.HangingVine;
        return true;
    }

    // Whether furniture stands beside the cell: no plant hides it or takes the click meant for it
    private static bool IsBesideFurniture(GardenSite site, int u, int y, int v)
    {
        foreach (var (du, dv) in Around)
            if (site.Furniture.TryGetCell(u + du, y, v + dv, out var piece) && !WaterfallBlocks.IsRim(StructureCell.BlockOf(piece)))
                return true;
        return false;
    }

    private static int PlantAt(GardenSite site, GardenSpace space, int u, int v)
    {
        var petrified = Array.Find(site.Furniture.Petrified, room => room.Index == space.Index);
        if (petrified?.IsRestored(site, u, space.FloorY + 1, v) == true) return LushPlantAt(site, u, v);
        var edge = Math.Min(Math.Min(u - space.Box.U0, space.Box.U1 - u), Math.Min(v - space.Box.V0, space.Box.V1 - v));
        if (edge >= 2 && space.Kind == GardenSpaceKind.BossHall)
            return IsHallMushroom(site, space, u, v) ? GardenPalette.HoneyMushroom : BlockType.Air;
        if (edge >= 2 && petrified == null && space.Purpose == GardenRoomPurpose.Puzzle) return BlockType.Air;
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

    // The arena is bare but for the small lights in its grass: one somewhere in every square of so many columns
    private static bool IsHallMushroom(GardenSite site, GardenSpace space, int u, int v)
    {
        const int square = 5;
        int du = u - space.Box.U0, dv = v - space.Box.V0;
        var hash = Hash(site, du / square, 2, dv / square, PlantSalt);
        return du % square == (int)(hash % square) && dv % square == (int)((hash >> 16) % square);
    }

    // Round restoring water hardly a cell is bare
    private static int LushPlantAt(GardenSite site, int u, int v)
    {
        var hash = Hash(site, u, 1, v, PlantSalt);
        return (hash % 100) switch
        {
            < 34 => GardenPalette.Flowers[(int)(hash >> 20) & 3],
            < 54 => GardenPalette.Fern,
            < 80 => GardenPalette.TallGrass,
            _ => BlockType.Air,
        };
    }
}
