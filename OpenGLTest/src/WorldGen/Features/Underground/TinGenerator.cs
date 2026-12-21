using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Tin ore veins: commoner than malachite, in a shallower and wider world-Y band
/// (<see cref="WorldGenerationConfig.TinMinY"/>..<see cref="WorldGenerationConfig.TinMaxY"/>),
/// a <see cref="BandedOre"/> on a noise of its own over stone only, richer in the frozen and desert echoes.
/// </summary>
public static class TinGenerator
{
    private static readonly BandedOre Ore = new("cassiterite_ore", 144, WorldGenerationConfig.TinFrequency,
        WorldGenerationConfig.TinThreshold, WorldGenerationConfig.TinMinY, WorldGenerationConfig.TinMaxY,
        new CaveRichness(
            (CaveBiome.FrozenEcho, WorldGenerationConfig.TinFrozenEchoShift),
            (CaveBiome.DesertEcho, WorldGenerationConfig.TinDesertEchoShift)));

    /// <summary>Block this generator stamps.</summary>
    public static ushort OreBlock => Ore.OreBlock;

    /// <summary>How the vein threshold shifts per cave biome (CB-2).</summary>
    internal static CaveRichness Richness => Ore.Richness;

    /// <summary>Builds the noise from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() => Ore.Reseed();

    /// <summary>Whether the cell is ore in a plain cave biome cell.</summary>
    public static bool HasOre(int x, int y, int z) => Ore.HasOre(x, y, z);

    /// <summary>Whether the cell, of cave biome <paramref name="caveBiome"/>, is tin ore.</summary>
    public static bool HasOre(int x, int y, int z, CaveBiome caveBiome) => Ore.HasOre(x, y, z, caveBiome);

    /// <summary>Stamps the chunk as if every cell were plain.</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0) =>
        Ore.Stamp(blocks, worldX0, worldY0, worldZ0, null);

    /// <summary>Replaces stone cells inside the band and a vein blob with ore.</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, CaveBiomeMap? caves) =>
        Ore.Stamp(blocks, worldX0, worldY0, worldZ0, caves);

    /// <summary><see cref="Stamp(ushort[], int, int, int, CaveBiomeMap)"/> over the shared host scan
    /// (<see cref="OreVeins"/>): identical output, no host scan of its own.</summary>
    internal static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, CaveBiomeMap? caves,
        OreHostScan hosts) =>
        Ore.Stamp(blocks, worldX0, worldY0, worldZ0, caves, hosts);
}
