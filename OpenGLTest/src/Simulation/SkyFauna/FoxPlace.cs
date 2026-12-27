using System;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Entities.Wildlife.Sky;

namespace VoxelEngine.Simulation.SkyFauna;

/// <summary>
/// A place a shrine fox may appear round: somewhere on island ground between <paramref name="MinRadius"/> and
/// <paramref name="MaxRadius"/> of <paramref name="Origin"/>. The sky's spawn turn points it at the player whose turn it is
/// (<see cref="Around"/>); anything else that wants a fox (a home) builds one round its own spot.
/// </summary>
internal readonly record struct FoxPlace(SpawnOrigin Origin, float MinRadius, float MaxRadius)
{
    /// <summary>The ring round <paramref name="target"/>: near enough to be noticed, too far to be startled.</summary>
    public static FoxPlace Around(IMobTarget target) =>
        new(SpawnOrigin.Of(target), ShrineFoxConfig.SpawnMinRadiusBlocks, ShrineFoxConfig.SpawnMaxRadiusBlocks);

    /// <summary>Puts a fox on natural ground of the place, or returns null: none found that a trail starts from, one already about
    /// (<see cref="ShrineFoxConfig.CrowdRadiusBlocks"/>), or no room under the caps.</summary>
    public ShrineFox? TrySpawn(WildlifeManager wildlife, ChunkManager chunks)
    {
        if (SkyFaunaSpawner.CountNear(wildlife.Mobs, WildlifeKind.ShrineFox, Origin.Eye, ShrineFoxConfig.CrowdRadiusBlocks) > 0)
            return null;
        for (var n = 0; n < ShrineFoxConfig.SpotsPerTurn; n++)
        {
            if (!MobSpawner.TryFindSkySpawn(chunks, Origin, MinRadius, MaxRadius, ShrineFoxConfig.SpawnTries,
                    ShrineFoxConfig.SpawnSearchHalfHeight, ShrineFoxConfig.SpawnScanDepth, out var x, out var groundY, out var z))
                return null;
            // Not on an islet or a rock, where it would have nothing to lead to
            if (FoxTrail.Find(chunks, (x, groundY + 1, z), Random.Shared) != null)
                return wildlife.Place(chunks, WildlifeKind.ShrineFox, x, groundY, z) as ShrineFox;
        }

        return null;
    }
}
