using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Simulation.Caves;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>Every dungeon's reader: what the strip tells a player standing at a point, or null outside them all. No two
/// dungeons share a cell, so the first that knows the point answers. Authoritative side only; main thread only.</summary>
internal sealed class DungeonReadouts(IReadOnlyList<IDungeonReader> readers)
{
    /// <summary>The readers of a world's dungeons; <paramref name="caveMobs"/> stand the volcanoes' garrisons, null in a
    /// world without any.</summary>
    internal static DungeonReadouts Of(World world, CaveMobManager? caveMobs)
    {
        var cells = new DungeonCells(world.GetChunkManager(), world.Stations.Chests);
        var readers = new List<IDungeonReader>
        {
            new TowerReader(world.Landmarks.Towers),
            new PyramidReader(world.Landmarks.Pyramids, () => world.Populations.CaveMobs),
            new GardenReader(world.Landmarks.Gardens, () => world.Populations.GardenBosses),
            new VolcanoReader(() => world.Populations.CaveMobs, (site, floor) => caveMobs?.IsGarrisonRoused(site, floor) == true, cells),
            new RoomDungeonReader(cells, eye => world.Director.KnowsSitesAt(eye)),
        };
        if (world.Landmarks.Dens is { } dens) readers.Add(new DenReader(dens, cells, () => world.Clock.LightingTime));
        if (world.Landmarks.Igloos is { } igloos) readers.Add(new IglooReader(igloos, () => world.Clock.LightingTime));
        return new DungeonReadouts(readers);
    }

    /// <inheritdoc cref="IDungeonReader.Read"/>
    internal DungeonReadout? Read(Vector3 eye, DungeonReadout? last)
    {
        foreach (var reader in readers)
            if (reader.Read(eye, last) is { } readout) return readout;
        return null;
    }
}
