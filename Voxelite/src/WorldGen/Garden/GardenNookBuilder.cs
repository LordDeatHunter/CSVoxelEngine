using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Hides a garden's nooks (<see cref="GardenNook"/>) once its floors are laid: up to
/// <see cref="GardenConfig.NooksPerFloor"/> on each upper floor, the puzzle rooms' walls tried first. A nook is laid by the
/// rules of a room: two cells of wall to everything else, and the hill's or the island's cover over its shell
/// (<see cref="GardenLayoutBuilder.IsCovered"/>). It draws from its own stream of the hash, so it changes nothing of the
/// layout.
/// </summary>
internal static class GardenNookBuilder
{
    private const int Depth = 3;
    private const int TriesPerRoom = 24;
    private const ulong NookSalt = 0x474E4BUL;

    internal static GardenNook[] Lay(ulong hash, IReadOnlyList<GardenSpace> spaces, IReadOnlyList<GardenLink> links)
    {
        var rng = new SplitMix64(SplitMix64.Mix(hash ^ NookSalt));
        var nooks = new List<GardenNook>();
        for (var floor = 1; floor <= 2; floor++)
        {
            var rooms = new List<GardenSpace>();
            foreach (var space in spaces)
                if (space.Kind == GardenSpaceKind.Room && space.Floor == floor) rooms.Insert(rng.NextInt(rooms.Count + 1), space);
            var left = GardenConfig.NooksPerFloor;
            foreach (var puzzles in new[] { true, false })
            foreach (var room in rooms)
            {
                if (left == 0 || (room.Purpose == GardenRoomPurpose.Puzzle) != puzzles) continue;
                for (var t = 0; t < TriesPerRoom; t++)
                {
                    if (!TryLay(nooks.Count, room, spaces, links, nooks, rng, out var nook)) continue;
                    nooks.Add(nook);
                    left--;
                    break;
                }
            }
        }
        return [.. nooks];
    }

    private static bool TryLay(int index, GardenSpace room, IReadOnlyList<GardenSpace> spaces, IReadOnlyList<GardenLink> links,
        List<GardenNook> nooks, SplitMix64 rng, out GardenNook nook)
    {
        var wall = new GardenFace(room.Box, rng.NextInt(4));
        var patch = 1 + rng.NextInt(2);
        // Clear of the corners, which are filled, and with the nook centered behind the patch
        var (from, to) = wall.Span;
        var at = from + 2 + rng.NextInt(to - from - 2 - patch);
        var box = room.Box.Against(wall.Side, at - 1, patch + 2, Depth);
        nook = new GardenNook(index, room.Index, wall, at, patch, box, room.FloorY);
        if (!GardenLayoutBuilder.IsCovered(room.Floor, box, GardenNook.Rows)) return false;
        if (IsByDoorway(nook, links)) return false;
        foreach (var space in spaces)
            if (MeetInHeight(space.FloorY, space.CeilingY, nook) && !box.IsApart(space.Box, GardenConfig.ShellBlocks)) return false;
        foreach (var other in nooks)
            if (MeetInHeight(other.FloorY, other.CeilingY, nook) && !box.IsApart(other.Box, GardenConfig.ShellBlocks)) return false;
        return true;
    }

    // Whether the rows of a space from its floor to its ceiling come within a shell of the nook's
    private static bool MeetInHeight(int floorY, int ceilingY, GardenNook nook) =>
        floorY - GardenConfig.ShellBlocks < nook.CeilingY && nook.FloorY - GardenConfig.ShellBlocks < ceilingY;

    // Whether a doorway of the same wall comes within three columns of the patch, which would cut into the nook's shell
    private static bool IsByDoorway(GardenNook nook, IReadOnlyList<GardenLink> links)
    {
        const int gap = 3;
        foreach (var link in links)
        {
            var side = link.A == nook.Room ? link.Side : link.B == nook.Room ? link.Side ^ 2 : -1;
            if (side == nook.Wall.Side && link.Across + link.Half + gap >= nook.PatchAt
                && link.Across - link.Half - gap < nook.PatchAt + nook.PatchWidth)
                return true;
        }
        return false;
    }
}
