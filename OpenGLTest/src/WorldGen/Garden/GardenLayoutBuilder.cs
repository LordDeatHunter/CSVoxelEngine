using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Lays a garden's dungeon out: a pure function of the site's hash and ground row. The hubs of the two upper floors stand
/// one over the other with the first spiral stair between them; the second leaves the lower hub on its far side, and the
/// boss's floor runs back under both (approach, hall, treasury in one line), so the whole dungeon stays round the middle.
/// Halls and rooms are then set against the spaces already there, at hashed places and sizes: each keeps two cells of wall
/// from every other, and each is refused unless the hill's least height (<see cref="GardenShape.LeastHillRows"/>), or under
/// the ground the plate's flat keel, covers its shell with <see cref="GardenConfig.CoverBlocks"/> more on every side. So no
/// room can peek out of the hill whatever its noise does. A floor that came out too small is laid again from the next hash;
/// <see cref="GardenKeyDeal"/> then deals the rooms' purposes and gates, and last <see cref="GardenNookBuilder"/> hides
/// the nooks behind the rooms' walls.
/// </summary>
internal static class GardenLayoutBuilder
{
    /// <summary>The least height of the climb room.</summary>
    internal const int TallRows = 14;

    /// <summary>The hubs' face toward the first stair, in the garden's frame; the stair lies from there on.</summary>
    private const int HubFace = -9;
    private const int StairSize = 7;
    private const int HallWidth = 5;
    private const int HallHeight = 6;
    private const int HubHeight = 8;
    private const int EntranceHeight = 5;
    private const int MinRoomRows = 6;
    private const int MinRooms = 5;
    private const int MaxRooms = 7;
    private const int MinHalls = 2;
    private const int MaxHalls = 4;
    private const int HallTries = 12;
    private const int RoomTries = 260;
    // After this many tries only the smaller rooms are still offered
    private const int BigRoomTries = 160;
    // A floor fails about once in a hundred lays, so running out of these does not happen
    private const int FloorTries = 64;

    /// <summary>The first column inside the mouth: the entrance tunnel's outer end.</summary>
    internal const int MouthU = -(int)GardenConfig.HillRadius + 1;

    internal static GardenLayout Build(ulong hash, int baseY)
    {
        var boss = SplitMix64.Unit(hash, 20) < 0.5f ? GardenBossKind.OldBloom : GardenBossKind.Antlered;
        var spaces = new List<GardenSpace>();
        var links = new List<GardenLink>();
        LayFloor(spaces, links, 1, baseY, hash);
        LayFloor(spaces, links, 2, baseY - GardenConfig.SecondFloorDrop, hash);
        LayBossFloor(spaces, links, baseY - GardenConfig.BossFloorDrop);
        return new GardenLayout([.. spaces], [.. links], GardenNookBuilder.Lay(hash, spaces, links), boss, PillarsOf(hash, spaces));
    }

    private static void LayFloor(List<GardenSpace> spaces, List<GardenLink> links, int floor, int floorY, ulong hash)
    {
        int spaceCount = spaces.Count, linkCount = links.Count;
        for (var attempt = 0; attempt < FloorTries; attempt++)
        {
            var rng = new SplitMix64(SplitMix64.Mix(hash + (ulong)(floor * 1000 + attempt)));
            var plan = new FloorPlan(spaces, links, floor, floorY, rng);
            if (plan.TryLay())
            {
                GardenKeyDeal.Deal(spaces, links, spaceCount, linkCount, rng);
                return;
            }
            spaces.RemoveRange(spaceCount, spaces.Count - spaceCount);
            links.RemoveRange(linkCount, links.Count - linkCount);
        }
        throw new InvalidOperationException($"No garden floor {floor} could be laid from hash {hash}.");
    }

    // The approach, the hall and the treasury in one line from the foot of the second stair
    private static void LayBossFloor(List<GardenSpace> spaces, List<GardenLink> links, int floorY)
    {
        var stair = spaces.FindLast(s => s.Kind == GardenSpaceKind.Stair)!;
        var approach = Add(spaces, 3, GardenSpaceKind.Approach, stair.Box.Against(0, -2, HallWidth, 5), floorY, HallHeight);
        const int size = GardenConfig.BossHallSize;
        var hall = Add(spaces, 3, GardenSpaceKind.BossHall, approach.Box.Against(0, -size / 2, size, size), floorY,
            GardenConfig.BossHallHeight);
        var treasury = Add(spaces, 3, GardenSpaceKind.Treasury, hall.Box.Against(0, -5, 11, 9), floorY, 7);
        Link(links, stair, approach, GardenGateKind.Open, 0, 0, 1, floorY);
        Link(links, approach, hall, GardenGateKind.Open, 0, 0, 2, floorY);
        Link(links, hall, treasury, GardenGateKind.Boss, 0, 0, 1, floorY);
    }

    // Six pillars or eight, in a ring round the hall's open middle
    private static (int U, int V)[] PillarsOf(ulong hash, List<GardenSpace> spaces)
    {
        var hall = spaces.Find(s => s.Kind == GardenSpaceKind.BossHall)!.Box;
        int u = hall.CenterU, v = hall.CenterV;
        return SplitMix64.Unit(hash, 21) < 0.5f
            ? [(u - 13, v - 7), (u - 13, v + 7), (u, v - 13), (u, v + 13), (u + 13, v - 7), (u + 13, v + 7)]
            : [(u - 14, v - 6), (u - 14, v + 6), (u - 6, v - 14), (u + 6, v - 14), (u - 6, v + 14), (u + 6, v + 14),
                (u + 14, v - 6), (u + 14, v + 6)];
    }

    private static GardenSpace Add(List<GardenSpace> spaces, int floor, GardenSpaceKind kind, GardenBox box, int floorY, int height)
    {
        var space = new GardenSpace
        {
            Index = spaces.Count, Floor = floor, Kind = kind, Box = box, FloorY = floorY, Height = height,
        };
        spaces.Add(space);
        return space;
    }

    private static void Link(List<GardenLink> links, GardenSpace a, GardenSpace b, GardenGateKind kind, int side, int across,
        int half, int floorY)
    {
        var wallAt = side switch { 0 => a.Box.U1 + 1, 1 => a.Box.V1 + 1, 2 => a.Box.U0 - 1, _ => a.Box.V0 - 1 };
        links.Add(new GardenLink(links.Count, a.Index, b.Index, kind, side, across, half, floorY, wallAt));
    }

    /// <summary>Whether the hill (the ground floor) or the plate (under it) covers a space of <paramref name="height"/> rows
    /// in <paramref name="box"/>: its shell and three more on every side, by the least the shape can be.</summary>
    internal static bool IsCovered(int floor, in GardenBox box, int height)
    {
        var reach = box.Grown(GardenConfig.ShellBlocks + GardenConfig.CoverBlocks).FarthestCorner();
        return floor == 1
            ? GardenShape.LeastHillRows(reach) >= height + GardenConfig.ShellBlocks + GardenConfig.CoverBlocks
            : reach <= GardenConfig.UndergroundReach;
    }

    /// <summary>One try at an upper floor.</summary>
    private sealed class FloorPlan(List<GardenSpace> spaces, List<GardenLink> links, int floor, int floorY, SplitMix64 rng)
    {
        private readonly List<GardenSpace> _halls = [];
        private readonly List<GardenSpace> _rooms = [];
        private int _first;
        private bool _tall;

        internal bool TryLay()
        {
            _first = spaces.Count;
            var half = 5 + rng.NextInt(2);
            var above = floor == 1 ? null : spaces.Find(s => s.Kind == GardenSpaceKind.Stair);
            var hub = Add(spaces, floor, GardenSpaceKind.Hub, new GardenBox(HubFace - 2 * half, -half, HubFace, half), floorY,
                HubHeight);
            // The way down lies behind the symbol gate: toward the hill's middle on the ground floor, back toward the
            // mouth on the second, where the first stair comes down on the other side
            var side = floor == 1 ? 0 : 2;
            var drop = floor == 1 ? GardenConfig.SecondFloorDrop : GardenConfig.BossFloorDrop - GardenConfig.SecondFloorDrop;
            var stair = Add(spaces, floor, GardenSpaceKind.Stair, hub.Box.Against(side, -StairSize / 2, StairSize, StairSize),
                floorY - drop, HubHeight + drop);
            Link(links, hub, stair, GardenGateKind.Symbol, side, 0, 1, floorY);
            if (above != null)
            {
                Link(links, above, hub, GardenGateKind.Open, 2, 0, 1, floorY);
            }
            else
            {
                var entrance = Add(spaces, floor, GardenSpaceKind.Entrance,
                    new GardenBox(MouthU, -2, hub.Box.U0 - GardenConfig.ShellBlocks - 1, 2), floorY, EntranceHeight);
                Link(links, entrance, hub, GardenGateKind.Open, 0, 0, 2, floorY);
            }
            return TryLayHalls(hub) && TryLayRooms(hub);
        }

        // One hall off each free side of the hub, then up to two more running on from those
        private bool TryLayHalls(GardenSpace hub)
        {
            var count = MinHalls + rng.NextInt(MaxHalls - MinHalls + 1);
            var first = rng.NextInt(2) == 0 ? 1 : 3;
            for (var k = 0; k < count; k++)
            {
                var laid = false;
                for (var t = 0; t < HallTries && !laid; t++) laid = TryHall(hub, k, first);
                if (!laid && k < MinHalls) return false;
            }
            return true;
        }

        private bool TryHall(GardenSpace hub, int k, int first)
        {
            GardenSpace parent;
            int side, length;
            if (k < MinHalls)
            {
                parent = hub;
                side = k == 0 ? first : 4 - first;
                length = 9 + rng.NextInt(10);
            }
            else
            {
                parent = _halls[k - MinHalls];
                side = rng.NextInt(4) < 3 ? 0 : 2;
                length = 11 + rng.NextInt(12);
            }
            var (from, to) = parent.Box.Span(side);
            var across = from + rng.NextInt(to - from + 2 - HallWidth);
            var box = parent.Box.Against(side, across, HallWidth, length);
            if (!IsCovered(floor, box, HallHeight) || !IsFree(box)) return false;
            var hall = Add(spaces, floor, GardenSpaceKind.Hall, box, floorY, HallHeight);
            _halls.Add(hall);
            Link(links, parent, hall, GardenGateKind.Open, side, across + HallWidth / 2, HallWidth / 2, floorY);
            return true;
        }

        private bool TryLayRooms(GardenSpace hub)
        {
            var want = MinRooms + rng.NextInt(MaxRooms - MinRooms + 1);
            var behind = 0;
            for (var t = 0; t < RoomTries && _rooms.Count < want; t++)
            {
                // Mostly off the halls, a good share behind another room, now and then off the hub itself
                var roll = rng.NextInt(10);
                var parent = _rooms.Count > 0 && roll < 4 ? _rooms[rng.NextInt(_rooms.Count)]
                    : roll == 9 ? hub
                    : _halls[rng.NextInt(_halls.Count)];
                if (TryRoom(parent, small: t >= BigRoomTries) && parent.Kind == GardenSpaceKind.Room) behind++;
            }
            return _rooms.Count >= MinRooms && behind > 0;
        }

        private bool TryRoom(GardenSpace parent, bool small)
        {
            var side = rng.NextInt(4);
            var width = 9 + 2 * rng.NextInt(small ? 2 : 5);
            var length = 9 + 2 * rng.NextInt(small ? 2 : 4);
            var (from, to) = parent.Box.Span(side);
            var inset = parent.Kind == GardenSpaceKind.Room ? 2 : 1;
            var door = from + inset + rng.NextInt(to - from + 1 - 2 * inset);
            // The doorway comes in at least a column clear of the room's corners
            var box = parent.Box.Against(side, door - 2 - rng.NextInt(width - 4), width, length);

            var height = MinRoomRows + rng.NextInt(floor == 1 ? 5 : 4);
            if (floor == 1 && !_tall && rng.NextInt(4) == 0) height = TallRows;
            while (height > MinRoomRows && !IsCovered(floor, box, height)) height--;
            if (!IsCovered(floor, box, height) || !IsFree(box)) return false;

            _tall |= height >= TallRows;
            var room = Add(spaces, floor, GardenSpaceKind.Room, box, floorY, height);
            _rooms.Add(room);
            Link(links, parent, room, GardenGateKind.Open, side, door, 1, floorY);
            return true;
        }

        private bool IsFree(in GardenBox box)
        {
            for (var i = _first; i < spaces.Count; i++)
                if (!box.IsApart(spaces[i].Box, GardenConfig.ShellBlocks)) return false;
            // The first stair comes down through the second floor
            return floor == 1 || box.IsApart(spaces.Find(s => s.Kind == GardenSpaceKind.Stair)!.Box, GardenConfig.ShellBlocks);
        }
    }
}
