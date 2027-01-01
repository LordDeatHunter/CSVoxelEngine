using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// The waterfall's room as its water left it, GL-free and pure: everything in it is turned to stone but what lies near the
/// pool, which is green and in flower. That ring is the room's only hint that the water restores what is petrified. It
/// changes which block a cell of the dressing or the walls holds, never its shape or its state, and no furniture. No torch burns
/// among the stone, whose light would make it look like earth: its lamps and the glowing pool light it.
/// </summary>
internal sealed class PetrifiedRoom
{
    // How far the ring's edge wanders to either side, in blocks
    private const float Ragged = 1.1f;

    private static readonly Dictionary<ushort, ushort> StoneOf = BuildStones();

    private readonly GardenSpace _room;
    private readonly GardenBox _basin;

    internal PetrifiedRoom(GardenPuzzleRoom puzzle)
    {
        _room = puzzle.Room;
        var box = new GardenBox(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var (u, _, v) in puzzle.Pieces[Waterfall.WaterPiece])
            box = new GardenBox(Math.Min(box.U0, u), Math.Min(box.V0, v), Math.Max(box.U1, u), Math.Max(box.V1, v));
        // The rim is part of the basin
        _basin = box.Grown(1);
    }

    /// <summary>The room's index among the garden's spaces.</summary>
    internal int Index => _room.Index;

    /// <summary>The packed cell the garden really holds where its dressing or its walls ask for <paramref name="cell"/>:
    /// the same turned to stone in a petrified room and on the faces it shows.</summary>
    internal static int Turned(GardenSite site, int u, int y, int v, int cell)
    {
        foreach (var room in site.Furniture.Petrified)
        {
            if (!room.Shows(u, y, v)) continue;
            var block = StructureCell.BlockOf(cell);
            if (block == GardenPalette.WallTorch) return room.IsRestored(site, u, y, v) ? cell : BlockType.Air;
            return StoneOf.TryGetValue(block, out var stone) && !room.IsRestored(site, u, y, v)
                ? StructureCell.WithBlock(cell, stone)
                : cell;
        }
        return cell;
    }

    /// <summary>Whether the cell lies in the ring round the pool that the water keeps alive.</summary>
    internal bool IsRestored(GardenSite site, int u, int y, int v)
    {
        float du = Math.Max(Math.Max(_basin.U0 - u, u - _basin.U1), 0);
        float dv = Math.Max(Math.Max(_basin.V0 - v, v - _basin.V1), 0);
        var off = MathF.Sqrt(du * du + dv * dv) + Ragged * GardenWalls.Noise(site, u, y, v, 1877f, 2.4f);
        return off < GardenConfig.RestoredBlocks;
    }

    // The inside and the one layer of walls, floor and ceiling the room shows; the layer behind is the next room's
    private bool Shows(int u, int y, int v) =>
        y >= _room.FloorY && y <= _room.CeilingY + 1 && _room.Box.Grown(1).Holds(u, v);

    private static Dictionary<ushort, ushort> BuildStones()
    {
        var stones = new Dictionary<ushort, ushort>
        {
            [GardenPalette.TallGrass] = Id("petrified_grass"),
            [GardenPalette.Fern] = Id("petrified_fern"),
            [GardenPalette.Bush] = Id("petrified_bush"),
            [GardenPalette.WallVine] = Id("petrified_vine"),
            [GardenPalette.HoneyMushroom] = Id("petrified_mushroom"),
            [GardenPalette.GlowMushroom] = Id("petrified_mushroom"),
        };
        foreach (var flower in GardenPalette.Flowers) stones[flower] = Id("petrified_flower");
        string[] parts =
        [
            "turf", "earth", "earth_slab", "earth_slab_top", "earth_stairs", "earth_stairs_top", "earth_panel", "stony_earth",
            "loose_earth", "cobble", "cobble_slab", "cobble_slab_top", "cobble_stairs", "cobble_stairs_top", "cobble_panel", "leaves", "root",
        ];
        foreach (var part in parts) stones[Id("garden_" + part)] = Id("petrified_" + part);
        return stones;
    }

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;
}
