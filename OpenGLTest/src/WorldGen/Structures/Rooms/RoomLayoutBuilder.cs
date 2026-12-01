using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Rooms;

/// <summary>
/// Grows a <see cref="RoomLayout"/> from a room set (<see cref="StructureRegistry.RoomsOf"/>), a pure function of the set's
/// templates, a hash and the options, so every chunk a structure crosses builds the same layout. The ground floor starts
/// from one room centered on the origin; then, again and again, an open door of a placed room is picked and a template and
/// turn with a door on the facing wall is tried so the two doors share one wall cell: it is kept when it stays inside the
/// extent and overlaps no room of its floor (rooms may stand wall to wall). Rooms of different sizes leave gaps between
/// them, so the layouts are irregular rather than grids. A kept room's door that meets another room's facing door also
/// opens (a loop); a door that never finds a partner stays wall. Each higher floor starts from a room over a stair cell of
/// the floor below and only keeps rooms that stand wholly on rooms below; a stair cell under a higher room's inside opens
/// a hole in that room's floor. GL-free.
/// </summary>
public static class RoomLayoutBuilder
{
    // Templates and turns tried per open door before it is given up
    private const int TriesPerDoor = 6;

    /// <summary>The layout of <paramref name="set"/> for <paramref name="hash"/>, or null when the set has no rooms.</summary>
    public static RoomLayout? Build(string set, ulong hash, RoomLayoutOptions options)
    {
        var templates = StructureRegistry.RoomsOf(set);
        if (templates.Count == 0) return null;

        var rng = new SplitMix64(hash);
        var rooms = new List<PlacedRoom>();
        var links = new List<RoomLink>();
        var linked = new HashSet<(int X, int Z, int Floor)>();

        var first = options.FirstRoom ?? Pick(templates, rng);
        rooms.Add(new PlacedRoom(first, rng.NextInt(4), -first.Size / 2, -first.Size / 2, 0));
        GrowFloor(0, rooms, links, linked, templates, rng, options);
        for (var floor = 1; floor < options.Floors; floor++)
        {
            if (!TrySeedFloor(floor, rooms, templates, rng, options)) break;
            GrowFloor(floor, rooms, links, linked, templates, rng, options);
        }

        return new RoomLayout(first.Height, rooms, links, StairHoles(rooms));
    }

    private static void GrowFloor(int floor, List<PlacedRoom> rooms, List<RoomLink> links,
        HashSet<(int X, int Z, int Floor)> linked, IReadOnlyList<StructureTemplate> templates, SplitMix64 rng,
        RoomLayoutOptions options)
    {
        var open = new List<(int Room, RoomDoor Door)>();
        var count = 0;
        for (var i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].Floor != floor) continue;
            count++;
            foreach (var door in rooms[i].Template.Room!.Doors(rooms[i].Turn)) open.Add((i, door));
        }

        var max = options.MaxRooms[Math.Min(floor, options.MaxRooms.Length - 1)];
        for (var attempt = 0; attempt < options.Attempts && count < max && open.Count > 0; attempt++)
        {
            var pick = rng.NextInt(open.Count);
            var (from, door) = open[pick];
            open.RemoveAt(pick);
            var x = rooms[from].X + door.X;
            var z = rooms[from].Z + door.Z;
            if (linked.Contains((x, z, floor))) continue;
            if (!TryAttach(floor, x, z, Opposite(door.Side), rooms, templates, rng, options, out var placed, out var partner))
                continue;

            rooms.Add(placed);
            count++;
            var index = rooms.Count - 1;
            Link(links, linked, from, index, x, z, floor);
            foreach (var other in placed.Template.Room!.Doors(placed.Turn))
            {
                if (other == partner) continue;
                var ox = placed.X + other.X;
                var oz = placed.Z + other.Z;
                if (TryFindFacingDoor(rooms, index, floor, ox, oz, other.Side, out var facing))
                    Link(links, linked, facing, index, ox, oz, floor);
                else
                    open.Add((index, other));
            }
        }
    }

    // A template and turn with a door on the given side, placed so that door sits on wall cell (x, z), that fits
    private static bool TryAttach(int floor, int x, int z, RoomSide side, List<PlacedRoom> rooms,
        IReadOnlyList<StructureTemplate> templates, SplitMix64 rng, RoomLayoutOptions options, out PlacedRoom placed,
        out RoomDoor partner)
    {
        for (var tryIndex = 0; tryIndex < TriesPerDoor; tryIndex++)
        {
            var template = Pick(templates, rng);
            var turn = rng.NextInt(4);
            var doors = template.Room!.Doors(turn);
            var start = rng.NextInt(doors.Count);
            for (var i = 0; i < doors.Count; i++)
            {
                var door = doors[(start + i) % doors.Count];
                if (door.Side != side) continue;
                var candidate = new PlacedRoom(template, turn, x - door.X, z - door.Z, floor);
                if (!Fits(candidate, rooms, options)) continue;
                placed = candidate;
                partner = door;
                return true;
            }
        }

        placed = default;
        partner = default;
        return false;
    }

    // Starts a higher floor with a room whose inside covers every stair hole cell of a stair room below
    private static bool TrySeedFloor(int floor, List<PlacedRoom> rooms, IReadOnlyList<StructureTemplate> templates,
        SplitMix64 rng, RoomLayoutOptions options)
    {
        var stairRooms = rooms.FindAll(r => r.Floor == floor - 1 && r.Template.Room!.Stairs(r.Turn).Count > 0);
        if (stairRooms.Count == 0) return false;

        for (var attempt = 0; attempt < options.Attempts; attempt++)
        {
            var below = stairRooms[rng.NextInt(stairRooms.Count)];
            var stairs = below.Template.Room!.Stairs(below.Turn);
            var template = Pick(templates, rng);
            var size = template.Size;
            var candidate = new PlacedRoom(template, rng.NextInt(4), below.X + stairs[0].X - 1 - rng.NextInt(size - 2),
                below.Z + stairs[0].Z - 1 - rng.NextInt(size - 2), floor);
            if (!CoversStairs(candidate, below) || !Fits(candidate, rooms, options)) continue;
            rooms.Add(candidate);
            return true;
        }
        return false;
    }

    private static bool CoversStairs(PlacedRoom above, PlacedRoom below)
    {
        foreach (var (x, z) in below.Template.Room!.Stairs(below.Turn))
            if (!above.CoversInside(below.X + x, below.Z + z)) return false;
        return true;
    }

    // Inside the extent, overlapping no room of its floor, and (above the ground floor) standing wholly on rooms below
    private static bool Fits(PlacedRoom candidate, List<PlacedRoom> rooms, RoomLayoutOptions options)
    {
        var e = options.MaxExtent;
        if (candidate.X < -e || candidate.Z < -e || candidate.MaxX > e || candidate.MaxZ > e) return false;
        foreach (var room in rooms)
            if (room.Floor == candidate.Floor && room.Overlaps(candidate)) return false;
        if (candidate.Floor == 0) return true;

        for (var x = candidate.X; x <= candidate.MaxX; x++)
        for (var z = candidate.Z; z <= candidate.MaxZ; z++)
            if (!rooms.Exists(r => r.Floor == candidate.Floor - 1 && r.Covers(x, z))) return false;
        return true;
    }

    // Another room of the floor with a door on wall cell (x, z) facing the given side
    private static bool TryFindFacingDoor(List<PlacedRoom> rooms, int self, int floor, int x, int z, RoomSide side,
        out int facing)
    {
        var want = Opposite(side);
        for (var i = 0; i < rooms.Count; i++)
        {
            var room = rooms[i];
            if (i == self || room.Floor != floor || !room.Covers(x, z)) continue;
            foreach (var door in room.Template.Room!.Doors(room.Turn))
            {
                if (door.Side != want || room.X + door.X != x || room.Z + door.Z != z) continue;
                facing = i;
                return true;
            }
        }

        facing = -1;
        return false;
    }

    private static void Link(List<RoomLink> links, HashSet<(int X, int Z, int Floor)> linked, int a, int b, int x, int z,
        int floor)
    {
        links.Add(new RoomLink(a, b, x, z));
        linked.Add((x, z, floor));
    }

    // A stair room whose hole cells all lie under the inside of one room on the floor above opens that room's floor there
    private static HashSet<(int X, int Z, int Floor)> StairHoles(List<PlacedRoom> rooms)
    {
        var holes = new HashSet<(int X, int Z, int Floor)>();
        foreach (var room in rooms)
        {
            var stairs = room.Template.Room!.Stairs(room.Turn);
            if (stairs.Count == 0 || !rooms.Exists(r => r.Floor == room.Floor + 1 && CoversStairs(r, room))) continue;
            foreach (var (x, z) in stairs) holes.Add((room.X + x, room.Z + z, room.Floor + 1));
        }
        return holes;
    }

    private static RoomSide Opposite(RoomSide side) => side switch
    {
        RoomSide.North => RoomSide.South,
        RoomSide.South => RoomSide.North,
        RoomSide.West => RoomSide.East,
        _ => RoomSide.West
    };

    private static StructureTemplate Pick(IReadOnlyList<StructureTemplate> templates, SplitMix64 rng)
    {
        var total = 0f;
        foreach (var t in templates) total += t.Weight;
        var target = rng.NextFloat() * total;
        foreach (var t in templates)
        {
            target -= t.Weight;
            if (target < 0f) return t;
        }
        return templates[^1];
    }
}
