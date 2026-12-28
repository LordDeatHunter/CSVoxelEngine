using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation;

/// <summary>
/// The giant centipedes and dragonflies of the insects' home (<see cref="InsectHome"/>): most underground wildlife turns
/// round a player there are theirs, on any floor no lamp lights, while few of the kind are near. The few giant spiders
/// there are the cave mobs' (<c>CaveMobManager</c>), and the wasps come out of their nests
/// (<see cref="Nests.WaspNests"/>). GL-free.
/// </summary>
internal static class InsectSpawns
{
    private static readonly CaveSpawnSearch Search = new(
        WaspConfig.HomeSpawnMinRadiusBlocks, WaspConfig.HomeSpawnMaxRadiusBlocks, WaspConfig.HomeSpawnTries,
        WildlifeConfig.RatSpawnSearchHalfHeight, WildlifeConfig.RatSpawnScanDepth, MaxSkyLight: 15,
        MobConfig.MobSpawnBlockLightLimit, CaveSpawnRules.AllBiomes);

    /// <summary>One turn round <paramref name="target"/>: the kind and the floor it may stand on or fly over, or null when
    /// the turn is somebody else's or found no room among <paramref name="animals"/>.</summary>
    internal static (WildlifeKind Kind, int X, int GroundY, int Z)? TakeTurn(ChunkManager chunks, IMobTarget target,
        IReadOnlyList<Animal> animals)
    {
        var (ex, ey, ez) = target.Eye.BlockCell();
        if (!InsectHome.Contains(ex, ey, ez) || Random.Shared.NextSingle() >= WaspConfig.HomeSpawnChance) return null;
        if (!MobSpawner.TryFindCaveSpawn(chunks, SpawnOrigin.Of(target), Search, null, out var x, out var groundY, out var z, out _)
            || !InsectHome.Contains(x, groundY + 1, z))
            return null;

        var kind = Random.Shared.NextSingle() < WaspConfig.HomeCentipedeShare ? WildlifeKind.Centipede : WildlifeKind.Dragonfly;
        return HasRoom(animals, kind, new Vector3(x, groundY, z)) ? (kind, x, groundY, z) : null;
    }

    private static bool HasRoom(IReadOnlyList<Animal> animals, WildlifeKind kind, Vector3 at)
    {
        const float radiusSquared = WaspConfig.HomeCrowdRadiusBlocks * WaspConfig.HomeCrowdRadiusBlocks;
        var near = 0;
        foreach (var animal in animals)
            if (animal.Kind == kind && !animal.IsDying && Vector3.DistanceSquared(animal.Position, at) <= radiusSquared)
                near++;
        return near < WaspConfig.HomeMaxNearby;
    }
}
