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
/// (<see cref="MobCaps"/>), round the players in turn: the odd spider at night, and the desert's scorpions and mummies,
/// which share one kind of turn (<see cref="TryDesertTurn"/>: the same interval, tries and column checks, each kind's own
/// roll and ring): scorpions mostly by night, and mummies climbing out of the sand at night as often as scorpions turn up
/// by day, and now and then by day too. A mummy outside every pyramid sinks back by day
/// (<see cref="PyramidMobRules.Sinks"/>): at once at dawn for a night one, after its leave for one that rose by day.
/// Spawns through <see cref="CaveMobManager"/>, which builds and ticks it. Runs on the authoritative side; main thread
/// only.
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
        if (targets.Count == 0) return;
        var isNight = night >= 0.5f;
        // The day takes its mummies whether or not the cap leaves room for a spawn
        if (mummies) SinkMummies(deltaTime, isNight);
        if (!caps.AllowsNaturalSpawn) return;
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
        if (scorpions && TryDesertTurn(ref _desertTimer, deltaTime, chunks, targets, isNight,
                CaveSpawnRules.ScorpionSurfaces, ScorpionConfig.SurfaceSpawnMinRadius, ScorpionConfig.SurfaceSpawnMaxRadius,
                out var x, out var y, out var z))
            caveMobs.SpawnOnFloor(Scorpion.EntityName, x, y, z, tier: 0);
    }

    // A mummy climbs out of the desert's sand round the next player on its own desert turn; one that rose by day is given
    // its leave to stay out
    private void UpdateMummies(float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, bool isNight)
    {
        if (!mummies || !TryDesertTurn(ref _mummyTimer, deltaTime, chunks, targets, isNight, PyramidMobRules.Surfaces,
                PyramidMobConfig.SurfaceSpawnMinRadius, PyramidMobConfig.SurfaceSpawnMaxRadius, out var x, out var y, out var z))
            return;
        var at = new Vector3(x + 0.5f, y + 1 + PyramidMobConfig.MummyHeight * 0.5f, z + 0.5f);
        if (!caps.AllowsNaturalSpawnAt(at) || caveMobs.SpawnMummy(at, MummyEntrance.Sand) is not { } mummy) return;
        mummy.RollChampion(Random.Shared);
        if (!isNight) mummy.KeepOutFor(PyramidMobConfig.DayRiserStaySeconds);
    }

    // Every mummy spends its leave; one the day takes (PyramidMobRules.Sinks) starts sinking back into the sand
    private void SinkMummies(float deltaTime, bool isNight)
    {
        foreach (var mob in caveMobs.Mobs)
        {
            if (mob is not Mummy { IsSinking: false, IsDying: false } mummy) continue;
            mummy.SpendLeave(deltaTime);
            if (PyramidMobRules.Sinks(isNight, PyramidPlacement.TryFindHolding(mummy.Position, out _), mummy.DayLeave))
                mummy.BeginSink();
        }
    }

    // One turn of the desert's surface spawn, the same for its scorpions and its mummies: every
    // ScorpionConfig.SurfaceSpawnIntervalSeconds (hastened by the caps) the turn is taken by its kind's roll, and a desert
    // column is searched in its kind's ring round the next player in turn
    private bool TryDesertTurn(ref float timer, float deltaTime, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        bool isNight, Func<bool, float, bool> taken, float minRadius, float maxRadius, out int x, out int y, out int z)
    {
        x = y = z = 0;
        timer += deltaTime * caps.SpawnHaste;
        if (timer < ScorpionConfig.SurfaceSpawnIntervalSeconds) return false;
        timer = 0f;
        return taken(isNight, Random.Shared.NextSingle())
               && TryFindDesert(chunks, targets, minRadius, maxRadius, out x, out y, out z);
    }

    // A surface column of the desert's own: any other biome spawns none, and neither does a mountain column above it
    private bool TryFindDesert(ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float minRadius, float maxRadius,
        out int x, out int groundY, out int z) =>
        TryFindSurface(chunks, targets, minRadius, maxRadius, ScorpionConfig.SurfaceSpawnTries, out x, out groundY, out z)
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
