using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Simulation.Maps;

/// <summary>
/// The map items' rules over a player's <see cref="PlaceMarks"/>: a read marks the nearest place of its kind the player
/// has not marked yet (so each map in turn reveals the next one out), searched from worldgen the way <c>/locate</c>
/// searches (<see cref="StructureLocator"/>); a battle tower whose king fell is no longer a tower to find, and is forgotten
/// by everyone who marked it. A cold search can take tens of milliseconds (a volcano's site verdicts), so the world runs
/// it in the background: <see cref="SkipFor"/> snapshots on the main thread what the search must pass over, and
/// <see cref="TryFindNearest"/> touches nothing but worldgen. Runs where the seed is: singleplayer or the server, never a
/// client.
/// </summary>
public static class PlaceMarking
{
    /// <summary>
    /// The nearest <paramref name="place"/> to column (<paramref name="x"/>, <paramref name="z"/>) within its locate range
    /// (<see cref="MapPlaces.RangeBlocks"/>) whose column <paramref name="skip"/> does not report, and that an imported map
    /// in <paramref name="source"/> does not cover; false when there is none. Pure and thread-safe.
    /// </summary>
    public static bool TryFindNearest(MapPlace place, float x, float z, Func<int, int, bool> skip, IWorldSource? source,
        out StructureLocation found)
    {
        var ix = (int)MathF.Floor(x);
        var iz = (int)MathF.Floor(z);
        found = default;
        return place switch
        {
            MapPlace.Tower => StructureLocator.TryFindTower(ix, iz, WorldGenerationConfig.TowerLocateRings, out found, skip,
                source),
            MapPlace.Pyramid => StructureLocator.TryFindPyramid(ix, iz, PyramidConfig.LocateRings, out found, source, skip),
            MapPlace.LostGarden => StructureLocator.TryFindGarden(ix, iz, GardenConfig.LocateRings, out found, source, skip),
            MapPlace.Den => StructureLocator.TryFindDen(ix, iz, SpiderDenConfig.LocateRings, out found, source, skip),
            _ => StructureLocator.TryFindVolcano(ix, iz, WorldGenerationConfig.VolcanoLocateRings, out found, source, skip),
        };
    }

    /// <summary>
    /// What a search for <paramref name="place"/> passes over, snapshotted now (main thread) so the search may run
    /// elsewhere: the places in <paramref name="marks"/>, for a tower every one <paramref name="towers"/> records as
    /// conquered, and for a pyramid or a Lost Garden every one the player already came near (<paramref name="discovered"/>, marked at the
    /// same column), which is on their map already.
    /// </summary>
    public static Func<int, int, bool> SkipFor(MapPlace place, PlaceMarks marks, TowerManager? towers,
        DungeonMarks? discovered = null)
    {
        var skipped = new HashSet<(int, int)>(marks.Places);
        if (place == MapPlace.Tower && towers != null)
            foreach (var record in towers.Records.Where(r => r.BossDefeated))
                skipped.Add((record.CenterX, record.CenterZ));
        var dungeon = place switch
        {
            MapPlace.Pyramid => DungeonDiscovery.PyramidMark,
            MapPlace.LostGarden => DungeonDiscovery.GardenMark,
            _ => null,
        };
        if (dungeon != null && discovered != null)
            foreach (var mark in discovered.Items.Where(m => m.Dungeon == dungeon))
                skipped.Add((mark.X, mark.Z));
        return (cx, cz) => skipped.Contains((cx, cz));
    }

    /// <summary>
    /// Marks at once the nearest <paramref name="place"/> to (<paramref name="x"/>, <paramref name="z"/>) that
    /// <paramref name="marks"/> does not hold (nor, for a tower, <paramref name="towers"/> records as conquered); false,
    /// marking nothing, when there is none. The synchronous form of a map read, for callers that may wait on worldgen.
    /// </summary>
    public static bool TryMarkNearest(MapPlace place, PlaceMarks marks, float x, float z, TowerManager? towers,
        out StructureLocation found, IWorldSource? source = null)
    {
        if (!TryFindNearest(place, x, z, SkipFor(place, marks, towers), source, out found)) return false;
        marks.Add(found.X, found.Z);
        return true;
    }

    /// <summary>Forgets every marked tower <paramref name="towers"/> records as conquered (a player who was away when it
    /// fell); true when any was.</summary>
    public static bool ForgetConquered(PlaceMarks marks, TowerManager towers)
    {
        var changed = false;
        for (var i = marks.Count - 1; i >= 0; i--)
        {
            var (x, z) = marks.Places[i];
            if (towers.RecordAt(x, z)?.BossDefeated == true) changed |= marks.Remove(x, z);
        }
        return changed;
    }
}
