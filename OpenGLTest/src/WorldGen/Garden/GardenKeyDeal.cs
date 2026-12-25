using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Deals an upper floor's rooms their purposes, gates and keys. A room behind a puzzle or a fight opens when that is done;
/// any other may stand open or take a small key. The keys are one shared ring and any of them opens any lock, so the deal
/// is only accepted when no order of spending them can strand the players (<see cref="IsSolvable"/>): while some order can,
/// one more puzzle or fight that no lock hides hands out a key, and when none is left the last lock comes off.
/// </summary>
internal static class GardenKeyDeal
{
    private const float LockChance = 0.45f;

    /// <summary>Deals the floor whose spaces and links start at <paramref name="firstSpace"/> and
    /// <paramref name="firstLink"/>.</summary>
    internal static void Deal(List<GardenSpace> spaces, List<GardenLink> links, int firstSpace, int firstLink, SplitMix64 rng)
    {
        var rooms = spaces.FindAll(s => s.Index >= firstSpace && s.Kind == GardenSpaceKind.Room);
        DealPurposes(rooms, rng);

        // Per room: the room before it (-1 for a hall or the hub) and its doorway
        var parents = new int[rooms.Count];
        var doors = new int[rooms.Count];
        for (var i = 0; i < rooms.Count; i++)
        {
            doors[i] = links.FindIndex(firstLink, l => l.B == rooms[i].Index);
            parents[i] = rooms.FindIndex(r => r.Index == links[doors[i]].A);
        }

        var locked = new bool[rooms.Count];
        var gives = new bool[rooms.Count];
        for (var i = 0; i < rooms.Count; i++)
        {
            gives[i] = rooms[i].Purpose == GardenRoomPurpose.Key;
            var kind = GateBehind(parents[i] < 0 ? GardenRoomPurpose.None : rooms[parents[i]].Purpose);
            locked[i] = kind == GardenGateKind.Open && rng.NextFloat() < LockChance;
            links[doors[i]] = links[doors[i]] with { Kind = locked[i] ? GardenGateKind.Key : kind };
        }
        // At least one lock a floor: the last room that is not behind a puzzle or a fight
        if (Array.IndexOf(locked, true) < 0)
        {
            var last = Array.FindLastIndex(doors, d => links[d].Kind == GardenGateKind.Open);
            if (last >= 0) locked[last] = true;
        }

        while (!IsSolvable(parents, locked, gives))
        {
            var giver = -1;
            for (var i = 0; i < rooms.Count && giver < 0; i++)
                if (!gives[i] && rooms[i].Purpose != GardenRoomPurpose.Rest && !IsBehindLock(i, parents, locked)) giver = i;
            if (giver >= 0) gives[giver] = true;
            else locked[Array.LastIndexOf(locked, true)] = false;
        }

        for (var i = 0; i < rooms.Count; i++)
        {
            rooms[i].GivesKey = gives[i];
            var door = links[doors[i]];
            if (door.Kind is GardenGateKind.Key or GardenGateKind.Open)
                links[doors[i]] = door with { Kind = locked[i] ? GardenGateKind.Key : GardenGateKind.Open };
        }
    }

    // Every floor has a puzzle, a fight and a key room, the rest a mix with at most one quiet room; the climb room is
    // always a puzzle
    private static void DealPurposes(List<GardenSpace> rooms, SplitMix64 rng)
    {
        var bag = new List<GardenRoomPurpose> { GardenRoomPurpose.Puzzle, GardenRoomPurpose.Fight, GardenRoomPurpose.Key };
        while (bag.Count < rooms.Count)
        {
            var roll = rng.NextInt(10);
            bag.Add(roll < 4 ? GardenRoomPurpose.Puzzle
                : roll < 8 ? GardenRoomPurpose.Fight
                : roll == 8 || bag.Contains(GardenRoomPurpose.Rest) ? GardenRoomPurpose.Key
                : GardenRoomPurpose.Rest);
        }
        for (var i = bag.Count - 1; i > 0; i--)
        {
            var j = rng.NextInt(i + 1);
            (bag[i], bag[j]) = (bag[j], bag[i]);
        }
        var tall = rooms.FindIndex(r => r.IsTall);
        if (tall >= 0)
        {
            var puzzle = bag.IndexOf(GardenRoomPurpose.Puzzle);
            (bag[tall], bag[puzzle]) = (bag[puzzle], bag[tall]);
        }
        for (var i = 0; i < rooms.Count; i++) rooms[i].Purpose = bag[i];
    }

    private static GardenGateKind GateBehind(GardenRoomPurpose purpose) => purpose switch
    {
        GardenRoomPurpose.Puzzle => GardenGateKind.Puzzle,
        GardenRoomPurpose.Fight => GardenGateKind.Fight,
        _ => GardenGateKind.Open,
    };

    private static bool IsBehindLock(int room, int[] parents, bool[] locked)
    {
        for (var i = room; i >= 0; i = parents[i])
            if (locked[i]) return true;
        return false;
    }

    /// <summary>Whether every room can be finished in whatever order the keys are spent: from any set of opened locks the
    /// players hold a key as long as a lock they can reach is still shut. Rooms are named by index;
    /// <paramref name="parents"/> is the room before each (-1 for none), always a lower index.</summary>
    internal static bool IsSolvable(int[] parents, bool[] locked, bool[] gives) => IsSolvable(parents, locked, gives, 0);

    private static bool IsSolvable(int[] parents, bool[] locked, bool[] gives, uint opened)
    {
        uint reached = 0;
        var keys = -BitOperations.PopCount(opened);
        for (var i = 0; i < parents.Length; i++)
        {
            if (parents[i] >= 0 && (reached >> parents[i] & 1) == 0) continue;
            if (locked[i] && (opened >> i & 1) == 0) continue;
            reached |= 1u << i;
            if (gives[i]) keys++;
        }

        for (var i = 0; i < parents.Length; i++)
        {
            if (!locked[i] || (opened >> i & 1) != 0) continue;
            if (parents[i] >= 0 && (reached >> parents[i] & 1) == 0) continue;
            if (keys <= 0 || !IsSolvable(parents, locked, gives, opened | 1u << i)) return false;
        }
        return true;
    }
}
