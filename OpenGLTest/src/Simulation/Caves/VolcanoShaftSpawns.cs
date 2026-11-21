using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// Who spawns in a volcano's dungeon (the shaft, its mini-dungeons and the arena, <see cref="VolcanoShaft"/>): only its
/// own kinds, the <see cref="CinderKnight"/> and the <see cref="Ashcaller"/>, around a target standing anywhere in it,
/// and only on the floors of its cave mini-dungeons' passages (<see cref="VolcanoDungeons.InPassage"/>), never on the
/// spiral, in the waystone room or on the boss platform; every other cave search refuses a floor anywhere in it
/// (<see cref="MobSpawner.TryFindCaveSpawn"/>). A boss's own calls spawn directly and are not this rule's. A pure
/// function of the world's volcano sites and the loaded cells. Main thread only.
/// </summary>
public static class VolcanoShaftSpawns
{
    /// <summary>Whether a standing cell lies anywhere in a volcano's dungeon: its shaft, waystone room, mini-dungeons or
    /// arena. Always false outside the Dynamic profile, which has no volcanoes.</summary>
    public static bool InComplex(int x, int y, int z)
    {
        var site = VolcanoSites.At(x + 0.5f, z + 0.5f);
        return site.Exists && (VolcanoShaft.InShaft(site, x, y, z) || VolcanoShaft.InArena(site, x, y, z));
    }

    /// <summary>Whether a standing cell lies in one of a volcano's cave mini-dungeons: where its mobs spawn.</summary>
    public static bool InDungeon(int x, int y, int z)
    {
        var site = VolcanoSites.At(x + 0.5f, z + 0.5f);
        return site.Exists && VolcanoDungeons.InPassage(site, x, y, z);
    }

    /// <summary>Whether the feet under <paramref name="eye"/> stand anywhere in a volcano's dungeon.</summary>
    public static bool TargetInDungeon(Vector3 eye) =>
        InComplex(MathUtils.FloorToInt(eye.X), MathUtils.FloorToInt(eye.Y - Camera.EyeHeight), MathUtils.FloorToInt(eye.Z));

    /// <summary>The kind a dungeon spawn becomes, by <paramref name="roll"/> (0..1): an ashcaller for the first
    /// <see cref="MobConfig.VolcanoAshcallerShare"/> of the roll, else a cinder knight.</summary>
    public static string KindFor(float roll) =>
        roll < MobConfig.VolcanoAshcallerShare ? Ashcaller.EntityName : CinderKnight.EntityName;

    /// <summary>
    /// A mini-dungeon floor in the ring <see cref="MobConfig.VolcanoSpawnMinRadius"/>..<see cref="MobConfig.VolcanoSpawnMaxRadius"/>
    /// around <paramref name="origin"/>: up to <see cref="MobConfig.VolcanoSpawnTries"/> columns, each scanned down from
    /// within <see cref="MobConfig.VolcanoSpawnSearchHalfHeight"/> of the feet for a floor under two clear cells whose
    /// standing cell is in a passage (<see cref="InDungeon"/>) and not torch-lit (natural light, the lava and the magma
    /// studs, never counts).
    /// </summary>
    public static bool TryFindSpawn(ChunkManager chunks, SpawnOrigin origin, out int x, out int groundY, out int z)
    {
        var feetY = MathUtils.FloorToInt(origin.Eye.Y - Camera.EyeHeight);
        const int half = MobConfig.VolcanoSpawnSearchHalfHeight;
        for (var attempt = 0; attempt < MobConfig.VolcanoSpawnTries; attempt++)
        {
            MobSpawner.RingColumn(origin, MobConfig.VolcanoSpawnMinRadius, MobConfig.VolcanoSpawnMaxRadius, out x, out z);
            var top = feetY + Random.Shared.Next(-half, half + 1);
            if (!MobSpawner.TryScanFloor(chunks, x, top, z, 2 * half, out var y)) continue;
            if (!InDungeon(x, y + 1, z)) continue;
            if (MobSpawner.IsLitByManMadeLight(chunks, x, y + 1, z, MobConfig.MobSpawnBlockLightLimit)) continue;
            groundY = y;
            return true;
        }

        x = groundY = z = 0;
        return false;
    }
}
