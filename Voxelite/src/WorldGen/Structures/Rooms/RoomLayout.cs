using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Rooms;

/// <summary>
/// Rooms of one set joined through their doors (<see cref="RoomLayoutBuilder"/>), on one or more floors, in layout
/// coordinates: columns around the origin, rows up from the ground floor's floor layer. Floor k's rooms stand on row
/// <c>k * (FloorHeight - 1)</c>, so a floor's floor layer is the ceiling of the floor below. <see cref="CellAt"/> is the one
/// cell rule: the covering room's template cell, with every linked door opened (the set's
/// <see cref="RoomSpec.DoorWidth"/> wall cells centered on it, <see cref="RoomSpec.DoorHeight"/> over its floor) and every
/// stair hole cut through the floor of the room over a stair cell. Immutable and safe to share between threads.
/// </summary>
public sealed class RoomLayout
{
    private readonly PlacedRoom[][] _byFloor;
    private readonly HashSet<(int X, int Z, int Floor)> _doors;
    private readonly HashSet<(int X, int Z, int Floor)> _holes;

    internal RoomLayout(int floorHeight, List<PlacedRoom> rooms, List<RoomLink> links,
        HashSet<(int X, int Z, int Floor)> holes)
    {
        FloorHeight = floorHeight;
        Rooms = rooms.ToArray();
        Links = links.ToArray();
        _holes = holes;
        var spec = Rooms[0].Template.Room!;
        DoorHeight = spec.DoorHeight;
        _doors = [];
        foreach (var link in links) OpenDoor(Rooms[link.A], link, spec.DoorWidth / 2);

        var floors = 0;
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        foreach (var room in Rooms)
        {
            floors = Math.Max(floors, room.Floor + 1);
            MinX = Math.Min(MinX, room.X);
            MinZ = Math.Min(MinZ, room.Z);
            MaxX = Math.Max(MaxX, room.MaxX);
            MaxZ = Math.Max(MaxZ, room.MaxZ);
        }

        Floors = floors;
        _byFloor = new PlacedRoom[floors][];
        for (var k = 0; k < floors; k++)
        {
            var floor = k;
            _byFloor[k] = rooms.FindAll(r => r.Floor == floor).ToArray();
        }
    }

    // A door's cells: its own and those beside it along the wall line of the room it was opened from
    private void OpenDoor(PlacedRoom room, RoomLink link, int reach)
    {
        var alongX = link.Z == room.Z || link.Z == room.MaxZ;
        for (var o = -reach; o <= reach; o++)
            _doors.Add(alongX ? (link.X + o, link.Z, room.Floor) : (link.X, link.Z + o, room.Floor));
    }

    /// <summary>How many cells over its floor a linked door opens (the set's <see cref="RoomSpec.DoorHeight"/>).</summary>
    public int DoorHeight { get; }

    /// <summary>The set's room height in layers, floor and ceiling included.</summary>
    public int FloorHeight { get; }

    /// <summary>How many floors the layout holds (at least one).</summary>
    public int Floors { get; }

    /// <summary>Rows from the ground floor's floor to the top floor's ceiling, both included.</summary>
    public int Height => Floors * (FloorHeight - 1) + 1;

    /// <summary>Every room, the ground floor's first room first.</summary>
    public IReadOnlyList<PlacedRoom> Rooms { get; }

    /// <summary>Every opened door: the two rooms (indices into <see cref="Rooms"/>) and the shared wall cell.</summary>
    public IReadOnlyList<RoomLink> Links { get; }

    /// <summary>The footprint's bounds in layout columns, inclusive.</summary>
    public int MinX { get; }

    /// <inheritdoc cref="MinX"/>
    public int MaxX { get; }

    /// <inheritdoc cref="MinX"/>
    public int MinZ { get; }

    /// <inheritdoc cref="MinX"/>
    public int MaxZ { get; }

    /// <summary>The row floor <paramref name="floor"/>'s rooms stand on.</summary>
    public int FloorRow(int floor) => floor * (FloorHeight - 1);

    /// <summary>The first room of <paramref name="floor"/> covering layout column (x, z), or null.</summary>
    public PlacedRoom? RoomAt(int floor, int x, int z)
    {
        if ((uint)floor >= (uint)Floors) return null;
        foreach (var room in _byFloor[floor])
            if (room.Covers(x, z)) return room;
        return null;
    }

    /// <summary>Whether floor <paramref name="floor"/>'s floor layer is cut open at column (x, z) over a stair cell.</summary>
    public bool IsStairHole(int x, int z, int floor) => _holes.Contains((x, z, floor));

    /// <summary>The cell at layout column (x, z) and row y: <see cref="StructureCell.None"/> where no room writes, else a
    /// packed <see cref="StructureCell"/>.</summary>
    public int CellAt(int x, int y, int z)
    {
        if (y < 0 || y >= Height || x < MinX || x > MaxX || z < MinZ || z > MaxZ) return StructureCell.None;
        var floor = Math.Min(y / (FloorHeight - 1), Floors - 1);
        var row = y - FloorRow(floor);

        // A shared layer is the upper room's floor where one stands, else the lower room's ceiling
        if (row == 0 && floor > 0)
        {
            var upper = RoomCell(floor, 0, x, z);
            return upper != StructureCell.None ? upper : RoomCell(floor - 1, FloorHeight - 1, x, z);
        }
        return RoomCell(floor, row, x, z);
    }

    private int RoomCell(int floor, int row, int x, int z)
    {
        if (RoomAt(floor, x, z) is not { } room) return StructureCell.None;
        if (row == 0 && _holes.Contains((x, z, floor))) return StructureCell.Pack(BlockType.Air, 0);
        if (row >= 1 && row <= DoorHeight && _doors.Contains((x, z, floor))) return StructureCell.Pack(BlockType.Air, 0);
        return room.Template.CellAt(room.Turn, x - room.X, row, z - room.Z);
    }
}
