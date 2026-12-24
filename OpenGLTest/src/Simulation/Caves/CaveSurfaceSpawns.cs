using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Pyramids;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// The cave mobs that come up to the surface, each kind on its own timer under the shared natural cap
/// (<see cref="MobCaps"/>), round the players in turn: the odd spider at night, the desert's scorpions (mostly by night)
/// and its mummies climbing out of the sand at night (<see cref="PyramidMobRules"/>), which sink back by day unless they
/// stand inside a pyramid. Spawns through <see cref="CaveMobManager"/>, which builds and ticks it. Main thread only.
/// </summary>
internal sealed class CaveSurfaceSpawns(CaveMobManager caveMobs, MobCaps caps, bool spiders, bool scorpions, bool mummies)
{
    private float _spiderTimer;
    private float _desertTimer;
    private float _mummyTimer;
    private int _cursor;

    /// <summary>One frame; <paramref name="night"/> is the lighting clock's 0..1.</summary>
    public void Update(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float night)
    {
        if (targets.Count == 0 || !caps.AllowsNaturalSpawn) return;
        var isNight = night >= 0.5f;
        UpdateSpiders(deltaTime, chunks, targets, isNight);
        UpdateMummies(deltaTime, chunks, targets, isNight);
        UpdateScorpions(deltaTime, chunks, targets, isNight);
    }

    private void UpdateSpiders(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, bool isNight)
    {
        if (!spiders || !isNight) return;
        _spiderTimer += deltaTime * caps.SpawnHaste;
        if (_spiderTimer < SpiderConfig.SurfaceSpawnIntervalSeconds) return;
        _spiderTimer = 0f;
        if (Random.Shared.NextSingle() < SpiderConfig.SurfaceSpawnChance
            && TryFindSurface(chunks, targets, SpiderConfig.SurfaceSpawnMinRadius, SpiderConfig.SurfaceSpawnMaxRadius,
                SpiderConfig.SurfaceSpawnTries, out var x, out var y, out var z))
            caveMobs.SpawnOnFloor(Spider.EntityName, x, y, z, tier: 0);
    }

    private void UpdateScorpions(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, bool isNight)
    {
        if (!scorpions) return;
        _desertTimer += deltaTime * caps.SpawnHaste;
        if (_desertTimer < ScorpionConfig.SurfaceSpawnIntervalSeconds) return;
        _desertTimer = 0f;
        if (!CaveSpawnRules.ScorpionSurfaces(isNight, Random.Shared.NextSingle())) return;
        if (TryFindDesert(chunks, targets, ScorpionConfig.SurfaceSpawnMinRadius, ScorpionConfig.SurfaceSpawnMaxRadius,
                ScorpionConfig.SurfaceSpawnTries, out var x, out var y, out var z))
            caveMobs.SpawnOnFloor(Scorpion.EntityName, x, y, z, tier: 0);
    }

    // At night a mummy now and then climbs out of the desert's sand round the next player; by day every mummy outside a
    // pyramid sinks back
    private void UpdateMummies(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, bool isNight)
    {
        if (!mummies) return;
        if (!isNight)
            foreach (var mob in caveMobs.Mobs)
                if (mob is Mummy { IsSinking: false, IsDying: false } mummy
                    && PyramidMobRules.Sinks(isNight, PyramidPlacement.TryFindHolding(mummy.Position, out _)))
                    mummy.BeginSink();

        _mummyTimer += deltaTime * caps.SpawnHaste;
        if (_mummyTimer < PyramidMobConfig.SurfaceSpawnIntervalSeconds) return;
        _mummyTimer = 0f;
        if (!PyramidMobRules.Surfaces(isNight, Random.Shared.NextSingle())) return;
        if (!TryFindDesert(chunks, targets, PyramidMobConfig.SurfaceSpawnMinRadius, PyramidMobConfig.SurfaceSpawnMaxRadius,
                PyramidMobConfig.SurfaceSpawnTries, out var x, out var y, out var z))
            return;
        var at = new Vector3(x + 0.5f, y + 1 + PyramidMobConfig.MummyHeight * 0.5f, z + 0.5f);
        if (caps.AllowsNaturalSpawnAt(at)) caveMobs.SpawnMummy(at, MummyEntrance.Sand)?.RollChampion(Random.Shared);
    }

    // A surface column of the desert's own: any other biome spawns none, and neither does a mountain column above it
    private bool TryFindDesert(ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float minRadius, float maxRadius,
        int tries, out int x, out int groundY, out int z) =>
        TryFindSurface(chunks, targets, minRadius, maxRadius, tries, out x, out groundY, out z)
        && CaveSpawnRules.ScorpionSurfaceBiome(MobSpawner.SurfaceBiomeAt(chunks, x, z))
        && !WildlifeSpawnRules.IsHighland(groundY);

    // A dry surface column in the ring of the next target in turn, unless that target is underground or in hell
    private bool TryFindSurface(ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float minRadius, float maxRadius,
        int tries, out int x, out int groundY, out int z)
    {
        x = groundY = z = 0;
        var index = _cursor % targets.Count;
        _cursor = index + 1;
        var target = targets[index];
        if (HellGenerator.InHell(MathUtils.FloorToInt(target.Eye.Y - Camera.EyeHeight))) return false;
        if (MobSpawner.TargetUnderground(chunks, target.Eye)) return false;
        return MobSpawner.TryFindSurfaceSpawn(chunks, SpawnOrigin.Of(target), minRadius, maxRadius, tries, out x,
            out groundY, out z);
    }

}
