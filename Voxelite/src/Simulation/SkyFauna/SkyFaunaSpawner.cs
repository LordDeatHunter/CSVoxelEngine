using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;

namespace VoxelEngine.Simulation.SkyFauna;

/// <summary>
/// The peaceful life of the sky islands: takes the wildlife's spawn turns whose player stands in the sky band
/// (<see cref="TakeTurn"/>). A turn goes to the first that has something to do: mantas where the sky round the player is
/// empty of them (<see cref="SkyMantaSpawns"/>), a shrine fox when its rare clock is up, at a bell pavilion or gate if one is near
/// (<see cref="FoxPlace"/>), a herd
/// of cloud sheep by chance (<see cref="CloudSheepHerds"/>), else a sky jellyfish. Every animal is placed through
/// <see cref="WildlifeManager.SpawnNaturally"/>, under the wildlife budget. Main thread only.
/// </summary>
internal sealed class SkyFaunaSpawner(WildlifeManager wildlife)
{
    // Counted in turns of the sky, so it runs only while somebody is up there
    private float _foxIn = Roll(ShrineFoxConfig.FirstMinSeconds, ShrineFoxConfig.FirstMaxSeconds);

    /// <summary>One turn of the sky round <paramref name="target"/>.</summary>
    public void TakeTurn(ChunkManager chunks, IMobTarget target)
    {
        if (wildlife.Runs(WildlifeKind.SkyManta) && SkyMantaSpawns.TrySpawnGroup(wildlife, chunks, target)) return;

        _foxIn -= WildlifeConfig.SpawnIntervalSeconds;
        if (_foxIn <= 0f && wildlife.Runs(WildlifeKind.ShrineFox))
        {
            var fox = FoxPlace.TryAtShrine(target, out var shrine) ? shrine.TrySpawn(wildlife, chunks) : null;
            fox ??= FoxPlace.Around(target).TrySpawn(wildlife, chunks);
            _foxIn = fox == null
                ? ShrineFoxConfig.RetrySeconds
                : Roll(ShrineFoxConfig.NextMinSeconds, ShrineFoxConfig.NextMaxSeconds);
            if (fox != null) return;
        }

        if (wildlife.Runs(WildlifeKind.CloudSheep) && Random.Shared.NextSingle() < CloudSheepConfig.HerdChance
                                                   && CloudSheepHerds.TrySpawnHerd(wildlife, chunks, target))
            return;
        TrySpawnJellyfish(chunks, target);
    }

    // One island top of the jellyfish's ring (found like a sky mob's: inside an island zone, unlit), and a sky jellyfish
    // in the open air over it, unless enough of them already drift about there
    private void TrySpawnJellyfish(ChunkManager chunks, IMobTarget target)
    {
        if (!wildlife.Runs(WildlifeKind.SkyJellyfish)) return;
        if (!MobSpawner.TryFindSkySpawn(chunks, SpawnOrigin.Of(target), WildlifeConfig.SkyJellySpawnMinRadiusBlocks,
                WildlifeConfig.SkyJellySpawnMaxRadiusBlocks, WildlifeConfig.SkyJellySpawnTries,
                WildlifeConfig.SkyJellySpawnSearchHalfHeight, WildlifeConfig.SkyJellySpawnScanDepth,
                out var x, out var groundY, out var z))
            return;

        var lift = Roll(WildlifeConfig.SkyJellySpawnLiftMinBlocks, WildlifeConfig.SkyJellySpawnLiftMaxBlocks);
        var half = new Vector3(WildlifeConfig.SkyJellyHalfExtent, WildlifeConfig.SkyJellyHeight * 0.5f,
            WildlifeConfig.SkyJellyHalfExtent);
        var center = new Vector3(x + 0.5f, groundY + 1f + lift + half.Y, z + 0.5f);
        if (CountNear(wildlife.Mobs, WildlifeKind.SkyJellyfish, target.Eye, WildlifeConfig.SkyJellyCrowdRadiusBlocks)
            >= WildlifeConfig.SkyJellyMaxNearby) return;
        if (BoxSweep.IsColliding(center, half, chunks)) return;
        wildlife.SpawnNaturally(SkyJellyfish.EntityName, center);
    }

    /// <summary>How many living animals of <paramref name="kind"/> are within <paramref name="radius"/> of
    /// <paramref name="at"/>, horizontally; without <paramref name="kept"/> those somebody tamed do not count.</summary>
    internal static int CountNear(IReadOnlyList<Animal> animals, WildlifeKind kind, Vector3 at, float radius, bool kept = true)
    {
        var count = 0;
        for (var i = 0; i < animals.Count; i++)
        {
            var animal = animals[i];
            if (animal.IsDying || animal.Kind != kind || (!kept && animal.IsKept)) continue;
            var dx = animal.Position.X - at.X;
            var dz = animal.Position.Z - at.Z;
            if (dx * dx + dz * dz <= radius * radius) count++;
        }
        return count;
    }

    private static float Roll(float min, float max) => MathUtils.Lerp(min, max, Random.Shared.NextSingle());
}
