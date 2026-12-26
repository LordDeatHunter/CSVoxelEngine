using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// Which mobs wait in a garden's rooms before anybody comes, a pure function of the site's hash and the room. A key room is
/// guarded by any of the five kinds, a puzzle or waterfall room by one or two of the small ones, which leave the puzzle readable: no
/// statue that might be one of its pieces, and only spores where things are counted. Quiet rooms, fight rooms, which send
/// their own (<see cref="GardenWaves"/>), and the two puzzles that are walked over a drop have none.
/// </summary>
internal static class GardenGarrison
{
    private const int GarrisonSalt = 0x4741;

    private static readonly string[] KeyGuards =
        [GardenWaves.WokenStatue, GardenWaves.Thornling, GardenWaves.MossBoar, GardenWaves.SpitterBloom, GardenWaves.DriftSpore];
    private static readonly string[] PuzzleGuards = [GardenWaves.Thornling, GardenWaves.SpitterBloom, GardenWaves.DriftSpore];

    /// <summary>The entity names of the mobs of <paramref name="room"/>; empty for a room without any.</summary>
    internal static string[] MobsOf(GardenSite site, GardenSpace room)
    {
        var rng = new SplitMix64(SplitMix64.Mix(site.Hash + (ulong)(GarrisonSalt + room.Index)));
        switch (room.Purpose)
        {
            case GardenRoomPurpose.Key:
                return Draw(ref rng, KeyGuards, GardenPlayConfig.KeyGarrisonMin, GardenPlayConfig.KeyGarrisonMax);
            case GardenRoomPurpose.Puzzle or GardenRoomPurpose.Falls:
                var guards = site.Furniture.PuzzleOf(room.Index)?.Kind switch
                {
                    SafePath or TallClimb => [],
                    CountingDials => [GardenWaves.DriftSpore],
                    _ => PuzzleGuards,
                };
                return Draw(ref rng, guards, GardenPlayConfig.PuzzleGarrisonMin, GardenPlayConfig.PuzzleGarrisonMax);
            default:
                return [];
        }
    }

    private static string[] Draw(ref SplitMix64 rng, string[] kinds, int min, int max)
    {
        if (kinds.Length == 0) return [];
        var mobs = new string[min + rng.NextInt(max - min + 1)];
        for (var i = 0; i < mobs.Length; i++) mobs[i] = kinds[rng.NextInt(kinds.Length)];
        return mobs;
    }
}
