using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// A tiny hidden space behind a room's wall (<see cref="GardenNookBuilder"/>). A patch of loose earth, one or two columns
/// wide and two rows high, closes it: the one part of a garden's walls that gives way to digging. It is no
/// <see cref="GardenSpace"/> and has no doorway. A floor's nooks are all alike, and where its puzzle asks for one
/// (<see cref="Puzzles.HiddenWall"/>) any of them will do; what lies in and before it is the furniture's
/// (<see cref="Puzzles.GardenNookFurnisher"/>).
/// </summary>
/// <param name="Index">Its place in <see cref="GardenLayout.Nooks"/>.</param>
/// <param name="Room">The room whose wall hides it.</param>
/// <param name="Wall">That wall.</param>
/// <param name="PatchAt">The patch's first column across the wall.</param>
/// <param name="PatchWidth">The patch's columns: 1 or 2.</param>
/// <param name="Box">The open inside, in the garden's frame.</param>
/// <param name="FloorY">The world row of its floor, the room's own.</param>
public sealed record GardenNook(int Index, int Room, GardenFace Wall, int PatchAt, int PatchWidth, GardenBox Box, int FloorY)
{
    /// <summary>The open rows inside, and those of the patch.</summary>
    internal const int Rows = 3;
    internal const int PatchRows = 2;

    // How many columns before the patch its sight stays free
    private const int PatchSight = 3;

    /// <summary>The highest open row.</summary>
    public int CeilingY => FloorY + Rows;

    /// <summary>The wall opposite the patch, seen from inside.</summary>
    public GardenFace Back => new(Box, Wall.Side);

    /// <summary>The patch's cells, the room's side of each hole first, bottom up. That side is open in a nook that is easier
    /// to see.</summary>
    public IEnumerable<(int U, int Y, int V)> PatchCells
    {
        get
        {
            for (var h = 1; h <= PatchRows; h++)
            for (var k = 0; k < PatchWidth; k++)
            for (var depth = 0; depth < GardenConfig.ShellBlocks; depth++)
            {
                var (u, v) = Wall.ColumnAt(depth, PatchAt + k);
                yield return (u, FloorY + h, v);
            }
        }
    }

    /// <summary>Whether the patch holds the cell, dug or not.</summary>
    public bool IsPatch(int u, int y, int v)
    {
        if (y <= FloorY || y > FloorY + PatchRows) return false;
        var (depth, across) = Wall.Locate(u, v);
        return depth is >= 0 and < GardenConfig.ShellBlocks && across >= PatchAt && across < PatchAt + PatchWidth;
    }

    /// <summary>Whether the room's column lies right before the patch, where nothing should stand.</summary>
    public bool IsBeforePatch(int u, int v)
    {
        var (depth, across) = Wall.Locate(u, v);
        return depth is < 0 and >= -PatchSight && across >= PatchAt && across < PatchAt + PatchWidth;
    }

    /// <summary>Whether the open inside holds the cell.</summary>
    public bool Holds(int u, int y, int v) => y > FloorY && y <= CeilingY && Box.Holds(u, v);

    /// <summary>Whether the nook or the shell round it holds the cell.</summary>
    public bool ShellHolds(int u, int y, int v) =>
        y >= FloorY - (GardenConfig.ShellBlocks - 1) && y <= CeilingY + GardenConfig.ShellBlocks
        && Box.Grown(GardenConfig.ShellBlocks).Holds(u, v);
}
