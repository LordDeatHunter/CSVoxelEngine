using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Hangs the murals a puzzle asked for (<see cref="GardenRoomSketch.WantHint"/>) in the rooms, halls and the hub of its
/// floor that are sure to be reached before it is solved (<see cref="GardenReach"/>), the places with the fewest so far
/// first, now and then on the back wall of a hidden nook. A mural replaces the wall's first layer at eye height and keeps
/// the cells before it open; about every second one hangs behind a curtain of vines instead, which can be cut.
/// </summary>
internal sealed class GardenHintPlacer(GardenSketch sketch, SplitMix64 rng)
{
    private const float NookShare = 0.4f;
    // The panel's row over the floor, and the rows before it that stay clear or hang full of vines
    private const int PanelRow = 2;
    private const int ClearRows = 3;
    // The columns before a panel in which nothing solid may stand, a statue least of all
    private const int SightDepth = 3;

    private readonly Dictionary<int, int> _perSpace = [];

    /// <summary>The murals hung so far.</summary>
    internal List<GardenHint> Hints { get; } = [];

    /// <summary>Hangs a mural of <paramref name="picture"/> for the puzzle of <paramref name="room"/>, solved after those of
    /// <paramref name="earlier"/>. <paramref name="nooks"/> are the empty nooks it may take one of.</summary>
    internal void Place(GardenSpace room, GardenPicture picture, IReadOnlySet<int> earlier, List<GardenNook> nooks)
    {
        var width = picture.Width;
        var layout = sketch.Layout;
        var nook = nooks.Find(n => n.Box.Span(n.Wall.Side) is var (from, to) && to - from + 1 >= width
                                   && GardenReach.IsBefore(layout, n.Room, room.Index, earlier));
        if (nook != null && rng.NextFloat() < NookShare)
        {
            nooks.Remove(nook);
            var (from, to) = nook.Back.Span;
            Hang(room, nook.Room, nook.Index, nook.Back, (from + to + 1 - width) / 2, nook.FloorY, width, picture,
                covered: false);
            return;
        }

        var spaces = layout.Spaces
            .Where(s => s.Kind is GardenSpaceKind.Hub or GardenSpaceKind.Hall or GardenSpaceKind.Room
                        && GardenReach.IsBefore(layout, s.Index, room.Index, earlier))
            .ToList();
        GardenRoomSketch.Shuffle(spaces, rng);
        foreach (var space in spaces.OrderBy(s => _perSpace.GetValueOrDefault(s.Index)))
        {
            var spots = SpotsIn(space, width);
            if (spots.Count == 0) continue;
            var (wall, across) = spots[rng.NextInt(spots.Count)];
            Hang(room, space.Index, -1, wall, across, space.FloorY, width, picture, rng.NextFloat() < GardenConfig.CoveredHintShare);
            return;
        }
        throw new InvalidOperationException($"No wall for a hint of room {room.Index} in garden {sketch.Site.Key}.");
    }

    private void Hang(GardenSpace room, int space, int nook, GardenFace wall, int across, int floorY, int width,
        GardenPicture picture, bool covered)
    {
        var y = floorY + PanelRow;
        var left = wall.Rightward > 0 ? across : across + width - 1;
        var (u, v) = wall.ColumnAt(0, left);
        var panel = new GardenPanel
        {
            Cell = new GardenCell(u, y, v), Wall = wall, Width = width, Glyphs = picture.Glyphs, Columns = picture.Columns,
        };
        var at = 0;
        foreach (var cell in panel.Cells) sketch.Put(cell, GardenPuzzleBlocks.MuralAt(at++, width));

        // In a nook only the panel: what stands before it is the nook's own
        if (nook < 0)
        {
            var (du, dv) = wall.Inward;
            for (var k = 0; k < width; k++)
            for (var h = 1; h <= ClearRows; h++)
            {
                var (eu, ev) = wall.ColumnAt(-1, across + k);
                var before = new GardenCell(eu, floorY + h, ev);
                if (covered) sketch.Put(before, GardenPuzzleBlocks.Curtain, du, dv);
                else sketch.Clear(before);
            }
        }
        _perSpace[space] = _perSpace.GetValueOrDefault(space) + 1;
        Hints.Add(new GardenHint(room.Index, space, nook, panel, covered));
    }

    // Every place along the walls of the space that holds a panel of the width: off the corners, the doorways, the
    // torches, the nook's patch and whatever else is furnished, with nothing solid standing before it
    private List<(GardenFace Wall, int Across)> SpotsIn(GardenSpace space, int width)
    {
        var spots = new List<(GardenFace, int)>();
        for (var side = 0; side < 4; side++)
        {
            var wall = new GardenFace(space.Box, side);
            var (from, to) = wall.Span;
            for (var across = from + 1; across + width <= to; across++)
            {
                var clear = true;
                for (var k = 0; k < width && clear; k++) clear = IsClear(space, wall, across + k);
                if (clear) spots.Add((wall, across));
            }
        }
        return spots;
    }

    private bool IsClear(GardenSpace space, GardenFace wall, int across)
    {
        var layout = sketch.Layout;
        var (eu, ev) = wall.ColumnAt(-1, across);
        if (GardenDressing.IsDoorLane(layout, space, eu, ev, margin: 1)) return false;
        var (wu, wv) = wall.ColumnAt(0, across);
        var nook = layout.NookOf(space.Index);
        for (var h = 1; h <= ClearRows; h++)
        {
            var y = space.FloorY + h;
            if (GardenLights.TryTorch(layout, space, eu, y, ev, out _, out _)) return false;
            if (nook != null && nook.IsPatch(wu, y, wv)) return false;
            if (sketch.IsTaken(new GardenCell(eu, y, ev)) || sketch.IsTaken(new GardenCell(wu, y, wv))) return false;
            for (var depth = 2; depth <= SightDepth; depth++)
            {
                var (bu, bv) = wall.ColumnAt(-depth, across);
                if (BlockType.IsSolid(sketch.BlockAt(new GardenCell(bu, y, bv)))) return false;
            }
        }
        return true;
    }
}
