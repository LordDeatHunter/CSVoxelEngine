namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// The ores a player has to travel to a land for, each a <see cref="BiomeOre"/>: frostburn, the cooling metal, and nickel,
/// the electric machines' metal, under the cold lands, and graphite under the scorchlands. Stamped together after the
/// <see cref="LayeredOres"/> (<see cref="WorldgenStageTimer.Stage.BiomeOres"/>), over plain stone only, so a later one never
/// overwrites an earlier one; the lands' own stone (<see cref="Caves.BiomeStone"/>) is painted afterwards round them. Only in
/// <see cref="WorldGenProfile.Dynamic"/> worlds (the caller gates it).
/// </summary>
public static class BiomeOres
{
    /// <summary>Frostburn (<c>frostburn_ore</c>): scarce under the taiga, clearly richer under the frozen wasteland.</summary>
    internal static readonly BiomeOre Frostburn = new("frostburn_ore", 194, WorldGenerationConfig.FrostburnFrequency,
        WorldGenerationConfig.FrostburnThreshold, WorldGenerationConfig.FrostburnMinY, WorldGenerationConfig.FrostburnMaxY,
        (Biome.Taiga, 0f), (Biome.Frozen, WorldGenerationConfig.FrostburnFrozenShift));

    /// <summary>Nickel (<c>pentlandite_ore</c>): common under the frozen wasteland, about a quarter of that under the
    /// taiga.</summary>
    internal static readonly BiomeOre Nickel = new("pentlandite_ore", 246, WorldGenerationConfig.NickelFrequency,
        WorldGenerationConfig.NickelThreshold, WorldGenerationConfig.NickelMinY, WorldGenerationConfig.NickelMaxY,
        (Biome.Taiga, 0f), (Biome.Frozen, WorldGenerationConfig.NickelFrozenShift));

    /// <summary>Graphite (<c>graphite_ore</c>): under the scorchlands alone.</summary>
    internal static readonly BiomeOre Graphite = new("graphite_ore", 247, WorldGenerationConfig.GraphiteFrequency,
        WorldGenerationConfig.GraphiteThreshold, WorldGenerationConfig.GraphiteMinY, WorldGenerationConfig.GraphiteMaxY,
        (Biome.Charred, 0f));

    /// <summary>Every ore, in stamp order.</summary>
    internal static readonly BiomeOre[] All = [Frostburn, Nickel, Graphite];

    /// <summary>Builds every ore's noise from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        foreach (var ore in All)
            ore.Reseed();
    }

    /// <summary>Stamps every ore whose band the chunk reaches, in order, over the shared host scan
    /// (<see cref="OreVeins"/>).</summary>
    internal static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, Biome[] columnBiomes,
        OreHostScan hosts)
    {
        foreach (var ore in All)
            if (ore.Overlaps(worldY0))
                ore.Stamp(blocks, worldX0, worldY0, worldZ0, columnBiomes, hosts);
    }
}
