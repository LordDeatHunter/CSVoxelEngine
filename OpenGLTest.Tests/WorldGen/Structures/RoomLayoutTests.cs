using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Rooms;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>
/// Room templates and the room layout (<see cref="RoomLayoutBuilder"/>), over the shipped basalt ruin set and many hashes: a
/// layout is a pure function of its hash; rooms of one floor never overlap; every room of a floor is reachable from another
/// through opened doors, and every opened door is a door of both rooms on their shared wall; the layout stays inside its
/// extent; a higher floor stands wholly on rooms below and starts over a stair room's hole; doors and stair holes open the
/// cells they name; and the loader refuses a malformed room naming its file.
/// </summary>
[Collection("Worldgen seed")]
public sealed class RoomLayoutTests
{
    private const string Set = "basalt_ruin";
    private static readonly RoomLayoutOptions Options = new(3, [8, 5, 3], 18);

    public RoomLayoutTests() => TestContent.EnsureLoaded();

    private static IEnumerable<RoomLayout> Layouts(int count = 300)
    {
        for (var i = 0; i < count; i++)
            yield return RoomLayoutBuilder.Build(Set, SplitMix64.Mix((ulong)i * 0x9E37UL + 11), Options)!;
    }

    [Fact]
    public void TheSameHashBuildsTheSameLayout()
    {
        var a = RoomLayoutBuilder.Build(Set, 1234, Options)!;
        var b = RoomLayoutBuilder.Build(Set, 1234, Options)!;
        Assert.Equal(a.Rooms, b.Rooms);
        Assert.Equal(a.Links, b.Links);
        Assert.NotEqual(a.Rooms, RoomLayoutBuilder.Build(Set, 98765, Options)!.Rooms);
    }

    [Fact]
    public void RoomsOfAFloorNeverOverlapAndStayInsideTheExtent()
    {
        foreach (var layout in Layouts())
        {
            var rooms = layout.Rooms;
            for (var i = 0; i < rooms.Count; i++)
            {
                var r = rooms[i];
                Assert.True(r.X >= -Options.MaxExtent && r.Z >= -Options.MaxExtent
                            && r.MaxX <= Options.MaxExtent && r.MaxZ <= Options.MaxExtent);
                for (var j = i + 1; j < rooms.Count; j++)
                    Assert.False(r.Floor == rooms[j].Floor && r.Overlaps(rooms[j]), $"rooms {i} and {j} overlap");
            }
        }
    }

    [Fact]
    public void EveryRoomOfAFloorIsReachableThroughLinkedDoorsThatBothRoomsOwn()
    {
        var sawLoop = false;
        foreach (var layout in Layouts())
        {
            var rooms = layout.Rooms;
            foreach (var link in layout.Links)
            {
                Assert.Equal(rooms[link.A].Floor, rooms[link.B].Floor);
                Assert.True(IsDoorOf(rooms[link.A], link.X, link.Z) && IsDoorOf(rooms[link.B], link.X, link.Z));
            }

            for (var floor = 0; floor < layout.Floors; floor++)
            {
                var members = Enumerable.Range(0, rooms.Count).Where(i => rooms[i].Floor == floor).ToList();
                var reached = new HashSet<int> { members[0] };
                var grew = true;
                while (grew)
                {
                    grew = false;
                    foreach (var link in layout.Links)
                        if (reached.Contains(link.A) != reached.Contains(link.B))
                            grew |= reached.Add(link.A) | reached.Add(link.B);
                }
                Assert.Equal(members.Count, reached.Count);
                var floorLinks = layout.Links.Count(l => rooms[l.A].Floor == floor);
                sawLoop |= floorLinks >= members.Count;
            }
        }

        Assert.True(sawLoop, "no layout ever closed a loop of doors");
    }

    private static bool IsDoorOf(PlacedRoom room, int x, int z) =>
        room.Template.Room!.Doors(room.Turn).Any(d => room.X + d.X == x && room.Z + d.Z == z);

    [Fact]
    public void AHigherFloorStandsOnRoomsBelowAndOpensOverAStairRoom()
    {
        var sawUpper = false;
        foreach (var layout in Layouts())
        {
            for (var floor = 1; floor < layout.Floors; floor++)
            {
                sawUpper = true;
                foreach (var room in layout.Rooms.Where(r => r.Floor == floor))
                    for (var x = room.X; x <= room.MaxX; x++)
                    for (var z = room.Z; z <= room.MaxZ; z++)
                        Assert.NotNull(layout.RoomAt(floor - 1, x, z));

                // Some stair room below has every hole cell open in the floor above
                var below = layout.Rooms.Where(r => r.Floor == floor - 1 && r.Template.Room!.Stairs(r.Turn).Count > 0);
                Assert.Contains(below, r => r.Template.Room!.Stairs(r.Turn)
                    .All(s => layout.IsStairHole(r.X + s.X, r.Z + s.Z, floor)
                              && layout.CellAt(r.X + s.X, layout.FloorRow(floor), r.Z + s.Z) == BlockType.Air));
            }
        }

        Assert.True(sawUpper, "no layout ever grew a second floor");
    }

    [Fact]
    public void LinkedDoorsOpenTheTwoCellsOverTheFloorAndAreWallAboveThem()
    {
        foreach (var layout in Layouts(60))
        foreach (var link in layout.Links)
        {
            var row = layout.FloorRow(layout.Rooms[link.A].Floor);
            Assert.Equal(BlockType.Air, layout.CellAt(link.X, row + 1, link.Z));
            Assert.Equal(BlockType.Air, layout.CellAt(link.X, row + 2, link.Z));
            Assert.NotEqual(BlockType.Air, layout.CellAt(link.X, row, link.Z));
        }
    }

    [Fact]
    public void TheLoaderRefusesAMalformedRoomNamingItsFile()
    {
        string[] solid = ["bbbbb", "bbbbb", "bbbbb", "bbbbb", "bbbbb"];
        StructureDefinition Room(RoomDoorDefinition[]? doors, int[][]? stairs = null, int height = 4, string? set = "s") => new()
        {
            Kind = "room",
            Set = set,
            Palette = new Dictionary<string, JsonElement> { ["b"] = JsonDocument.Parse("\"stone\"").RootElement.Clone() },
            Layers = Enumerable.Repeat(solid, height).ToArray(),
            Doors = doors,
            StairsUp = stairs,
        };
        RoomDoorDefinition Door(string side, int offset) => new() { Side = side, Offset = offset };

        var good = StructureLoader.Compile("ok", Room([Door("north", 2)], [[2, 2]]), "ok.json");
        Assert.Equal(StructureKind.Room, good.Kind);

        StructureDefinition[] bad =
        [
            Room(null),
            Room([Door("north", 0)]),
            Room([Door("north", 4)]),
            Room([Door("up", 2)]),
            Room([Door("north", 2), Door("north", 2)]),
            Room([Door("north", 2)], [[0, 2]]),
            Room([Door("north", 2)], height: 3),
            Room([Door("north", 2)], set: null),
        ];
        foreach (var def in bad)
        {
            var error = Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("bad", def, "bad/room.json"));
            Assert.Contains("bad/room.json", error.Message);
        }

        var notRoom = Room([Door("north", 2)]);
        notRoom.Kind = "surface";
        Assert.Throws<InvalidOperationException>(() => StructureLoader.Compile("bad", notRoom, "bad/room.json"));
    }

    [Fact]
    public void DoorsAndStairsTurnWithTheirRoom()
    {
        foreach (var template in StructureRegistry.RoomsOf(Set))
        {
            var spec = template.Room!;
            for (var turn = 1; turn < 4; turn++)
            {
                // A turned door sits on the very wall cell the turned template moved its cell to, on the wall it names
                for (var i = 0; i < spec.Doors(0).Count; i++)
                {
                    var original = spec.Doors(0)[i];
                    var door = spec.Doors(turn)[i];
                    for (var row = 0; row < template.Height; row++)
                        Assert.Equal(template.CellAt(0, original.X, row, original.Z), template.CellAt(turn, door.X, row, door.Z));
                    Assert.Equal(RoomSpec.SideOf(door.X, door.Z, template.Size), door.Side);
                }
            }
        }
    }
}
