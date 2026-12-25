using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Furnishes a garden's upper floors from its hash and layout alone: deals every puzzle room a kind from
/// <see cref="GardenPuzzleKinds.All"/>, no kind twice on a floor while another fits, lets each furnish its room in an
/// order in which they can be solved, hangs the hints they ask for (<see cref="GardenHintPlacer"/>) and fills the nooks that
/// are left with a small chest. The climb room (<see cref="GardenSpace.IsTall"/>) is dealt like any other until a climbing
/// puzzle exists.
/// </summary>
internal static class GardenFurnisher
{
    private const ulong DealSalt = 0x47504BUL;
    private const ulong RoomSalt = 0x475052UL;
    private const ulong HintSalt = 0x474849UL;

    internal static GardenFurniture Furnish(GardenSite site)
    {
        var sketch = new GardenSketch(site);
        var puzzles = new List<GardenPuzzleRoom>();
        var placer = new GardenHintPlacer(sketch, new SplitMix64(SplitMix64.Mix(site.Hash ^ HintSalt)));
        foreach (var nook in site.Layout.Nooks) OpenNook(sketch, nook);
        for (var floor = 1; floor <= 2; floor++) FurnishFloor(sketch, floor, puzzles, placer);
        return new GardenFurniture(sketch.Cells, [.. puzzles], [.. placer.Hints]);
    }

    private static void FurnishFloor(GardenSketch sketch, int floor, List<GardenPuzzleRoom> puzzles, GardenHintPlacer placer)
    {
        var layout = sketch.Layout;
        var earlier = new HashSet<int>();
        GardenRoomSketch SketchOf(GardenSpace room) =>
            new(sketch, room, SplitMix64.Mix(sketch.Site.Hash ^ SplitMix64.Mix(RoomSalt + (ulong)room.Index)), earlier);

        // A room always comes after the one before it, but for the kinds that need a wall to themselves, which come first,
        // and those that count what the others set out, which come last
        var dealt = Deal(layout.RoomsOf(floor).Where(r => r.Purpose == GardenRoomPurpose.Puzzle).Select(SketchOf).ToList(),
                new SplitMix64(SplitMix64.Mix(sketch.Site.Hash ^ DealSalt) + (ulong)floor))
            .OrderByDescending(d => d.Kind.LaysFirst).ThenBy(d => d.Kind.LaysLast).ThenBy(d => d.Room.Index).ToList();
        var nooks = layout.Nooks
            .Where(n => layout.Spaces[n.Room].Floor == floor && !dealt.Exists(d => d.Room.Index == n.Room && d.Kind.FillsNook))
            .ToList();

        foreach (var (kind, room) in dealt)
        {
            var laid = SketchOf(room);
            kind.Furnish(laid);
            puzzles.Add(laid.Finish(kind));
            foreach (var glyphs in laid.HintsWanted) placer.Place(room, glyphs, earlier, nooks);
            earlier.Add(room.Index);
        }
        foreach (var nook in nooks) PutChest(sketch.Put, nook);
    }

    // The rooms few kinds fit choose first, so those that fit any never take a kind another room needs
    private static List<(IGardenPuzzle Kind, GardenSpace Room)> Deal(List<GardenRoomSketch> rooms, SplitMix64 rng)
    {
        var fits = rooms.ConvertAll(room => (Room: room.Room, Kinds: GardenPuzzleKinds.All.Where(k => k.Fits(room)).ToList()));
        var used = new HashSet<IGardenPuzzle>();
        var dealt = new List<(IGardenPuzzle, GardenSpace)>();
        foreach (var (room, kinds) in fits.OrderBy(f => f.Kinds.Count).ThenBy(f => f.Room.Index))
        {
            var pool = kinds.FindAll(k => !used.Contains(k));
            if (pool.Count == 0) pool = kinds.FindAll(k => !k.IsOncePerFloor);
            var kind = pool[rng.NextInt(pool.Count)];
            used.Add(kind);
            dealt.Add((kind, room));
        }
        return dealt;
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
