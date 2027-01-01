using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures.Rooms;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>Room templates and the room layout (<see cref="RoomLayoutBuilder"/>), over the shipped basalt ruin set and
/// many hashes.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RoomLayoutTests
{
    private const string Set = "basalt_ruin";
    private static readonly RoomLayoutOptions Options = new(3, [8, 5, 3], 18);

    public RoomLayoutTests() => TestContent.EnsureLoaded();

    private static IEnumerable<RoomLayout> Layouts(int count = 300, string set = Set)
    {
        for (var i = 0; i < count; i++)
            if (RoomLayoutBuilder.Build(set, SplitMix64.Mix((ulong)i * 0x9E37UL + 11), Options) is { } layout)
                yield return layout;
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
}
