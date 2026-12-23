using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// A pyramid's dungeon, built once per site by <see cref="PyramidLayoutBuilder"/>: its rooms, the links joining them and the
/// main path, the one way from the entry hall to the burial chamber. Pure and immutable once built.
/// </summary>
public sealed class PyramidLayout
{
    internal PyramidLayout(List<PyramidRoom> rooms, List<PyramidLink> links, List<int> mainPath)
    {
        RoomArray = rooms.ToArray();
        LinkArray = links.ToArray();
        Rooms = RoomArray;
        Links = LinkArray;
        MainPath = mainPath;
        foreach (var room in rooms)
        {
            if (room.Kind == PyramidRoomKind.Entry) EntryRoom = room;
            else if (room.Kind == PyramidRoomKind.BurialChamber) Chamber = room;
            else if (room.Kind == PyramidRoomKind.Treasury) Treasury = room;
            else if (room.Kind == PyramidRoomKind.Antechamber) Antechamber = room;
        }
    }

    public IReadOnlyList<PyramidRoom> Rooms { get; }
    public IReadOnlyList<PyramidLink> Links { get; }

    // The same rooms and links as arrays, so the per-cell lookups walk them without an enumerator
    internal PyramidRoom[] RoomArray { get; }
    internal PyramidLink[] LinkArray { get; }

    /// <summary>The rooms (indices) of the way from the entry hall to the burial chamber, in walking order.</summary>
    public IReadOnlyList<int> MainPath { get; }

    public PyramidRoom EntryRoom { get; } = null!;
    public PyramidRoom Antechamber { get; } = null!;
    public PyramidRoom Chamber { get; } = null!;
    public PyramidRoom Treasury { get; } = null!;

    /// <summary>How many rooms are of <paramref name="kind"/>.</summary>
    public int Count(PyramidRoomKind kind)
    {
        var n = 0;
        foreach (var room in Rooms)
            if (room.Kind == kind) n++;
        return n;
    }
}
