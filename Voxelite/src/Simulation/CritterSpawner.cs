using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Perching;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Simulation;

/// <summary>
/// Spawns the critters (<see cref="WildlifeSpecies.IsCritter"/>) into a <see cref="WildlifeManager"/>, on a clock
/// and under a budget of their own (<see cref="MobCaps.CritterCap"/>) beside the animals'. Each turn searches the
/// realm its target stands in: dry surface ground for the species of the column's biome
/// (<see cref="WildlifeSpawnRules"/>), a cave floor for the species of its cave biome, a hell floor for those of its
/// hell biome or a sky island's top for those of its sky biome (<see cref="CritterSpawnRules"/>), and places a group of the one it rolled
/// (<see cref="WildlifeSpecies.GroupOf"/>). By night a share of the surface turns look for lit ground near the
/// target first, where the light-drawn species gather (<see cref="WildlifeSpecies.IsLightDrawn"/>). Authoritative
/// side only. Main thread only.
/// </summary>
public sealed class CritterSpawner(WildlifeManager wildlife, MobCaps caps)
{
    // Any floor underground will do: lit or dark, in every cave biome (the rules pick by biome afterwards)
    private static readonly CaveSpawnSearch CaveSearch = new(
        WildlifeConfig.CritterCaveMinRadiusBlocks, WildlifeConfig.CritterCaveMaxRadiusBlocks,
        WildlifeConfig.CritterSpawnTries, WildlifeConfig.CritterCaveSearchHalfHeight,
        WildlifeConfig.CritterCaveScanDepth, MaxSkyLight: 15, BlockLightLimit: 16, CaveSpawnRules.AllBiomes);

    private readonly SpawnTurnTimer _turn = new();
    private readonly Func<WildlifeKind, bool> _critter = kind => WildlifeSpecies.IsCritter(kind) && wildlife.Runs(kind);
    private readonly Func<WildlifeKind, bool> _landCritter =
        kind => WildlifeSpecies.IsCritter(kind) && !WildlifeSpecies.LivesOnWater(kind) && wildlife.Runs(kind);
    private readonly Func<WildlifeKind, bool> _lightDrawn =
        kind => WildlifeSpecies.IsLightDrawn(kind) && wildlife.Runs(kind);

    /// <summary>Runs the critters' spawn clock: on its turn, one search around the next of
    /// <paramref name="targets"/>. <paramref name="night"/> is <c>DayCycle.NightFactor</c>.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float night)
    {
        if (!_turn.TryTake(deltaTime, targets, WildlifeConfig.CritterSpawnIntervalSeconds, caps.AllowsCritterSpawn,
                caps.CritterSpawnHaste, out var target))
            return;

        var feetY = MathUtils.FloorToInt(target.Eye.Y - Camera.EyeHeight);
        if (MobSpawner.InSkyBand(feetY)) SpawnInSky(chunks, target, night);
        else if (HellGenerator.InHell(feetY)) SpawnInHell(chunks, target, night);
        else if (MobSpawner.TargetUnderground(chunks, target.Eye)) SpawnInCave(chunks, target, night);
        else SpawnOnSurface(chunks, target, night);
    }

    private void SpawnOnSurface(ChunkManager chunks, IMobTarget target, float night)
    {
        if (CritterHoursRule.Admits(CritterHours.Night, night)
            && Random.Shared.NextSingle() < WildlifeConfig.LampTurnChance && TrySpawnAtLight(chunks, target, night))
            return;

        if (Random.Shared.NextSingle() < WildlifeConfig.WaterTurnChance && TrySpawnOnWater(chunks, target, night))
            return;

        if (!MobSpawner.TryFindSurfaceSpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.CritterSpawnMinRadiusBlocks,
                WildlifeConfig.CritterSpawnMaxRadiusBlocks, WildlifeConfig.CritterSpawnTries, out var x, out var groundY,
                out var z))
            return;
        if (PickOnSurface(chunks, x, groundY, z, night, _landCritter) is { } kind) PlaceGroup(chunks, kind, x, groundY, z);
    }

    // A water turn: with surface water near the target, a water column of the ring takes a group of a species of the
    // water's surface, each standing on a water top of its own
    private bool TrySpawnOnWater(ChunkManager chunks, IMobTarget target, float night)
    {
        var (tx, _, tz) = target.Eye.BlockCell();
        if (!MobSpawner.IsNearSurfaceWater(chunks, tx, tz, WildlifeConfig.CritterSpawnMaxRadiusBlocks)) return false;
        if (!MobSpawner.TryFindWaterSpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.CritterSpawnMinRadiusBlocks,
                WildlifeConfig.CritterSpawnMaxRadiusBlocks, WildlifeConfig.CritterSpawnTries, out var x, out _,
                out var waterTopY, out var z, out var biome))
            return false;
        if (CritterSpawnRules.Pick(CritterSpawnRules.WaterSurface, biome, night, Random.Shared.NextSingle(), _critter)
            is not { } kind)
            return false;

        var (min, max) = WildlifeSpecies.GroupOf(kind);
        var group = Random.Shared.Next(min, max + 1);
        var spread = WildlifeConfig.CritterGroupSpreadBlocks;
        var placed = false;
        for (var i = 0; i < group; i++)
        {
            var nx = i == 0 ? x : x + (int)MathF.Round((Random.Shared.NextSingle() * 2f - 1f) * spread);
            var nz = i == 0 ? z : z + (int)MathF.Round((Random.Shared.NextSingle() * 2f - 1f) * spread);
            if (!chunks.TryGetCell(nx, waterTopY, nz, out var id, out _) || !PerchSearch.IsCalmWater(id)) continue;
            placed |= Place(chunks, kind, nx, waterTopY, nz);
        }
        return placed;
    }

    // A lamp turn: the first column near the target whose air is lit takes a group of a light-drawn species of its
    // biome, unless enough of that species already fly about there
    private bool TrySpawnAtLight(ChunkManager chunks, IMobTarget target, float night)
    {
        for (var attempt = 0; attempt < WildlifeConfig.LampSpawnTries; attempt++)
        {
            if (!MobSpawner.TryFindSurfaceSpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.LampSpawnMinRadiusBlocks,
                    WildlifeConfig.LampSpawnMaxRadiusBlocks, 1, out var x, out var groundY, out var z, shunLight: false))
                continue;
            var air = new Vector3(x + 0.5f, groundY + 1.5f, z + 0.5f);
            if (MathF.Round(EntityLight.Sample(chunks, air).Block * 15f) < WildlifeConfig.LampMinBlockLight) continue;
            if (PickOnSurface(chunks, x, groundY, z, night, _lightDrawn) is not { } kind) return false;
            if (CountNear(kind, air, WildlifeConfig.LampCrowdRadiusBlocks) >= WildlifeConfig.LampMaxNearby) return false;
            PlaceGroup(chunks, kind, x, groundY, z);
            return true;
        }
        return false;
    }

    // The species among the available ones that the surface column's biome, waterside, height and hour roll
    private static WildlifeKind? PickOnSurface(ChunkManager chunks, int x, int groundY, int z, float night,
        Func<WildlifeKind, bool> available)
    {
        var nearWater = MobSpawner.IsNearSurfaceWater(chunks, x, z, WildlifeConfig.NearWaterRadiusBlocks);
        return WildlifeSpawnRules.Pick(MobSpawner.SurfaceBiomeAt(chunks, x, z), nearWater, Random.Shared.NextSingle(),
            available, WildlifeSpawnRules.IsHighland(groundY), night,
            nearWater && MobSpawner.IsBeach(chunks, x, groundY, z))?.Kind;
    }

    private void SpawnInCave(ChunkManager chunks, IMobTarget target, float night)
    {
        if (!MobSpawner.TryFindCaveSpawn(chunks, SpawnOrigin.Of(target), CaveSearch, null, out var x, out var groundY,
                out var z, out var biome))
            return;
        if (CritterSpawnRules.Pick(CritterSpawnRules.Cave, biome, CritterSpawnRules.NightIn(biome, night), Random.Shared.NextSingle(), _critter)
            is { } kind)
            PlaceGroup(chunks, kind, x, groundY, z);
    }

    private void SpawnInHell(ChunkManager chunks, IMobTarget target, float night)
    {
        if (!MobSpawner.TryFindHellSpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.CritterCaveMinRadiusBlocks,
                WildlifeConfig.CritterCaveMaxRadiusBlocks, WildlifeConfig.CritterSpawnTries,
                WildlifeConfig.CritterCaveSearchHalfHeight, WildlifeConfig.CritterCaveScanDepth, out var x,
                out var groundY, out var z))
            return;
        if (CritterSpawnRules.Pick(CritterSpawnRules.Hell, HellBiomes.At(x, groundY + 1, z), night,
                Random.Shared.NextSingle(), _critter) is { } kind)
            PlaceGroup(chunks, kind, x, groundY, z);
    }

    private void SpawnInSky(ChunkManager chunks, IMobTarget target, float night)
    {
        if (!MobSpawner.TryFindSkySpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.CritterSpawnMinRadiusBlocks,
                WildlifeConfig.CritterSpawnMaxRadiusBlocks, WildlifeConfig.CritterSpawnTries,
                WildlifeConfig.CritterCaveSearchHalfHeight, WildlifeConfig.CritterCaveScanDepth, out var x,
                out var groundY, out var z))
            return;
        if (CritterSpawnRules.Pick(CritterSpawnRules.Sky, SkyBiomes.At(x + 0.5f, z + 0.5f), night,
                Random.Shared.NextSingle(), _critter) is { } kind)
            PlaceGroup(chunks, kind, x, groundY, z);
    }

    // A group of the species: the first on floor cell (x, groundY, z), the rest each on a floor of its own within
    // CritterGroupSpreadBlocks (skipped where there is none)
    private void PlaceGroup(ChunkManager chunks, WildlifeKind kind, int x, int groundY, int z)
    {
        if (!Place(chunks, kind, x, groundY, z)) return;
        var (min, max) = WildlifeSpecies.GroupOf(kind);
        var more = Random.Shared.Next(min, max + 1) - 1;
        var spread = WildlifeConfig.CritterGroupSpreadBlocks;
        for (var i = 0; i < more; i++)
        {
            var nx = x + (int)MathF.Round((Random.Shared.NextSingle() * 2f - 1f) * spread);
            var nz = z + (int)MathF.Round((Random.Shared.NextSingle() * 2f - 1f) * spread);
            if (MobSpawner.TryScanFloor(chunks, nx, groundY + WildlifeConfig.CritterGroupFloorScanBlocks / 2, nz,
                    WildlifeConfig.CritterGroupFloorScanBlocks, out var floorY))
                Place(chunks, kind, nx, floorY, nz);
        }
    }

    // One critter of the species over floor cell (x, y, z): standing on it, or for a flyer in the air a little
    // above; false when its body would overlap a block there or the hard cap is full
    private bool Place(ChunkManager chunks, WildlifeKind kind, int x, int y, int z)
    {
        var name = WildlifeSpecies.NameOf(kind);
        var height = WildlifeSpecies.HeightOf(name);
        var halfWidth = WildlifeSpecies.HalfExtentOf(name);
        var center = new Vector3(x + 0.5f, MobSpawner.StandingCenterY(y, height * 0.5f), z + 0.5f);
        if (WildlifeSpecies.Flies(kind))
            center.Y += MathUtils.Lerp(WildlifeConfig.CritterAirLiftMinBlocks, WildlifeConfig.CritterAirLiftMaxBlocks,
                Random.Shared.NextSingle());
        if (BoxSweep.IsColliding(center, new Vector3(halfWidth, height * 0.5f, halfWidth), chunks)) return false;
        return wildlife.SpawnNaturally(name, center) != null;
    }

    // How many living critters of the species are within a radius of a point
    private int CountNear(WildlifeKind kind, Vector3 at, float radius)
    {
        var count = 0;
        foreach (var mob in wildlife.Mobs)
            if (mob.Kind == kind && !mob.IsDying && Vector3.DistanceSquared(mob.Position, at) <= radius * radius)
                count++;
        return count;
    }
}
