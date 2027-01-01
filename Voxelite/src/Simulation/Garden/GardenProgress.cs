using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// How far the world got in one Lost Garden, shared by everyone in it: the rooms that are finished, the small keys taken
/// out of them and the gates that were opened. What was finished, taken or opened once stays so. A finished room opens
/// the bud and thorn gates behind it by itself; a key gate opens for one of its floor's keys (<see cref="TryUnlock"/>),
/// a floor's symbol gate once all its rooms are finished (<see cref="TryOpenSymbolGate"/>), whatever the order they were
/// finished in. A client's copy only mirrors the server's (<see cref="ReadNet"/>). Pure rules, no world; main thread only.
/// </summary>
public sealed class GardenProgress : IGardenRooms
{
    private readonly GardenLayout _layout;
    // One bit a space, or a link, by its index
    private ulong _finished;
    private ulong _taken;
    private ulong _opened;

    internal GardenProgress(GardenLayout layout)
    {
        if (layout.Spaces.Count > 64 || layout.Links.Count > 64)
            throw new ArgumentException("A garden's progress holds at most 64 spaces and doorways.", nameof(layout));
        _layout = layout;
    }

    /// <summary>Raised with the space's index when a room is finished, on the authoritative side only.</summary>
    public event Action<int>? RoomFinished;

    /// <summary>Raised with the link's index when a gate starts to open, on the authoritative side only.</summary>
    internal event Action<int>? GateOpened;

    /// <summary>Whether the room at <paramref name="spaceIndex"/> is finished.</summary>
    public bool IsFinished(int spaceIndex) => Has(_finished, spaceIndex);

    /// <summary>Whether the gate at <paramref name="linkIndex"/> has opened, or is opening.</summary>
    public bool HasOpened(int linkIndex) => Has(_opened, linkIndex);

    /// <summary>
    /// Finishes the room at <paramref name="spaceIndex"/> and opens the bud and thorn gates behind it. A second call, or
    /// one for a space that is no room, does nothing. Authoritative side only.
    /// </summary>
    public void FinishRoom(int spaceIndex)
    {
        if ((uint)spaceIndex >= (uint)_layout.Spaces.Count || _layout.Spaces[spaceIndex].Kind != GardenSpaceKind.Room
            || IsFinished(spaceIndex))
            return;
        _finished |= 1UL << spaceIndex;
        foreach (var link in _layout.LinkArray)
            if (link.A == spaceIndex && link.Kind is GardenGateKind.Puzzle or GardenGateKind.Fight)
                Open(link.Index);
        RoomFinished?.Invoke(spaceIndex);
    }

    /// <summary>Whether a small key floats in the space, waiting to be taken: a key room's from the start, another
    /// room's once it is finished. It waits for as long as nobody takes it.</summary>
    public bool IsKeyWaiting(int spaceIndex) =>
        _layout.Spaces[spaceIndex] is { GivesKey: true } space && !Has(_taken, spaceIndex)
        && (space.Purpose == GardenRoomPurpose.Key || IsFinished(spaceIndex));

    /// <summary>Puts the space's waiting key on its floor's ring, which finishes a key room; false when none waits there.
    /// Authoritative side only.</summary>
    internal bool TryTakeKey(int spaceIndex)
    {
        if (!IsKeyWaiting(spaceIndex)) return false;
        _taken |= 1UL << spaceIndex;
        if (_layout.Spaces[spaceIndex].Purpose == GardenRoomPurpose.Key) FinishRoom(spaceIndex);
        return true;
    }

    /// <summary>The small keys on the ring of <paramref name="floor"/>: those taken there less those spent on its key
    /// gates.</summary>
    public int KeysOn(int floor)
    {
        var keys = 0;
        foreach (var space in _layout.SpaceArray)
            if (space.Floor == floor && Has(_taken, space.Index)) keys++;
        foreach (var link in _layout.LinkArray)
            if (link.Kind == GardenGateKind.Key && FloorOf(link) == floor && HasOpened(link.Index)) keys--;
        return Math.Max(0, keys);
    }

    /// <summary>Spends one of its floor's keys on the key gate at <paramref name="linkIndex"/>; false without one, for
    /// another gate or an open one. Authoritative side only.</summary>
    internal bool TryUnlock(int linkIndex)
    {
        var link = _layout.Links[linkIndex];
        if (link.Kind != GardenGateKind.Key || HasOpened(linkIndex) || KeysOn(FloorOf(link)) == 0) return false;
        Open(linkIndex);
        return true;
    }

    /// <summary>The rooms of <paramref name="floor"/> that are finished, and how many it has.</summary>
    public (int Finished, int Total) RoomsOn(int floor)
    {
        int finished = 0, total = 0;
        foreach (var space in _layout.SpaceArray)
        {
            if (space.Kind != GardenSpaceKind.Room || space.Floor != floor) continue;
            total++;
            if (IsFinished(space.Index)) finished++;
        }
        return (finished, total);
    }

    /// <summary>Whether every room of the upper floor <paramref name="floor"/> is finished.</summary>
    public bool IsFloorFinished(int floor)
    {
        var (finished, total) = RoomsOn(floor);
        return total > 0 && finished == total;
    }

    /// <summary>Opens the symbol gate over the way down from <paramref name="floor"/>; false while a room of it is
    /// unfinished, or once it is open. Authoritative side only.</summary>
    internal bool TryOpenSymbolGate(int floor)
    {
        var gate = _layout.SymbolGateOf(floor);
        if (!IsFloorFinished(floor) || HasOpened(gate.Index)) return false;
        Open(gate.Index);
        return true;
    }

    /// <summary>The conquest: every room is finished, every key taken and every gate that still stood opens. No room
    /// raises <see cref="RoomFinished"/> for it. Authoritative side only.</summary>
    internal void FinishAll()
    {
        foreach (var space in _layout.SpaceArray)
        {
            if (space.Kind != GardenSpaceKind.Room) continue;
            _finished |= 1UL << space.Index;
            if (space.GivesKey) _taken |= 1UL << space.Index;
        }
        foreach (var link in _layout.LinkArray)
            if (link.Kind != GardenGateKind.Open && !HasOpened(link.Index))
                Open(link.Index);
    }

    /// <summary>Finishes every room of the upper floor <paramref name="floor"/>, takes its keys and opens its gates, the way
    /// down included, raising nothing: for a save whose floor was dealt otherwise (<see cref="GardenDealUpgrade"/>).</summary>
    internal void FinishFloor(int floor)
    {
        foreach (var space in _layout.SpaceArray)
        {
            if (space.Kind != GardenSpaceKind.Room || space.Floor != floor) continue;
            _finished |= 1UL << space.Index;
            if (space.GivesKey) _taken |= 1UL << space.Index;
        }
        foreach (var link in _layout.LinkArray)
            if (link.Kind != GardenGateKind.Open && FloorOf(link) == floor) _opened |= 1UL << link.Index;
    }

    /// <summary>Whether <paramref name="floor"/> has a finished room, a taken key or an opened gate.</summary>
    internal bool IsStartedOn(int floor)
    {
        foreach (var space in _layout.SpaceArray)
            if (space.Floor == floor && (IsFinished(space.Index) || Has(_taken, space.Index))) return true;
        foreach (var link in _layout.LinkArray)
            if (FloorOf(link) == floor && HasOpened(link.Index)) return true;
        return false;
    }

    /// <summary>Whether anything happened here yet: an untouched garden needs no save.</summary>
    internal bool IsStarted => (_finished | _taken | _opened) != 0;

    /// <summary>The indices of the finished rooms, of the rooms whose key was taken and of the opened gates, as a save
    /// keeps them.</summary>
    internal (int[] Rooms, int[] Keys, int[] Gates) Capture() => (IndicesOf(_finished), IndicesOf(_taken), IndicesOf(_opened));

    /// <summary>Puts back what <see cref="Capture"/> took, raising nothing. An index naming no room, no key's room or no
    /// gate is dropped.</summary>
    internal void Restore(int[]? rooms, int[]? keys, int[]? gates) => Set(MaskOf(rooms), MaskOf(keys), MaskOf(gates));

    /// <summary>Writes the progress to the garden's entry of the station frame.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        WriteMask(writer, _finished);
        WriteMask(writer, _taken);
        WriteMask(writer, _opened);
    }

    /// <summary>Reads what <see cref="WriteNet"/> wrote into a client's copy. A bit naming no room, no key's room or no gate
    /// of the layout is refused as malformed.</summary>
    internal void ReadNet(PacketReader reader)
    {
        ulong finished = ReadMask(reader), taken = ReadMask(reader), opened = ReadMask(reader);
        Set(finished, taken, opened);
        if (_finished != finished || _taken != taken || _opened != opened)
            throw new InvalidDataException("garden progress in a space or a gate the garden does not have");
    }

    private void Open(int linkIndex)
    {
        if (HasOpened(linkIndex)) return;
        _opened |= 1UL << linkIndex;
        GateOpened?.Invoke(linkIndex);
    }

    private int FloorOf(GardenLink link) => _layout.Spaces[link.A].Floor;

    // Keeps only what the layout has
    private void Set(ulong finished, ulong taken, ulong opened)
    {
        ulong rooms = 0, givers = 0, gates = 0;
        foreach (var space in _layout.SpaceArray)
        {
            if (space.Kind != GardenSpaceKind.Room) continue;
            rooms |= 1UL << space.Index;
            if (space.GivesKey) givers |= 1UL << space.Index;
        }
        foreach (var link in _layout.LinkArray)
            if (link.Kind != GardenGateKind.Open) gates |= 1UL << link.Index;
        _finished = finished & rooms;
        _taken = taken & givers;
        _opened = opened & gates;
    }

    private static bool Has(ulong mask, int index) => (uint)index < 64 && (mask >> index & 1) != 0;

    private static int[] IndicesOf(ulong mask)
    {
        var indices = new int[BitOperations.PopCount(mask)];
        for (var i = 0; mask != 0; mask &= mask - 1) indices[i++] = BitOperations.TrailingZeroCount(mask);
        return indices;
    }

    private static ulong MaskOf(IEnumerable<int>? indices)
    {
        ulong mask = 0;
        foreach (var index in indices ?? [])
            if (index is >= 0 and < 64) mask |= 1UL << index;
        return mask;
    }

    private static void WriteMask(PacketWriter writer, ulong mask)
    {
        writer.Write((int)(mask >> 32));
        writer.Write((int)mask);
    }

    private static ulong ReadMask(PacketReader reader) => (ulong)(uint)reader.ReadInt() << 32 | (uint)reader.ReadInt();
}
