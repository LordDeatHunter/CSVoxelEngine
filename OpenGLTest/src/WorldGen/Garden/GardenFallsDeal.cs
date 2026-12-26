using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Hides a floor's key now and then: turns one of its key rooms, where the waterfall has the space, into a
/// <see cref="GardenRoomPurpose.Falls"/> room, whose key has to be restored first. The room keeps its key and its doorways,
/// so the deal of keys and gates (<see cref="GardenKeyDeal"/>) stands as it is. The petrified key lies where no key gate
/// nor puzzle has to be opened first (<see cref="Waterfall"/>), so it is never behind the gate it opens.
/// </summary>
internal static class GardenFallsDeal
{
    private const float FallsChance = 0.45f;
    private const ulong FallsSalt = 0x47464CUL;

    internal static void Deal(GardenSite site)
    {
        var rng = new SplitMix64(SplitMix64.Mix(site.Hash ^ FallsSalt));
        var sketch = GardenFurnisher.Prepare(site);
        var nothing = new HashSet<int>();
        for (var floor = 1; floor <= GardenLayout.UpperFloors; floor++)
        {
            if (rng.NextFloat() >= FallsChance) continue;
            var rooms = site.Layout.SpaceArray.Where(s => s.Floor == floor && s.Purpose == GardenRoomPurpose.Key).ToList();
            GardenRoomSketch.Shuffle(rooms, rng);
            var room = rooms.Find(r => GardenPuzzleKinds.Falls.Fits(GardenFurnisher.SketchOf(sketch, r, nothing)));
            room?.Purpose = GardenRoomPurpose.Falls;
        }
    }
}
