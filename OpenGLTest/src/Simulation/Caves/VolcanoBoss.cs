using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Simulation.Caves;

/// <summary>
/// The volcano dungeon's boss fight, on the authoritative side only (singleplayer and the server). Each arena's state
/// lives in the world itself, so it is saved and sent like any block: worldgen stands a burning <c>magma_heart</c> on
/// the arena's center (<see cref="VolcanoShaft.HeartCell"/>) and a slain <see cref="MagmaTyrant"/> leaves it a
/// <c>cooled_heart</c>. A non-immune target standing on an arena whose heart still burns wakes a tyrant there (unless
/// one already lives on that arena, a save's restored one included); every target leaving lets the cave manager's
/// distance despawn take it, which leaves the heart burning for the next attempt; a kill cools the heart for good,
/// through the guarded writer (<see cref="TowerBlockWriter"/>, every edit hook), retried while the cell is unloaded or
/// the frame's write budget is spent. At <see cref="MobConfig.MagmaTyrantSummonHealthShare"/> of its health the tyrant
/// calls in <see cref="MobConfig.MagmaTyrantSummonCount"/> cinder knights, once. Main thread only.
/// </summary>
public sealed class VolcanoBoss(CaveMobManager caveMobs, TowerBlockWriter writer)
{
    private static readonly ushort BurningHeart = ContentRegistry.RequireBlock("magma_heart").Id;
    private static readonly ushort CooledHeart = ContentRegistry.RequireBlock("cooled_heart").Id;

    // The hearts of slain tyrants still waiting for their write
    private readonly HashSet<(int X, int Y, int Z)> _cooling = [];

    /// <summary>Settles the slain, calls in the knights and wakes the arenas <paramref name="targets"/> stand on.</summary>
    public void Update(ChunkManager chunks, IReadOnlyList<IMobTarget> targets)
    {
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is not MagmaTyrant tyrant) continue;
            if (tyrant.Health <= 0)
            {
                if (TryHeartOf(tyrant.Position, out var heart)) _cooling.Add(heart);
                continue;
            }
            if (tyrant.ShouldSummon) Summon(tyrant);
        }

        _cooling.RemoveWhere(heart =>
            writer.TryReplace(heart.X, heart.Y, heart.Z, BurningHeart, CooledHeart, 0)
                is TowerWriteResult.Written or TowerWriteResult.Gone);

        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune) continue;
            TryWake(chunks, target.Eye);
        }
    }

    /// <summary>The burning-heart cell of the arena a position stands over, or false away from any volcano.</summary>
    public static bool TryHeartOf(Vector3 position, out (int X, int Y, int Z) heart)
    {
        var site = VolcanoSites.At(position.X, position.Z);
        heart = default;
        if (!site.Exists || !site.Deep.Exists) return false;
        heart = VolcanoShaft.HeartCell(site);
        return true;
    }

    private void TryWake(ChunkManager chunks, Vector3 eye)
    {
        var feet = new Vector3(eye.X, eye.Y - Camera.EyeHeight, eye.Z);
        var site = VolcanoSites.At(feet.X, feet.Z);
        if (!site.Exists || !VolcanoShaft.InArena(site, MathUtils.FloorToInt(feet.X), MathUtils.FloorToInt(feet.Y),
                MathUtils.FloorToInt(feet.Z))) return;
        var heart = VolcanoShaft.HeartCell(site);
        if (!chunks.TryGetCell(heart.X, heart.Y, heart.Z, out var id, out _) || id != BurningHeart) return;
        if (_cooling.Contains(heart) || LivesOn(heart)) return;

        var spawn = new Vector3(heart.X + 0.5f, heart.Y + MobConfig.MagmaTyrantHeight * 0.5f,
            heart.Z + 0.5f + MobConfig.MagmaTyrantSpawnOffsetBlocks);
        caveMobs.Spawn(MagmaTyrant.EntityName, spawn, tier: 0);
    }

    // Whether a tyrant still lives on the arena of this heart (one woken earlier or restored from a save)
    private bool LivesOn((int X, int Y, int Z) heart)
    {
        var mobs = caveMobs.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            if (mobs[i] is MagmaTyrant { Health: > 0 } tyrant && TryHeartOf(tyrant.Position, out var its) && its == heart)
                return true;
        }
        return false;
    }

    private void Summon(MagmaTyrant tyrant)
    {
        tyrant.HasSummoned = true;
        for (var i = 0; i < MobConfig.MagmaTyrantSummonCount; i++)
        {
            var side = i % 2 == 0 ? 1f : -1f;
            var at = tyrant.Position + new Vector3(side * MobConfig.MagmaTyrantSummonSpreadBlocks, 0f, 0f);
            at.Y = tyrant.Position.Y - tyrant.BodyHeight * 0.5f + MobConfig.CinderKnightHeight * 0.5f;
            caveMobs.Spawn(CinderKnight.EntityName, at, tier: 0);
        }
    }
}
