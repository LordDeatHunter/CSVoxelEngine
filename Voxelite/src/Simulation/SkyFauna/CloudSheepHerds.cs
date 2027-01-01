using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.SkyMobs;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Simulation.SkyFauna;

/// <summary>
/// What the cloud sheep do together: a herd appears on a meadow with room for it (<see cref="TrySpawnHerd"/>), its sheep
/// stroll round their common middle, look up at a galeraptor and run from a near one, and a scare takes the next ones
/// along (<see cref="Update"/>). Authoritative side, main thread only.
/// </summary>
internal sealed class CloudSheepHerds
{
    private readonly List<CloudSheep> _sheep = [];
    private readonly List<Vector3> _raptors = [];
    private float _checkIn;

    /// <summary>One frame over <paramref name="animals"/>, among <paramref name="everyone"/> alive in the world (whose
    /// galeraptors are what they fear).</summary>
    public void Update(float deltaTime, IReadOnlyList<Animal> animals, IReadOnlyList<Mob> everyone)
    {
        _sheep.Clear();
        for (var i = 0; i < animals.Count; i++)
            if (animals[i] is CloudSheep { IsDying: false } sheep) _sheep.Add(sheep);
        if (_sheep.Count == 0) return;

        SpreadScares();
        _checkIn -= deltaTime;
        if (_checkIn > 0f) return;
        _checkIn = CloudSheepConfig.HerdCheckSeconds;

        _raptors.Clear();
        for (var i = 0; i < everyone.Count; i++)
            if (everyone[i] is Galeraptor { IsDying: false } raptor) _raptors.Add(raptor.Position);
        foreach (var sheep in _sheep)
        {
            WatchTheSky(sheep);
            sheep.WanderAnchor = MiddleOfOthers(sheep);
        }
    }

    // One sheep that took fright on its own takes those next to it along; they do not pass it on
    private void SpreadScares()
    {
        foreach (var sheep in _sheep)
        {
            if (!sheep.TakeScare()) continue;
            foreach (var other in _sheep)
                if (other != sheep && Vector3.DistanceSquared(other.Position, sheep.Position)
                    <= CloudSheepConfig.PanicBlocks * CloudSheepConfig.PanicBlocks)
                    other.Startle(sheep.FleesFrom, spreads: false);
        }
    }

    private void WatchTheSky(CloudSheep sheep)
    {
        var nearest = float.PositiveInfinity;
        var from = Vector3.Zero;
        foreach (var raptor in _raptors)
        {
            var squared = Vector3.DistanceSquared(raptor, sheep.Position);
            if (squared >= nearest) continue;
            nearest = squared;
            from = raptor;
        }
        if (nearest <= CloudSheepConfig.RaptorFleeBlocks * CloudSheepConfig.RaptorFleeBlocks) sheep.Startle(from);
        else if (nearest <= CloudSheepConfig.RaptorAlertBlocks * CloudSheepConfig.RaptorAlertBlocks) sheep.Perk();
    }

    // Null for one with nobody near: it strolls from where it stands
    private Vector3? MiddleOfOthers(CloudSheep sheep)
    {
        var sum = Vector3.Zero;
        var count = 0;
        foreach (var other in _sheep)
        {
            if (other == sheep || Vector3.DistanceSquared(other.Position, sheep.Position)
                > CloudSheepConfig.HerdBlocks * CloudSheepConfig.HerdBlocks) continue;
            sum += other.Position;
            count++;
        }
        return count == 0 ? null : sum / count;
    }

    /// <summary>One try round <paramref name="target"/>: a herd on a wide meadow away from every other sheep, true when at
    /// least one appeared.</summary>
    public static bool TrySpawnHerd(WildlifeManager wildlife, ChunkManager chunks, IMobTarget target)
    {
        if (SkyFaunaSpawner.CountNear(wildlife.Mobs, WildlifeKind.CloudSheep, target.Eye, CloudSheepConfig.NearbyRadiusBlocks)
            >= CloudSheepConfig.MaxNearby) return false;
        if (!TryFindMeadow(wildlife, chunks, target, out var x, out var groundY, out var z)) return false;

        var herd = Random.Shared.Next(CloudSheepConfig.HerdMin, CloudSheepConfig.HerdMax + 1);
        var placed = wildlife.Place(chunks, WildlifeKind.CloudSheep, x, groundY, z) == null ? 0 : 1;
        // A mate whose column turns out taken or off the ground gets a second roll
        for (var tries = 0; placed < herd && tries < herd * 2; tries++)
        {
            var nx = x + Random.Shared.Next(-CloudSheepConfig.HerdSpreadBlocks, CloudSheepConfig.HerdSpreadBlocks + 1);
            var nz = z + Random.Shared.Next(-CloudSheepConfig.HerdSpreadBlocks, CloudSheepConfig.HerdSpreadBlocks + 1);
            if (TryGroundNear(chunks, nx, groundY, nz, out var floorY)
                && wildlife.Place(chunks, WildlifeKind.CloudSheep, nx, floorY, nz) != null)
                placed++;
        }
        return placed > 0;
    }

    // Most spots of an island lie too near its edge, so one turn looks at several
    private static bool TryFindMeadow(WildlifeManager wildlife, ChunkManager chunks, IMobTarget target, out int x,
        out int groundY, out int z)
    {
        for (var n = 0; n < CloudSheepConfig.SpotsPerTurn; n++)
        {
            if (!MobSpawner.TryFindSkySpawn(chunks, SpawnOrigin.Of(target), CloudSheepConfig.SpawnMinRadiusBlocks,
                    CloudSheepConfig.SpawnMaxRadiusBlocks, CloudSheepConfig.SpawnTries,
                    CloudSheepConfig.SpawnSearchHalfHeight, CloudSheepConfig.SpawnScanDepth, out x, out groundY, out z))
                return false;
            var spot = new Vector3(x + 0.5f, groundY + 1f, z + 0.5f);
            if (SkyBiomes.At(spot.X, spot.Z) == SkyBiome.Meadow
                && SkyFaunaSpawner.CountNear(wildlife.Mobs, WildlifeKind.CloudSheep, spot, CloudSheepConfig.CrowdRadiusBlocks) == 0
                && HasRoom(chunks, x, groundY, z))
                return true;
        }

        x = groundY = z = 0;
        return false;
    }

    /// <summary>Whether the ground round a floor cell is wide enough for a herd: most of the columns probed on
    /// <see cref="CloudSheepConfig.RoomRings"/> rings round it have a floor near its height.</summary>
    internal static bool HasRoom(ChunkManager chunks, int x, int groundY, int z)
    {
        var found = 0;
        for (var ring = 1; ring <= CloudSheepConfig.RoomRings; ring++)
        for (var ray = 0; ray < CloudSheepConfig.RoomRays; ray++)
        {
            var (sin, cos) = MathF.SinCos(ray * (MathF.Tau / CloudSheepConfig.RoomRays));
            var reach = ring * CloudSheepConfig.RoomStepBlocks;
            if (TryGroundNear(chunks, x + (int)MathF.Round(cos * reach), groundY, z + (int)MathF.Round(sin * reach), out _))
                found++;
        }
        return found >= CloudSheepConfig.RoomShare * CloudSheepConfig.RoomRings * CloudSheepConfig.RoomRays;
    }

    private static bool TryGroundNear(ChunkManager chunks, int x, int groundY, int z, out int floorY) =>
        MobSpawner.TryScanFloor(chunks, x, groundY + CloudSheepConfig.RoomStepHeight + 2, z,
            CloudSheepConfig.RoomStepHeight * 2 + 3, out floorY)
        && chunks.TryGetCell(x, floorY, z, out var id, out _) && !BlockType.SoftLandingAt(id);
}
