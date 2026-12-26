using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Furnishes a garden's upper floors from its hash and layout alone: deals every puzzle room a kind
/// (<see cref="GardenPuzzleDeal"/>), lays the waterfalls that hide a key, stands the quiet rooms' statues, lets each puzzle furnish its room in an order in which
/// they can be solved, hangs the hints they ask for (<see cref="GardenHintPlacer"/>) and fills the nooks that are left with a
/// small chest.
/// </summary>
internal static class GardenFurnisher
{
    private const ulong RoomSalt = 0x475052UL;
    private const ulong HintSalt = 0x474849UL;

    internal static GardenFurniture Furnish(GardenSite site)
    {
        var sketch = Prepare(site);
        var puzzles = new List<GardenPuzzleRoom>();
        var placer = new GardenHintPlacer(sketch, new SplitMix64(SplitMix64.Mix(site.Hash ^ HintSalt)));
        var nothing = new HashSet<int>();
        var dealt = GardenPuzzleDeal.Deal(site.Layout.Spaces.Where(s => s.Purpose == GardenRoomPurpose.Puzzle)
            .Select(room => SketchOf(sketch, room, nothing)).ToList(), site.Hash);
        foreach (var room in site.Layout.SpaceArray)
            if (room.Purpose == GardenRoomPurpose.Falls) dealt.Add((GardenPuzzleKinds.Falls, room));
        for (var floor = 1; floor <= 2; floor++)
            FurnishFloor(sketch, floor, dealt.FindAll(d => d.Room.Floor == floor), puzzles, placer);
        return new GardenFurniture(sketch, [.. puzzles], [.. placer.Hints]);
    }

    /// <summary>What stands in a garden before any puzzle does: the way into every nook, and the quiet rooms' statues.</summary>
    internal static GardenSketch Prepare(GardenSite site)
    {
        var sketch = new GardenSketch(site);
        foreach (var nook in site.Layout.Nooks) OpenNook(sketch, nook);
        foreach (var space in site.Layout.SpaceArray)
            if (space.Purpose == GardenRoomPurpose.Rest) QuietStatue.Stand(sketch, space);
        return sketch;
    }

    /// <summary>A puzzle room for a kind to look at or furnish, with the rooms of <paramref name="earlier"/> solved before
    /// it.</summary>
    internal static GardenRoomSketch SketchOf(GardenSketch sketch, GardenSpace room, IReadOnlySet<int> earlier) =>
        new(sketch, room, SplitMix64.Mix(sketch.Site.Hash ^ SplitMix64.Mix(RoomSalt + (ulong)room.Index)), earlier);

    private static void FurnishFloor(GardenSketch sketch, int floor, List<(IGardenPuzzle Kind, GardenSpace Room)> dealt,
        List<GardenPuzzleRoom> puzzles, GardenHintPlacer placer)
    {
        var layout = sketch.Layout;
        var earlier = new HashSet<int>();
        var nooks = layout.Nooks
            .Where(n => layout.Spaces[n.Room].Floor == floor && !dealt.Exists(d => d.Room.Index == n.Room && d.Kind.FillsNook))
            .ToList();

        // A room always comes after the one before it, but for the kinds that need a wall to themselves, which come first,
        // and those that count what the others set out, which come last
        foreach (var (kind, room) in dealt.OrderByDescending(d => d.Kind.LaysFirst).ThenBy(d => d.Kind.LaysLast).ThenBy(d => d.Room.Index))
        {
            var laid = SketchOf(sketch, room, earlier);
            kind.Furnish(laid);
            puzzles.Add(laid.Finish(kind));
            foreach (var picture in laid.HintsWanted) placer.Place(room, picture, earlier, nooks);
            earlier.Add(room.Index);
        }
        foreach (var nook in nooks) PutChest(sketch.Put, nook);
    }

    // What every nook has: a mushroom to see by, and before its patch a clear wall and a few crumbs that tell of it
    private static void OpenNook(GardenSketch sketch, GardenNook nook)
    {
        var (lampU, lampV) = nook.Back.ColumnAt(-1, nook.Back.Span.From);
        sketch.Put(new GardenCell(lampU, nook.FloorY + 1, lampV), GardenPalette.HoneyMushroom);
        for (var k = 0; k < nook.PatchWidth; k++)
        {
            var (u, v) = nook.Wall.ColumnAt(-1, nook.PatchAt + k);
            sketch.Put(new GardenCell(u, nook.FloorY + 1, v), GardenPuzzleBlocks.Crumbs);
            sketch.Clear(new GardenCell(u, nook.FloorY + 2, v));
        }
    }

    /// <summary>Stands the small chest against the nook's back wall, facing whoever digs in, through a sketch's
    /// <paramref name="put"/>.</summary>
    internal static void PutChest(Action<GardenCell, ushort, int, int> put, GardenNook nook)
    {
        var (from, to) = nook.Back.Span;
        var (u, v) = nook.Back.ColumnAt(-1, (from + to) / 2);
        var (du, dv) = nook.Back.Inward;
        put(new GardenCell(u, nook.FloorY + 1, v), GardenPalette.Chest, du, dv);
    }
}
