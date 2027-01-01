using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.SkyFauna;

/// <summary>
/// Puts a group of sky mantas in the open air round a player who has too few in view: a circle between the islands whose
/// whole ring is clear (<see cref="IsOpenRing"/>), and two or three mantas on it, a mate wider, higher and further back
/// than the one before.
/// </summary>
internal static class SkyMantaSpawns
{
    /// <summary>One try round <paramref name="target"/>: true when a group appeared.</summary>
    public static bool TrySpawnGroup(WildlifeManager wildlife, ChunkManager chunks, IMobTarget target)
    {
        if (SkyFaunaSpawner.CountNear(wildlife.Mobs, WildlifeKind.SkyManta, target.Eye, SkyMantaConfig.CrowdRadiusBlocks,
                kept: false)
            >= SkyMantaConfig.FewNearby) return false;
        if (!TryFindCircle(chunks, target, out var circle)) return false;

        var count = Random.Shared.Next(SkyMantaConfig.GroupMin, SkyMantaConfig.GroupMax + 1);
        var angle = Random.Shared.NextSingle() * MathF.Tau;
        var placed = 0;
        for (var n = 0; n < count; n++)
        {
            var own = circle.ForMate(n);
            if (n > 0 && !IsOpenRing(chunks, own)) break;
            if (wildlife.SpawnNaturally(SkyManta.EntityName, own.At(angle - n * SkyMantaConfig.MateLagRadians)) is not SkyManta manta)
                break;
            manta.Join(own, n);
            placed++;
        }
        return placed > 0;
    }

    private static bool TryFindCircle(ChunkManager chunks, IMobTarget target, out MantaCircle circle)
    {
        var feetY = MathUtils.FloorToInt(target.Eye.Y - Camera.EyeHeight);
        for (var attempt = 0; attempt < SkyMantaConfig.SpawnTries; attempt++)
        {
            MobSpawner.RingColumn(SpawnOrigin.Of(target), SkyMantaConfig.SpawnMinRadiusBlocks,
                SkyMantaConfig.SpawnMaxRadiusBlocks, out var x, out var z);
            var y = feetY + Random.Shared.Next(-SkyMantaConfig.SpawnDropBlocks, SkyMantaConfig.SpawnRiseBlocks + 1);
            var radius = MathUtils.Lerp(SkyMantaConfig.CircleRadiusMinBlocks, SkyMantaConfig.CircleRadiusMaxBlocks,
                Random.Shared.NextSingle());
            circle = new MantaCircle(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), radius);
            if (MobSpawner.InSkyBand(y) && IsOpenRing(chunks, circle)) return true;
        }
        circle = default;
        return false;
    }

    /// <summary>Whether a manta flying <paramref name="circle"/> meets nothing: at every sampled spot of the ring the
    /// cells round it, a wing's reach in and out and its rise and fall up and down, are loaded and empty.</summary>
    internal static bool IsOpenRing(ChunkManager chunks, in MantaCircle circle)
    {
        for (var i = 0; i < SkyMantaConfig.CircleSamples; i++)
        {
            var angle = i * (MathF.Tau / SkyMantaConfig.CircleSamples);
            for (var side = -1; side <= 1; side++)
            for (var lift = -1; lift <= 1; lift++)
            {
                var spot = circle with { Radius = circle.Radius + side * SkyMantaConfig.ClearanceBlocks };
                var (x, y, z) = (spot.At(angle) + Vector3.UnitY * (lift * SkyMantaConfig.ClearanceBlocks)).BlockCell();
                if (!chunks.TryGetCell(x, y, z, out var id, out _) || id != 0) return false;
            }
        }
        return true;
    }
}
