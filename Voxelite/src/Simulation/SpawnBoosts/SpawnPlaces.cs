using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Hell;

namespace VoxelEngine.Simulation.SpawnBoosts;

/// <summary>
/// Judges which <see cref="SpawnPlace"/>s a player's eye stands in, from worldgen's columns and a few live cells round
/// it: a fixed handful of samples (no wide scan), cheap enough for a <see cref="SpawnBoostClock"/> to run once a second
/// per player. Authoritative side, main thread.
/// </summary>
public static class SpawnPlaces
{
    // The ring samples: eight headings on a radius and on half of it
    private const int Headings = 8;

    /// <summary>
    /// The places of a player whose eye is at <paramref name="eye"/>: a spider den (<paramref name="inDen"/>, worldgen's
    /// den sites; null knows no dens) wherever it is; on the surface (not underground, in hell or among the sky
    /// islands) a bamboo forest within <see cref="SpawnBoostConfig.PandaApproachBlocks"/>, a shore when surface water lies within <see cref="SpawnBoostConfig.ShoreRadiusBlocks"/>
    /// (<see cref="MobSpawner.IsNearSurfaceWater"/>), the ocean when the player's own column is ocean water, and a
    /// sandy shore when, on a shore, at least <see cref="SpawnBoostConfig.SandyShoreMinSamples"/> of the columns
    /// sampled round it are beach (<see cref="MobSpawner.IsBeach"/>).
    /// </summary>
    public static SpawnPlace Judge(ChunkManager chunks, Vector3 eye, Func<Vector3, bool>? inDen)
    {
        var place = inDen?.Invoke(eye) == true ? SpawnPlace.SpiderDen : SpawnPlace.None;
        var feetY = MathUtils.FloorToInt(eye.Y - Camera.EyeHeight);
        if (MobSpawner.InSkyBand(feetY) || HellGenerator.InHell(feetY) || MobSpawner.TargetUnderground(chunks, eye))
            return place;

        var (x, _, z) = eye.BlockCell();
        if (NearBambooForest(chunks, x, z)) place |= SpawnPlace.BambooForest;
        if (OverOcean(chunks, x, z)) place |= SpawnPlace.Ocean;
        if (!MobSpawner.IsNearSurfaceWater(chunks, x, z, SpawnBoostConfig.ShoreRadiusBlocks)) return place;
        place |= SpawnPlace.Shore;
        if (BeachSamples(chunks, x, z) >= SpawnBoostConfig.SandyShoreMinSamples) place |= SpawnPlace.SandyShore;
        return place;
    }

    private static bool NearBambooForest(ChunkManager chunks, int x, int z) =>
        !chunks.WorldSource.Supplies(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z))
        && BambooGroves.Near(x, z, SpawnBoostConfig.PandaApproachBlocks) != null;

    // Whether column (x, z) is the ocean's water: its terrain under its water level, in the ocean biome
    private static bool OverOcean(ChunkManager chunks, int x, int z)
    {
        var column = chunks.WorldSource.GetColumn(VoxelCoords.WorldToChunk(x), VoxelCoords.WorldToChunk(z));
        var i = VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(x), VoxelCoords.WorldToLocal(z));
        return column.Heights[i] < column.WaterLevel[i] && MobSpawner.SurfaceBiomeAt(chunks, x, z) == Biome.Ocean;
    }

    // How many of the columns sampled round (x, z) are dry beach ground
    private static int BeachSamples(ChunkManager chunks, int x, int z)
    {
        var count = 0;
        for (var ring = 1; ring <= 2; ring++)
        for (var heading = 0; heading < Headings; heading++)
        {
            var angle = heading * (MathF.Tau / Headings);
            var radius = SpawnBoostConfig.SandyShoreRadiusBlocks * ring * 0.5f;
            var sx = MathUtils.FloorToInt(x + 0.5f + MathF.Cos(angle) * radius);
            var sz = MathUtils.FloorToInt(z + 0.5f + MathF.Sin(angle) * radius);
            var column = chunks.WorldSource.GetColumn(VoxelCoords.WorldToChunk(sx), VoxelCoords.WorldToChunk(sz));
            var i = VoxelCoords.ColumnIndex(VoxelCoords.WorldToLocal(sx), VoxelCoords.WorldToLocal(sz));
            var height = column.Heights[i];
            if (height >= column.WaterLevel[i] && MobSpawner.IsBeach(chunks, sx, height, sz)) count++;
        }
        return count;
    }
}
