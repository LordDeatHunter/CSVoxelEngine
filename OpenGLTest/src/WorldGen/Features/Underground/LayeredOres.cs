using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// The progression rework's deposits (plans/PROGRESSION.md), each a <see cref="BandedOre"/> in a world-Y band of its
/// own: fireclay, the refractory clay a kiln fires into fire bricks, under the surface. Stamped together after tin
/// (<see cref="Stage.LayeredOres"/>), over plain stone only, so a later deposit never overwrites an earlier one. Only
/// in <see cref="WorldGenProfile.Dynamic"/> worlds: a Legacy world generates as it did before the rework.
/// </summary>
public static class LayeredOres
{
    /// <summary>Fireclay (<c>fireclay</c>): common pale clay blobs a little under the surface.</summary>
    internal static readonly BandedOre Fireclay = new("fireclay", 190, WorldGenerationConfig.FireclayFrequency,
        WorldGenerationConfig.FireclayThreshold, WorldGenerationConfig.FireclayMinY, WorldGenerationConfig.FireclayMaxY,
        new CaveRichness((CaveBiome.Fungal, WorldGenerationConfig.FireclayFungalShift)));

    /// <summary>Every deposit, in stamp order.</summary>
    internal static readonly BandedOre[] All = [Fireclay];

    /// <summary>Builds every deposit's noise from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        foreach (var ore in All)
            ore.Reseed();
    }

    /// <summary>Stamps every deposit whose band the chunk reaches, in order.</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, CaveBiomeMap? caves)
    {
        foreach (var ore in All)
            if (ore.Overlaps(worldY0))
                ore.Stamp(blocks, worldX0, worldY0, worldZ0, caves);
    }
}
