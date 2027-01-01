using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Deals an upper floor's rooms their purposes, gates and keys. A room behind a puzzle or a fight opens when that is done;
/// any other may stand open or take a small key. A floor hands out exactly as many keys as it has key gates: its key rooms'
/// and now and then one of a puzzle or a fight. The keys are one shared ring and any of them opens any lock, so a set of
/// doorways is only locked when no order of spending the keys can strand the players (<see cref="IsSolvable"/>); purposes
/// that leave no such set are dealt again.
/// </summary>
internal static class GardenKeyDeal
{
    // The share of the floors where a puzzle or a fight hands out a key too, for one more gate
    private const float ExtraKeyChance = 0.35f;
    private const int DealTries = 32;

    /// <summary>Deals the floor whose spaces and links start at <paramref name="firstSpace"/> and
    /// <paramref name="firstLink"/>; false when its doorways suit no deal.</summary>
    internal static bool TryDeal(List<GardenSpace> spaces, List<GardenLink> links, int firstSpace, int firstLink, SplitMix64 rng)
    {
        var rooms = spaces.FindAll(s => s.Index >= firstSpace && s.Kind == GardenSpaceKind.Room);

        // Per room: the room before it (-1 for a hall or the hub) and its doorway
        var parents = new int[rooms.Count];
        var doors = new int[rooms.Count];
        for (var i = 0; i < rooms.Count; i++)
        {
            doors[i] = links.FindIndex(firstLink, l => l.B == rooms[i].Index);
            parents[i] = rooms.FindIndex(r => r.Index == links[doors[i]].A);
        }

        for (var attempt = 0; attempt < DealTries; attempt++)
        {
            DealPurposes(rooms, rng);
            var gates = Array.ConvertAll(parents, p => p < 0 ? GardenGateKind.Open : GateBehind(rooms[p].Purpose));
            if (!TryLock(rooms, parents, gates, rng, out var locked, out var gives)) continue;
            for (var i = 0; i < rooms.Count; i++)
            {
                rooms[i].GivesKey = gives[i];
                links[doors[i]] = links[doors[i]] with { Kind = locked[i] ? GardenGateKind.Key : gates[i] };
            }
            return true;
        }
        return false;
    }

    // The rooms that give a key and as many doorways to lock, one more of both where the floor is to have it and can
    private static bool TryLock(List<GardenSpace> rooms, int[] parents, GardenGateKind[] gates, SplitMix64 rng,
        out bool[] locked, out bool[] gives)
    {
        gives = [.. rooms.Select(r => r.Purpose == GardenRoomPurpose.Key)];
        if (rng.NextFloat() < ExtraKeyChance)
        {
            var others = Enumerable.Range(0, rooms.Count)
                .Where(i => rooms[i].Purpose is GardenRoomPurpose.Puzzle or GardenRoomPurpose.Fight).ToList();
            GardenRoomSketch.Shuffle(others, rng);
            foreach (var giver in others)
            {
                gives[giver] = true;
                if (TryLock(parents, gates, gives, rng, out locked)) return true;
                gives[giver] = false;
            }
        }
        return TryLock(parents, gates, gives, rng, out locked);
    }

    // Any set of the doorways no puzzle or fight opens, as many as there are keys, that can strand nobody
    private static bool TryLock(int[] parents, GardenGateKind[] gates, bool[] gives, SplitMix64 rng, out bool[] locked)
    {
        var keys = gives.Count(g => g);
        var lockable = 0u;
        for (var i = 0; i < gates.Length; i++)
            if (gates[i] == GardenGateKind.Open) lockable |= 1u << i;
        var sets = new List<uint>();
        for (var set = 1u; set < 1u << gates.Length; set++)
            if ((set & ~lockable) == 0 && BitOperations.PopCount(set) == keys) sets.Add(set);
        GardenRoomSketch.Shuffle(sets, rng);
        foreach (var set in sets)
        {
            locked = [.. gates.Select((_, i) => (set >> i & 1) != 0)];
            if (IsSolvable(parents, locked, gives)) return true;
        }
        locked = [];
        return false;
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
