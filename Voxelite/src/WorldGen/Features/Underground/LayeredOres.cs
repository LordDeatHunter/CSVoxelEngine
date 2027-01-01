using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// The progression rework's deposits, each a <see cref="BandedOre"/> in a world-Y band of its
/// own: fireclay, the refractory clay a kiln fires into fire bricks, under the surface, and the lead, silver and gold
/// ores, each a little deeper and rarer than the one before (iron, <see cref="HematiteGenerator"/>, sits between lead
/// and silver). Stamped together after tin
/// (<see cref="WorldgenStageTimer.Stage.LayeredOres"/>), over plain stone only, so a later deposit never overwrites an earlier one. Only
/// in <see cref="WorldGenProfile.Dynamic"/> worlds: a Legacy world generates as it did before the rework.
/// </summary>
public static class LayeredOres
{
    /// <summary>Fireclay (<c>fireclay</c>): common pale clay blobs a little under the surface.</summary>
    internal static readonly BandedOre Fireclay = new("fireclay", 190, WorldGenerationConfig.FireclayFrequency,
        WorldGenerationConfig.FireclayThreshold, WorldGenerationConfig.FireclayMinY, WorldGenerationConfig.FireclayMaxY,
        new CaveRichness((CaveBiome.Fungal, WorldGenerationConfig.FireclayFungalShift)));

    /// <summary>Lead (<c>galena_ore</c>): just under sea level, a little rarer than tin.</summary>
    internal static readonly BandedOre Lead = new("galena_ore", 191, WorldGenerationConfig.LeadFrequency,
        WorldGenerationConfig.LeadThreshold, WorldGenerationConfig.LeadMinY, WorldGenerationConfig.LeadMaxY,
        new CaveRichness());

    /// <summary>Silver (<c>argentite_ore</c>): under iron's ceiling, richer in the crystal caves.</summary>
    internal static readonly BandedOre Silver = new("argentite_ore", 192, WorldGenerationConfig.SilverFrequency,
        WorldGenerationConfig.SilverThreshold, WorldGenerationConfig.SilverMinY, WorldGenerationConfig.SilverMaxY,
        new CaveRichness((CaveBiome.Crystal, WorldGenerationConfig.SilverCrystalShift)));

    /// <summary>Gold (<c>gold_ore</c>): the deepest and rarest, richer in the magma-touched deep and a little in the
    /// underground jungle and the desert's caves.</summary>
    internal static readonly BandedOre Gold = new("gold_ore", 193, WorldGenerationConfig.GoldFrequency,
        WorldGenerationConfig.GoldThreshold, WorldGenerationConfig.GoldMinY, WorldGenerationConfig.GoldMaxY,
        new CaveRichness((CaveBiome.MagmaDeep, WorldGenerationConfig.GoldMagmaDeepShift),
            (CaveBiome.UnderJungle, WorldGenerationConfig.GoldUnderJungleShift),
            (CaveBiome.DesertEcho, WorldGenerationConfig.GoldDesertShift)));

    /// <summary>Every deposit, in stamp order.</summary>
    internal static readonly BandedOre[] All = [Fireclay, Lead, Silver, Gold];

    /// <summary>Builds every deposit's noise from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        foreach (var ore in All)
            ore.Reseed();
    }

    /// <summary>Stamps every deposit whose band the chunk reaches, in order, over the shared host scan
    /// (<see cref="OreVeins"/>).</summary>
    internal static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, CaveBiomeMap? caves,
        OreHostScan hosts)
    {
        foreach (var ore in All)
            if (ore.Overlaps(worldY0))
                ore.Stamp(blocks, worldX0, worldY0, worldZ0, caves, hosts);
    }
}
