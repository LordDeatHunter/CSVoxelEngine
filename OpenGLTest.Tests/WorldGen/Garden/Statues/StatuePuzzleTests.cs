using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden.Statues;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Statues;

/// <summary>
/// The two statue puzzles laid out in every room of made-up gardens: every statue stands clear of the doorways, the watching
/// ones' gazes really meet at their button and nowhere a player could mistake for it, and the holding ones want three
/// different things. And the statues a garden really has are cells of it that hide nothing a player has to find.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StatuePuzzleTests
{
    private const int Sites = 24;

    private static void ForRooms(Action<GardenSite, GardenSpace, ulong> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(Sites))
        foreach (var room in site.Layout.Spaces.Where(s => s.Kind == GardenSpaceKind.Room))
            test(site, room, SplitMix64.Mix(site.Hash + (ulong)room.Index));
    });

    private static (Vector3 Origin, Vector3 Direction) GazeOf(GardenStatueSpot spot) =>
        StatueBody.Gaze(new Vector3(spot.U, spot.Y, spot.V), spot.Yaw, spot.HeadYaw, spot.HeadPitch);

    private static float DistanceToRay(Vector3 point, (Vector3 Origin, Vector3 Direction) ray) =>
        Vector3.Distance(point, ray.Origin + ray.Direction * MathF.Max(0f, Vector3.Dot(point - ray.Origin, ray.Direction)));

    private static float DistanceToWay(Vector3 point, Vector3 from, Vector3 to)
    {
        var way = to - from;
        return Vector3.Distance(point, from + way * Math.Clamp(Vector3.Dot(point - from, way) / way.LengthSquared(), 0f, 1f));
    }

    private static void AssertStandClear(GardenSite site, GardenSpace room, IReadOnlyList<GardenStatueSpot> statues)
    {
        Assert.Equal(statues.Count, statues.Select(s => (s.U, s.V)).Distinct().Count());
        foreach (var spot in statues)
        {
            Assert.True(room.FreeArea.Holds(spot.U, spot.V), $"a statue stands in the wall of room {room.Index}");
            Assert.False(GardenDressing.IsDoorLane(site.Layout, room, spot.U, spot.V, margin: 1), "a statue stands in a doorway's lane");
            Assert.Equal(room.FloorY + 1, spot.Y);
            Assert.True(StatueBody.CanTurn(spot.HeadYaw, spot.HeadPitch), "a neck is turned too far");
        }
    }

    [Fact]
    public void EveryGazeOfTheWatchingStatuesMeetsTheButtonPastTheOthers()
    {
        int rooms = 0, laid = 0;
        ForRooms((site, room, hash) =>
        {
            rooms++;
            if (WatchingStatues.Lay(site.Layout, room, hash) is not { } puzzle) return;
            laid++;
            AssertStandClear(site, room, puzzle.Statues);
            Assert.InRange(puzzle.Statues.Count, 3, 4);
            var button = new Vector3(puzzle.Button.U, puzzle.Button.Y + WatchingStatues.ButtonHeight, puzzle.Button.V);
            Assert.True(room.FreeArea.Holds(puzzle.Button.U, puzzle.Button.V));
            foreach (var statue in puzzle.Statues)
            {
                Assert.True(DistanceToRay(button, GazeOf(statue)) < 0.02f, "a gaze misses the button");
                // Nobody stands in anyone's way: a body is less than a block wide
                var eye = new Vector2(statue.U, statue.V);
                var way = new Vector2(puzzle.Button.U, puzzle.Button.V) - eye;
                foreach (var other in puzzle.Statues.Where(o => o != statue))
                {
                    var at = new Vector2(other.U, other.V) - eye;
                    var along = Math.Clamp(Vector2.Dot(at, way) / way.LengthSquared(), 0f, 1f);
                    Assert.True(Vector2.Distance(at, way * along) > 0.7f, "a statue stands in another's gaze");
                }
            }
        });
        // Only a few of the smallest rooms with many doorways have no place for it
        Assert.True(laid >= rooms * 0.95f, $"only {laid} of {rooms} rooms could be laid");
    }

    [Fact]
    public void NothingFartherThanTheNextCellLiesNearAllTheGazes() => ForRooms((site, room, hash) =>
    {
        if (WatchingStatues.Lay(site.Layout, room, hash) is not { } puzzle) return;
        var button = new Vector3(puzzle.Button.U, puzzle.Button.Y + WatchingStatues.ButtonHeight, puzzle.Button.V);
        // A gaze ends at the floor
        var eyes = puzzle.Statues.Select(statue => GazeOf(statue).Origin).ToArray();
        for (var u = room.Box.U0; u <= room.Box.U1; u++)
        for (var v = room.Box.V0; v <= room.Box.V1; v++)
        {
            if (Math.Max(Math.Abs(u - puzzle.Button.U), Math.Abs(v - puzzle.Button.V)) < 2) continue;
            Assert.Contains(eyes, eye => DistanceToWay(new Vector3(u, puzzle.Button.Y, v), eye, button) > WatchingStatues.ClearOfGazes);
        }
        // Nor does a decoy, and nothing covers a button
        Assert.True(puzzle.Decoys.Count >= WatchingStatues.LeastDecoys);
        foreach (var (u, y, v) in puzzle.Decoys)
            Assert.Contains(eyes, eye => DistanceToWay(new Vector3(u, y, v), eye, button) > WatchingStatues.ClearOfGazes);
        var laid = puzzle.Decoys.Append(puzzle.Button).Concat(puzzle.Tufts).Concat(puzzle.Statues.Select(s => (s.U, s.Y, s.V))).ToList();
        Assert.Equal(laid.Count, laid.Distinct().Count());
    });

    [Fact]
    public void TheHoldingStatuesEachStandUnderASignOfTheirOwnAndWantAThingOfTheirOwn() => ForRooms((site, room, hash) =>
    {
        var puzzle = HoldingStatues.Lay(site.Layout, room, hash);
        AssertStandClear(site, room, puzzle.Statues);
        Assert.All(puzzle.Statues, s => Assert.True(s.Holds));
        Assert.Equal(puzzle.Statues.Count, puzzle.Statues.Select(s => s.Sign).Where(s => s != StatueSign.None).Distinct().Count());
        Assert.Equal(puzzle.Wanted.Count, puzzle.Wanted.Distinct().Count());
    });

    [Fact]
    public void AQuietRoomsStatueStandsInItsCellsAndEveryOtherIsAPuzzles()
    {
        var seen = 0;
        ForRooms((site, room, _) =>
        {
            var spots = site.Statues.Where(s => room.Holds(s.U, s.Y, s.V)).ToArray();
            if (spots.Length > 0)
                Assert.True(room.Purpose == GardenRoomPurpose.Rest
                            || site.Furniture.PuzzleOf(room.Index)?.Kind is StatueGifts or WatchedButton, "a statue nobody put there");
            AssertStandClear(site, room, spots);
            foreach (var spot in spots)
            {
                if (room.Purpose == GardenRoomPurpose.Rest) seen++;
                var (x, z) = site.ToWorld(spot.U, spot.V);
                Assert.True(GardenPalette.IsStatue(StructureCell.BlockOf(GardenCells.CellAt(site, x, spot.Y, z))));
                Assert.Equal(GardenPalette.StatueUpper, StructureCell.BlockOf(GardenCells.CellAt(site, x, spot.Y + 1, z)));
            }
        });
        Assert.True(seen > 0, "no garden had a statue in a quiet room");
    }

    [Fact]
    public void NoStatueStandsBeforeAMuralAPatchOrOnABench() => ForRooms((site, room, _) =>
    {
        foreach (var spot in site.Statues.Where(s => room.Holds(s.U, s.Y, s.V)))
        {
            Assert.False(GardenRoomPieces.TryCell(site, room, spot.U, spot.V, out var _), "a statue stands in the sitting place");
            Assert.True(site.Layout.NookOf(room.Index)?.IsBeforePatch(spot.U, spot.V) != true, "a statue stands before a hidden hole");
            foreach (var hint in site.Furniture.Hints.Where(h => h.Space == room.Index))
            {
                var wall = hint.Panel.Wall!.Value;
                var (depth, across) = wall.Locate(spot.U, spot.V);
                Assert.False(depth >= -3 && hint.Panel.Cells.Any(c => wall.Locate(c.U, c.V).Across == across),
                    $"a statue of {site.Key} hides a mural");
            }
        }
    });
}
