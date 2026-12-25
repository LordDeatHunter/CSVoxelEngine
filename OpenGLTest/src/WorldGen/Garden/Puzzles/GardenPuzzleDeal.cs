using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// Which kind of puzzle (<see cref="GardenPuzzleKinds.All"/>) each puzzle room of a garden holds, both floors together: as
/// many different kinds as the rooms allow, so none comes twice while another would do anywhere. The climb room goes to the
/// kind made for it (<see cref="IGardenPuzzle.TakesTallRoom"/>). A pure function of the rooms and the garden's hash.
/// </summary>
internal static class GardenPuzzleDeal
{
    private const ulong DealSalt = 0x47504BUL;

    internal static List<(IGardenPuzzle Kind, GardenSpace Room)> Deal(List<GardenRoomSketch> rooms, ulong hash)
    {
        var rng = new SplitMix64(SplitMix64.Mix(hash ^ DealSalt));
        // Each room's kinds in the order it would like them
        var likes = rooms.ConvertAll(room =>
        {
            var kinds = GardenPuzzleKinds.All.Where(k => k.Fits(room)).ToList();
            if (room.Room.IsTall && kinds.Find(k => k.TakesTallRoom) is { } climb) return new List<IGardenPuzzle> { climb };
            GardenRoomSketch.Shuffle(kinds, rng);
            return kinds;
        });

        // A room whose kinds are all taken asks each holder for another of its own, and that one the next (augmenting paths)
        var holders = new Dictionary<IGardenPuzzle, int>();
        for (var room = 0; room < rooms.Count; room++) TryTake(likes, room, holders, []);

        var dealt = new IGardenPuzzle?[rooms.Count];
        foreach (var (kind, room) in holders) dealt[room] = kind;
        for (var room = 0; room < rooms.Count; room++) dealt[room] ??= Again(rooms, likes, dealt, room);
        return rooms.Select((room, i) => (dealt[i]!, room.Room)).ToList();
    }

    private static bool TryTake(List<List<IGardenPuzzle>> likes, int room, Dictionary<IGardenPuzzle, int> holders,
        HashSet<IGardenPuzzle> asked)
    {
        foreach (var kind in likes[room])
        {
            if (!asked.Add(kind)) continue;
            if (holders.TryGetValue(kind, out var holder) && !TryTake(likes, holder, holders, asked)) continue;
            holders[kind] = room;
            return true;
        }
        return false;
    }

    // The kind a room holds for which none is left: the rarest so far, above all on its own floor
    private static IGardenPuzzle Again(List<GardenRoomSketch> rooms, List<List<IGardenPuzzle>> likes, IGardenPuzzle?[] dealt, int room)
    {
        var floor = rooms[room].Room.Floor;
        int OnFloor(IGardenPuzzle kind) => dealt.Where((d, i) => d == kind && rooms[i].Room.Floor == floor).Count();
        return likes[room].Where(k => !k.IsOncePerFloor || OnFloor(k) == 0)
            .OrderBy(k => OnFloor(k)).ThenBy(k => dealt.Count(d => d == k)).First();
    }
}
