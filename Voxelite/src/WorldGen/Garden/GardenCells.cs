using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// A garden's cells, GL-free and pure: one cell function (<see cref="CellAt"/>) that the chunk stamp
/// (<see cref="StampSite"/>) and every point query share, so the two agree across chunk seams. In order: the mouth and the
/// path before it (<see cref="GardenMouth"/>), the doorways and their gates, the insides of the spaces with their
/// furniture and statues (<see cref="Puzzles.GardenFurniture"/>), lights and dressing (<see cref="GardenDressing"/>), each
/// winning over the next, the hidden nooks, the pits a puzzle dug under its floor, the two locked cells of shell round all of
/// them, and the bare rock of the outcrops and the mouth. Off all of it the garden writes nothing
/// (<see cref="StructureCell.None"/>): the hill itself is the landmass's own land (<see cref="GardenShape"/>).
/// </summary>
internal static class GardenCells
{
    // The rows of rock on an outcrop, over the island's own soil
    private const int RockDepth = 3;
    // The open rows of a doorway between two hallways
    private const int WideDoorRows = 4;

    private const ulong RockSalt = 0x47524BUL;

    /// <summary>The cell <paramref name="site"/> writes at world (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>): a packed <see cref="StructureCell"/>, or <see cref="StructureCell.None"/>.</summary>
    internal static int CellAt(GardenSite site, int x, int y, int z)
    {
        if (!Reaches(x - site.CenterX, z - site.CenterZ) || y < site.BottomY || y > site.TopY) return StructureCell.None;
        var layout = site.Layout;
        return CellAt(site, layout.LinkArray, layout.SpaceArray, layout.NookArray, site.Furniture.PitArray, x, y, z,
            GardenShape.TopAt(site, x, z));
    }

    // Whether the garden can write in the column at all: well inside its own land, where nothing is blended
    private static bool Reaches(int dx, int dz)
    {
        const float reach = GardenConfig.RimMinBlocks - GardenConfig.BlendBlocks;
        return dx * dx + dz * dz <= reach * reach;
    }

    // The cell function over a subset of the links, spaces, nooks and pits: the chunk stamp passes only those that meet the
    // chunk, which answers the same for every cell inside it
    private static int CellAt(GardenSite site, ReadOnlySpan<GardenLink> links, ReadOnlySpan<GardenSpace> spaces,
        ReadOnlySpan<GardenNook> nooks, ReadOnlySpan<GardenPit> pits, int x, int y, int z, int top)
    {
        var (u, v) = site.ToLocal(x, z);
        var mouth = GardenMouth.CellAt(site, u, y, v);
        if (mouth != StructureCell.None) return mouth;

        foreach (var link in links)
        {
            var cell = DoorwayCell(site, link, u, y, v);
            if (cell != StructureCell.None) return cell;
        }
        foreach (var space in spaces)
            if (space.Holds(u, y, v))
                return site.Furniture.TryGetCell(u, y, v, out var piece)
                    ? piece
                    : PetrifiedRoom.Turned(site, u, y, v, GardenDressing.CellAt(site, space, u, y, v));
        foreach (var nook in nooks)
        {
            if (nook.IsPatch(u, y, v))
                return site.Furniture.TryGetCell(u, y, v, out var hollow)
                    ? hollow
                    : PetrifiedRoom.Turned(site, u, y, v, GardenPalette.LooseEarth);
            if (nook.Holds(u, y, v)) return site.Furniture.TryGetCell(u, y, v, out var inside) ? inside : BlockType.Air;
        }
        foreach (var pit in pits)
            if (pit.Holds(u, y, v)) return site.Furniture.TryGetCell(u, y, v, out var inside) ? inside : BlockType.Air;
        foreach (var space in spaces)
        {
            // The tunnel's outer end is the mouth: open, with no shell before it
            if (!space.ShellHolds(u, y, v) || u < GardenMouth.FaceU) continue;
            // A mural in the wall, or a puzzle's floor
            if (site.Furniture.TryGetCell(u, y, v, out var panel)) return panel;
            var onFloor = y == space.FloorY && space.Box.Holds(u, v);
            return PetrifiedRoom.Turned(site, u, y, v, onFloor ? GardenPalette.Turf : GardenDressing.WallAt(site, space, u, y, v));
        }
        foreach (var nook in nooks)
        {
            if (!nook.ShellHolds(u, y, v)) continue;
            if (y == nook.FloorY && nook.Box.Holds(u, v)) return GardenPalette.Turf;
            return site.Furniture.TryGetCell(u, y, v, out var panel) ? panel : GardenWalls.At(site, u, y, v, leafy: false);
        }

        foreach (var pit in pits)
            if (pit.ShellHolds(u, y, v)) return GardenWalls.At(site, u, y, v, leafy: false);

        if (y > top) return OverGround(site, y, u, v, top);
        return IsRock(site, u, y, v, top) ? RockAt(site, u, y, v) : StructureCell.None;
    }

    // A doorway through the two cells of wall between two spaces: turf under it, its gate on the near side, open air
    private static int DoorwayCell(GardenSite site, GardenLink link, int u, int y, int v)
    {
        var h = y - link.FloorY;
        var rows = link.Half > 1 ? WideDoorRows : GardenConfig.GateRows;
        if (h < 0 || h > rows || !link.TryLocate(u, v, out var depth, out _)) return StructureCell.None;
        if (h == 0) return GardenPalette.Turf;
        if (link.Kind == GardenGateKind.Open || depth != 0) return BlockType.Air;
        var (du, dv) = link.Facing;
        return GardenDressing.Turned(site, GardenPalette.GateBlock(link, u, y, v), -du, -dv);
    }

    // Over the hill: no plant on bare rock
    private static int OverGround(GardenSite site, int y, int u, int v, int top) =>
        y == top + 1 && IsRock(site, u, top, v, top) ? BlockType.Air : StructureCell.None;

    // Bare rock: the top rows of an outcrop, and the mouth's hump wherever it stands out of the hill, whole at its face
    private static bool IsRock(GardenSite site, int u, int y, int v, int top)
    {
        if (y <= site.BaseY || y > top) return false;
        var hump = GardenMouth.RockRows(u, v);
        if (hump > 0 && site.BaseY + hump >= top) return y > top - RockDepth || u <= GardenMouth.FaceU + RockDepth;
        return y > top - RockDepth && GardenShape.OnOutcrop(site, u, v);
    }

    private static int RockAt(GardenSite site, int u, int y, int v) =>
        (GardenDressing.Hash(site, u, y, v, RockSalt) % 8) switch
        {
            < 4 => GardenPalette.Rock,
            < 6 => GardenPalette.OvergrownRock,
            _ => GardenPalette.PlainRock,
        };

    /// <summary>Writes <paramref name="site"/>'s cells inside the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>). Every written cell's state byte is assigned.</summary>
    internal static void StampSite(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, GardenSite site)
    {
        var yLo = Math.Max(site.BottomY, worldY0);
        var yHi = Math.Min(site.TopY, worldY0 + Chunk.Size - 1);
        if (yLo > yHi) return;
        var chunk = LocalBounds(site, worldX0, worldZ0);
        var links = NearLinks(site, chunk, yLo, yHi);
        var spaces = NearSpaces(site, chunk, yLo, yHi);
        var nooks = NearNooks(site, chunk, yLo, yHi);
        var pits = Array.FindAll(site.Furniture.PitArray, pit => !pit.Box.Grown(GardenConfig.ShellBlocks).IsApart(chunk, 0)
            && pit.FloorY - GardenConfig.ShellBlocks <= yHi && pit.LidY >= yLo);
        for (var lx = 0; lx < Chunk.Size; lx++)
        for (var lz = 0; lz < Chunk.Size; lz++)
        {
            var x = worldX0 + lx;
            var z = worldZ0 + lz;
            if (!Reaches(x - site.CenterX, z - site.CenterZ)) continue;
            var top = GardenShape.TopAt(site, x, z);
            for (var y = yLo; y <= yHi; y++)
            {
                var cell = CellAt(site, links, spaces, nooks, pits, x, y, z, top);
                if (cell >= 0) StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(lx, y - worldY0, lz), cell);
            }
        }
    }

    /// <summary>The floors with a room, its doorways or its nook in the chunk whose minimum corner is
    /// (<paramref name="worldX0"/>, <paramref name="worldY0"/>, <paramref name="worldZ0"/>).</summary>
    internal static HashSet<int> RoomFloorsIn(GardenSite site, int worldX0, int worldY0, int worldZ0)
    {
        var chunk = LocalBounds(site, worldX0, worldZ0);
        var yHi = worldY0 + Chunk.Size - 1;
        var floors = new HashSet<int>();
        foreach (var space in NearSpaces(site, chunk, worldY0, yHi))
            if (space.Kind == GardenSpaceKind.Room) floors.Add(space.Floor);
        foreach (var nook in NearNooks(site, chunk, worldY0, yHi)) floors.Add(site.Layout.SpaceArray[nook.Room].Floor);
        return floors;
    }

    // The chunk's columns in the site's frame: the box of two opposite corners
    private static GardenBox LocalBounds(GardenSite site, int worldX0, int worldZ0)
    {
        var (u0, v0) = site.ToLocal(worldX0, worldZ0);
        var (u1, v1) = site.ToLocal(worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1);
        return new GardenBox(Math.Min(u0, u1), Math.Min(v0, v1), Math.Max(u0, u1), Math.Max(v0, v1));
    }

    private static GardenLink[] NearLinks(GardenSite site, in GardenBox chunk, int yLo, int yHi)
    {
        var near = new List<GardenLink>();
        foreach (var link in site.Layout.LinkArray)
        {
            var (u0, v0) = link.ColumnAt(0, -link.Half);
            var (u1, v1) = link.ColumnAt(GardenConfig.ShellBlocks - 1, link.Half);
            var box = new GardenBox(Math.Min(u0, u1), Math.Min(v0, v1), Math.Max(u0, u1), Math.Max(v0, v1));
            if (box.IsApart(chunk, 0) || link.FloorY > yHi || link.FloorY + WideDoorRows < yLo) continue;
            near.Add(link);
        }
        return near.ToArray();
    }

    private static GardenSpace[] NearSpaces(GardenSite site, in GardenBox chunk, int yLo, int yHi)
    {
        var near = new List<GardenSpace>();
        foreach (var space in site.Layout.SpaceArray)
        {
            if (space.Box.Grown(GardenConfig.ShellBlocks).IsApart(chunk, 0)) continue;
            if (space.FloorY - GardenConfig.ShellBlocks > yHi || space.CeilingY + GardenConfig.ShellBlocks < yLo) continue;
            near.Add(space);
        }
        return near.ToArray();
    }

    // A nook's own shell reaches back over its patch, so its box alone tells whether any of it meets the chunk
    private static GardenNook[] NearNooks(GardenSite site, in GardenBox chunk, int yLo, int yHi)
    {
        var near = new List<GardenNook>();
        foreach (var nook in site.Layout.NookArray)
        {
            if (nook.Box.Grown(GardenConfig.ShellBlocks).IsApart(chunk, 0)) continue;
            if (nook.FloorY - GardenConfig.ShellBlocks > yHi || nook.CeilingY + GardenConfig.ShellBlocks < yLo) continue;
            near.Add(nook);
        }
        return near.ToArray();
    }
}
